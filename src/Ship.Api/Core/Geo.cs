using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Ship.Api.Core;

public readonly record struct Pt(double Lat, double Lng);
public record PlaceHit(string Name, string Address, double Lat, double Lng);
/// <summary>Quãng đường: mét, giây, đường vẽ (polyline 5 số lẻ), và có phải ước tính không.</summary>
public record RoadPath(int Meters, int Seconds, string Line, bool Estimated);

public static class Geo
{
    public static double Km(Pt a, Pt b)
    {
        double r = Math.PI / 180, dLat = (b.Lat - a.Lat) * r, dLng = (b.Lng - a.Lng) * r;
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(a.Lat * r) * Math.Cos(b.Lat * r) * Math.Pow(Math.Sin(dLng / 2), 2);
        return 12742 * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
    /// <summary>Đường trong đô thị dài hơn đường chim bay khoảng một phần ba.</summary>
    public const double Bend = 1.35;
    public static bool InVietnam(double lat, double lng) => lat is > 8 and < 23.6 && lng is > 102 and < 110;
    public static RoadPath Guess(IReadOnlyList<Pt> p)
    {
        var km = 0.0;
        for (var i = 1; i < p.Count; i++) km += Km(p[i - 1], p[i]) * Bend;
        return new((int)(km * 1000), (int)(km / 24 * 3600), Encode(p), true);
    }
    public static string Encode(IEnumerable<Pt> points)
    {
        var sb = new StringBuilder(); long la = 0, ln = 0;
        void Put(long v) { v = v < 0 ? ~(v << 1) : v << 1; while (v >= 0x20) { sb.Append((char)((0x20 | (v & 0x1f)) + 63)); v >>= 5; } sb.Append((char)(v + 63)); }
        foreach (var p in points) { long a = (long)Math.Round(p.Lat * 1e5), n = (long)Math.Round(p.Lng * 1e5); Put(a - la); Put(n - ln); (la, ln) = (a, n); }
        return sb.ToString();
    }
    public static List<Pt> Decode(string s)
    {
        var list = new List<Pt>(); int i = 0; long la = 0, ln = 0;
        long Next() { long r = 0; int shift = 0, b; do { b = s[i++] - 63; r |= (long)(b & 0x1f) << shift; shift += 5; } while (b >= 0x20 && i < s.Length); return (r & 1) != 0 ? ~(r >> 1) : r >> 1; }
        while (i < s.Length) { la += Next(); if (i >= s.Length) break; ln += Next(); list.Add(new(la / 1e5, ln / 1e5)); }
        return list;
    }
}

/// <summary>Tìm địa chỉ, tính quãng đường. Nhà cung cấp chọn bằng Map:Provider = osm, goong hoặc google.</summary>
public interface IMap
{
    Task<List<PlaceHit>> Search(string q, Pt? near);
    Task<PlaceHit?> Reverse(Pt at);
    Task<RoadPath> Route(IReadOnlyList<Pt> points);
    Task<object> Tiles();
}

public class MapService(IConfiguration cfg, IHttpClientFactory http, IMemoryCache cache, ILogger<MapService> log) : IMap
{
    private readonly string _kind = cfg["Map:Provider"]?.Trim().ToLowerInvariant() is { Length: > 0 } p ? p : "osm";
    private string Key => cfg["Map:ServerKey"] ?? "";
    private string BrowserKey => cfg["Map:BrowserKey"] is { Length: > 0 } k ? k : "";
    private string Osrm => (cfg["Map:OsrmUrl"] is { Length: > 0 } u ? u : "https://router.project-osrm.org").TrimEnd('/');
    private string Photon => (cfg["Map:PhotonUrl"] is { Length: > 0 } u ? u : "https://photon.komoot.io").TrimEnd('/');
    private string Kind => _kind is "goong" or "google" && Key == "" ? "osm" : _kind;
    // Máy chủ bản đồ lỗi ba lần liền thì nghỉ gọi một phút, khách không phải chờ hết giờ ở từng lần báo giá.
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Rest = new();
    private static readonly ConcurrentDictionary<string, int> Fails = new();
    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
    private static string E(string s) => Uri.EscapeDataString(s);

    private async Task<T?> Try<T>(string what, Func<HttpClient, Task<T?>> call)
    {
        if (Kind == "off" || Rest.TryGetValue(what, out var until) && until > DateTimeOffset.UtcNow) return default;
        try { var r = await call(http.CreateClient("map")); Fails[what] = 0; return r; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (Fails.AddOrUpdate(what, 1, (_, n) => n + 1) >= 3) { Fails[what] = 0; Rest[what] = DateTimeOffset.UtcNow.AddMinutes(1); }
            log.LogWarning("Không gọi được máy chủ bản đồ ({What}): {Message}", what, ex.Message);
            return default;
        }
    }
    private static async Task<JsonElement> Json(HttpClient c, HttpRequestMessage m) { using var r = await c.SendAsync(m); r.EnsureSuccessStatusCode(); return await r.Content.ReadFromJsonAsync<JsonElement>(); }
    private static Task<JsonElement> Get(HttpClient c, string url) => Json(c, new(HttpMethod.Get, url));
    private Task<JsonElement> Google(HttpClient c, string url, string fields, object? body)
    {
        var m = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, url);
        m.Headers.Add("X-Goog-Api-Key", Key);
        m.Headers.Add("X-Goog-FieldMask", fields);
        if (body is not null) m.Content = JsonContent.Create(body);
        return Json(c, m);
    }

    public async Task<List<PlaceHit>> Search(string q, Pt? near)
    {
        q = q.Cut(200);
        if (q.Length < 2) return [];
        var key = $"s:{Kind}:{q.ToLowerInvariant()}:{near?.Lat:0.0}:{near?.Lng:0.0}";
        if (cache.TryGetValue(key, out List<PlaceHit>? hit)) return hit!;
        var list = await Try<List<PlaceHit>>("tìm địa chỉ", async c => Kind switch
        {
            "goong" => await GoongSearch(c, q, near),
            "google" => (await Google(c, "https://places.googleapis.com/v1/places:searchText", "places.displayName,places.formattedAddress,places.location", new { textQuery = q, languageCode = "vi", regionCode = "VN", pageSize = 8, locationBias = near is { } n ? new { circle = new { center = new { latitude = n.Lat, longitude = n.Lng }, radius = 30000.0 } } : null })) is var g && g.TryGetProperty("places", out var ps)
                ? ps.EnumerateArray().Select(p => new PlaceHit(p.GetProperty("displayName").GetProperty("text").GetString()!, p.GetProperty("formattedAddress").GetString()!, p.GetProperty("location").GetProperty("latitude").GetDouble(), p.GetProperty("location").GetProperty("longitude").GetDouble())).ToList() : [],
            _ => await PhotonSearch(c, q, near)
        });
        var fold = Fold(q);
        // Danh sách địa điểm có sẵn đứng sau, để vẫn đặt được đơn khi mất kết nối.
        var known = Landmarks.All.Where(p => fold.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Fold(p.Name + " " + p.Address).Contains(w)));
        if (near is { } at) known = known.OrderBy(p => Geo.Km(at, new(p.Lat, p.Lng)));
        var all = (list ?? []).Where(p => Geo.InVietnam(p.Lat, p.Lng)).Concat(known.Take(6)).DistinctBy(p => (Math.Round(p.Lat, 3), Math.Round(p.Lng, 3))).Take(10).ToList();
        if (list is not null) cache.Set(key, all, new MemoryCacheEntryOptions { Size = 2, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6) });
        return all;
    }
    /// <summary>
    /// Dữ liệu mở thiếu tên quận cũ và hay trả nơi trùng tên ở tỉnh khác. Vì vậy hỏi thêm quanh vùng đang đặt,
    /// bỏ phần quận/phường nếu có, rồi xếp theo số chữ khớp và khoảng cách.
    /// </summary>
    private async Task<List<PlaceHit>> PhotonSearch(HttpClient c, string q, Pt? near)
    {
        var bias = near is { } n ? $"&lat={N(n.Lat)}&lon={N(n.Lng)}" : "";
        string Url(string text, string box) => $"{Photon}/api/?limit=8&q={E(text)}&bbox={box}{bias}";
        var hits = new List<PlaceHit>();
        if (near is { } a)
        {
            var box = $"{N(a.Lng - 0.45)},{N(a.Lat - 0.45)},{N(a.Lng + 0.45)},{N(a.Lat + 0.45)}";
            var brief = Street(q);
            hits.AddRange(Features(await Get(c, Url(brief, box))));
            // Quanh đây đã có nơi khớp đủ chữ thì thôi, đỡ gọi máy chủ dùng chung.
            var want = Words(brief);
            if (hits.Any(p => Words(p.Name + " " + p.Address).ToHashSet().IsSupersetOf(want))) return Rank(brief, near, hits);
            // Thiếu số nhà thì đưa tên đường, khách kéo cột mốc tới đúng cửa.
            var road = brief.TrimStart([.. "0123456789/ -"]);
            if (road != brief && road.Length >= 4) hits.AddRange(Features(await Get(c, Url(road, box))));
        }
        hits.AddRange(Features(await Get(c, Url(q, "102,8,110,23.6"))));
        return Rank(q, near, hits);
    }
    /// <summary>"45 Lê Lợi, Quận 1" còn "45 Lê Lợi".</summary>
    public static string Street(string q)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(q, @"[,\s]+(quận\s|quan\s*\d|q\.?\s*\d|phường\s|phuong\s*\d|p\.?\s*\d|p\.|huyện\s|tp\.|tp\s|thành phố\s).*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant).Trim(' ', ',');
        return s.Length >= 4 ? s : q;
    }
    private static string[] Words(string s) => Fold(s).Split([' ', ',', '.', '-'], StringSplitOptions.RemoveEmptyEntries);
    public static List<PlaceHit> Rank(string q, Pt? near, IEnumerable<PlaceHit> hits)
    {
        var want = Words(q).Distinct().ToArray();
        return [.. hits.Select(p => (p, have: Words(p.Name + " " + p.Address).ToHashSet())).OrderByDescending(x => want.Count(x.have.Contains) + (near is { } c && Geo.Km(c, new(x.p.Lat, x.p.Lng)) < 40 ? 1.5 : 0))
            .ThenBy(x => near is { } n ? Geo.Km(n, new(x.p.Lat, x.p.Lng)) : 0).Select(x => x.p)];
    }
    private async Task<List<PlaceHit>> GoongSearch(HttpClient c, string q, Pt? near)
    {
        var j = await Get(c, $"https://rsapi.goong.io/Place/AutoComplete?api_key={E(Key)}&input={E(q)}&limit=6" + (near is { } n ? $"&location={N(n.Lat)},{N(n.Lng)}&radius=50" : ""));
        if (!j.TryGetProperty("predictions", out var ps)) return [];
        // Goong trả mã địa điểm; tọa độ lấy ở lần gọi thứ hai.
        var found = await Task.WhenAll(ps.EnumerateArray().Select(async p =>
        {
            var d = (await Get(c, $"https://rsapi.goong.io/Place/Detail?api_key={E(Key)}&place_id={E(p.GetProperty("place_id").GetString()!)}")).GetProperty("result");
            var l = d.GetProperty("geometry").GetProperty("location");
            return new PlaceHit(d.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "", p.GetProperty("description").GetString()!, l.GetProperty("lat").GetDouble(), l.GetProperty("lng").GetDouble());
        }));
        return [.. found];
    }
    private static List<PlaceHit> Features(JsonElement j)
    {
        var list = new List<PlaceHit>();
        foreach (var f in j.GetProperty("features").EnumerateArray())
        {
            var (p, c) = (f.GetProperty("properties"), f.GetProperty("geometry").GetProperty("coordinates"));
            string S(string n) => p.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var road = $"{S("housenumber")} {S("street")}".Trim();
            var name = S("name") is { Length: > 0 } x ? x : road;
            var parts = new[] { road == name ? "" : road, S("locality"), S("district"), S("city"), S("state") }.Where(s => s != "" && s != name).Distinct();
            if (name != "") list.Add(new(name, string.Join(", ", parts), c[1].GetDouble(), c[0].GetDouble()));
        }
        return list;
    }
    public async Task<PlaceHit?> Reverse(Pt at)
    {
        var key = $"r:{Kind}:{at.Lat:0.00000}:{at.Lng:0.00000}";
        if (cache.TryGetValue(key, out PlaceHit? hit)) return hit;
        var r = await Try<PlaceHit>("tên địa chỉ", async c => Kind switch
        {
            "goong" => (await Get(c, $"https://rsapi.goong.io/Geocode?api_key={E(Key)}&latlng={N(at.Lat)},{N(at.Lng)}")).GetProperty("results") is { ValueKind: JsonValueKind.Array } g && g.GetArrayLength() > 0 ? new PlaceHit("", g[0].GetProperty("formatted_address").GetString()!, at.Lat, at.Lng) : null,
            "google" => (await Get(c, $"https://maps.googleapis.com/maps/api/geocode/json?language=vi&key={E(Key)}&latlng={N(at.Lat)},{N(at.Lng)}")).GetProperty("results") is var g && g.GetArrayLength() > 0 ? new PlaceHit("", g[0].GetProperty("formatted_address").GetString()!, at.Lat, at.Lng) : null,
            _ => Features(await Get(c, $"{Photon}/reverse?lat={N(at.Lat)}&lon={N(at.Lng)}")).FirstOrDefault() is { } f ? f with { Lat = at.Lat, Lng = at.Lng } : null
        });
        if (r is not null) cache.Set(key, r, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1) });
        return r;
    }

    public async Task<RoadPath> Route(IReadOnlyList<Pt> p)
    {
        if (p.Count < 2) return new(0, 0, "", false);
        var key = $"d:{Kind}:" + string.Join(';', p.Select(x => $"{x.Lat:0.00000},{x.Lng:0.00000}"));
        if (cache.TryGetValue(key, out RoadPath? hit)) return hit!;
        var r = await Try<RoadPath>("tính đường", async c =>
        {
            switch (Kind)
            {
                case "goong":
                    // Gọi từng chặng rồi cộng lại.
                    var (m, s, line) = (0, 0, new List<Pt>());
                    for (var i = 1; i < p.Count; i++)
                    {
                        var leg = await Get(c, $"https://rsapi.goong.io/Direction?api_key={E(Key)}&vehicle=bike&origin={N(p[i - 1].Lat)},{N(p[i - 1].Lng)}&destination={N(p[i].Lat)},{N(p[i].Lng)}");
                        var way = leg.GetProperty("routes")[0];
                        foreach (var l in way.GetProperty("legs").EnumerateArray()) { m += l.GetProperty("distance").GetProperty("value").GetInt32(); s += l.GetProperty("duration").GetProperty("value").GetInt32(); }
                        line.AddRange(Geo.Decode(way.GetProperty("overview_polyline").GetProperty("points").GetString()!));
                    }
                    return new(m, s, Geo.Encode(line), false);
                case "google":
                    static object W(Pt x) => new { location = new { latLng = new { latitude = x.Lat, longitude = x.Lng } } };
                    var g = (await Google(c, "https://routes.googleapis.com/directions/v2:computeRoutes", "routes.duration,routes.distanceMeters,routes.polyline.encodedPolyline", new { origin = W(p[0]), destination = W(p[^1]), intermediates = p.Skip(1).Take(p.Count - 2).Select(W), travelMode = "DRIVE", languageCode = "vi" })).GetProperty("routes")[0];
                    return new(g.GetProperty("distanceMeters").GetInt32(), (int)double.Parse(g.GetProperty("duration").GetString()!.TrimEnd('s'), CultureInfo.InvariantCulture), g.GetProperty("polyline").GetProperty("encodedPolyline").GetString()!, false);
                default:
                    var o = (await Get(c, $"{Osrm}/route/v1/driving/{string.Join(';', p.Select(x => $"{N(x.Lng)},{N(x.Lat)}"))}?overview=simplified&geometries=polyline")).GetProperty("routes")[0];
                    return new((int)o.GetProperty("distance").GetDouble(), (int)o.GetProperty("duration").GetDouble(), o.GetProperty("geometry").GetString()!, false);
            }
        });
        // Máy chủ trả quãng đường ngắn hơn đường chim bay là dữ liệu hỏng.
        var guess = Geo.Guess(p);
        if (r is null || r.Meters < guess.Meters / Geo.Bend * 0.8) r = guess;
        // Giữ kết quả ước tính trong 10 phút để giá không đổi giữa lúc xem và lúc đặt.
        cache.Set(key, r, new MemoryCacheEntryOptions { Size = 4, AbsoluteExpirationRelativeToNow = r.Estimated ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(2) });
        return r;
    }

    /// <summary>Nền bản đồ cho web và app. Khóa trình duyệt cần giới hạn theo tên miền ở trang của nhà cung cấp.</summary>
    public async Task<object> Tiles()
    {
        if (Kind == "goong" && BrowserKey != "") return new { provider = "goong", style = $"https://tiles.goong.io/assets/goong_map_web.json?api_key={E(BrowserKey)}", tiles = (string?)null, attribution = "© Goong" };
        if (Kind == "google" && BrowserKey != "")
        {
            var session = await cache.GetOrCreateAsync("tiles", async e =>
            {
                (e.Size, e.AbsoluteExpirationRelativeToNow) = (1, TimeSpan.FromMinutes(1));
                var j = await Try<JsonElement?>("nền bản đồ", async c => await Json(c, new(HttpMethod.Post, $"https://tile.googleapis.com/v1/createSession?key={E(BrowserKey)}") { Content = JsonContent.Create(new { mapType = "roadmap", language = "vi-VN", region = "VN" }) }));
                if (j is null) return null;
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7);
                return j.Value.GetProperty("session").GetString();
            });
            if (session is not null) return new { provider = "google", style = (string?)null, tiles = "https://tile.googleapis.com/v1/2dtiles/{z}/{x}/{y}?session=" + session + "&key=" + E(BrowserKey), attribution = "© Google" };
        }
        return new { provider = "osm", style = (string?)null, tiles = cfg["Map:TileUrl"] is { Length: > 0 } t ? t : "https://tile.openstreetmap.org/{z}/{x}/{y}.png", attribution = "© OpenStreetMap" };
    }
    public static string Fold(string s) => new string(s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
}

/// <summary>Vài địa điểm quen thuộc có sẵn trong máy: dùng khi mất kết nối bản đồ và cho dữ liệu mẫu. Tọa độ gần đúng.</summary>
public static class Landmarks
{
    public static readonly PlaceHit[] Hcm =
    [
        new("Chợ Bến Thành", "Lê Lợi, Bến Thành, TP. Hồ Chí Minh", 10.7725, 106.6980), new("Nhà thờ Đức Bà", "Công xã Paris, Sài Gòn, TP. Hồ Chí Minh", 10.7798, 106.6990),
        new("Dinh Độc Lập", "Nam Kỳ Khởi Nghĩa, Bến Thành, TP. Hồ Chí Minh", 10.7770, 106.6953), new("Bưu điện Thành phố", "Công xã Paris, Sài Gòn, TP. Hồ Chí Minh", 10.7800, 106.7000),
        new("Chợ Lớn", "Tháp Mười, TP. Hồ Chí Minh", 10.7497, 106.6510), new("Sân bay Tân Sơn Nhất", "Trường Sơn, Tân Sơn Hòa, TP. Hồ Chí Minh", 10.8184, 106.6588),
        new("Landmark 81", "Nguyễn Hữu Cảnh, Thạnh Mỹ Tây, TP. Hồ Chí Minh", 10.7951, 106.7218), new("Bến xe Miền Đông cũ", "Đinh Bộ Lĩnh, Bình Thạnh, TP. Hồ Chí Minh", 10.8142, 106.7107),
        new("Bến xe Miền Tây", "Kinh Dương Vương, An Lạc, TP. Hồ Chí Minh", 10.7404, 106.6188), new("Ngã tư Hàng Xanh", "Điện Biên Phủ, Bình Thạnh, TP. Hồ Chí Minh", 10.8015, 106.7113),
        new("Khu công nghệ cao", "Xa lộ Hà Nội, Tăng Nhơn Phú, TP. Hồ Chí Minh", 10.8552, 106.7850), new("Đại học Bách khoa", "Lý Thường Kiệt, Diên Hồng, TP. Hồ Chí Minh", 10.7724, 106.6578),
        new("Chợ Bà Chiểu", "Bạch Đằng, Gia Định, TP. Hồ Chí Minh", 10.8020, 106.6978), new("Phú Mỹ Hưng", "Nguyễn Văn Linh, Tân Hưng, TP. Hồ Chí Minh", 10.7290, 106.7190),
        new("Cầu Bình Lợi", "Phạm Văn Đồng, Bình Lợi Trung, TP. Hồ Chí Minh", 10.8260, 106.7090), new("Công viên phần mềm Quang Trung", "Tô Ký, Trung Mỹ Tây, TP. Hồ Chí Minh", 10.8530, 106.6280),
        new("Chợ Tân Bình", "Lý Thường Kiệt, Tân Hòa, TP. Hồ Chí Minh", 10.7868, 106.6530), new("Aeon Mall Tân Phú", "Bờ Bao Tân Thắng, Tân Sơn Nhì, TP. Hồ Chí Minh", 10.8015, 106.6177),
        new("Khu công nghiệp Tân Bình", "Lê Trọng Tấn, Tây Thạnh, TP. Hồ Chí Minh", 10.8130, 106.6220), new("Cảng Cát Lái", "Nguyễn Thị Định, Cát Lái, TP. Hồ Chí Minh", 10.7600, 106.7900),
        new("Bệnh viện Chợ Rẫy", "Nguyễn Chí Thanh, Chợ Lớn, TP. Hồ Chí Minh", 10.7578, 106.6594), new("Chợ Gò Vấp", "Nguyễn Văn Nghi, Hạnh Thông, TP. Hồ Chí Minh", 10.8225, 106.6880),
        new("Bến Bạch Đằng", "Tôn Đức Thắng, Sài Gòn, TP. Hồ Chí Minh", 10.7752, 106.7065), new("Chợ đầu mối Bình Điền", "Nguyễn Văn Linh, Bình Đông, TP. Hồ Chí Minh", 10.7050, 106.6090),
        new("Khu dân cư Trung Sơn", "Đường 9A, Bình Hưng, TP. Hồ Chí Minh", 10.7340, 106.6870), new("Thảo Điền", "Xuân Thủy, An Khánh, TP. Hồ Chí Minh", 10.8040, 106.7350)
    ];
    public static readonly PlaceHit[] Hn =
    [
        new("Hồ Hoàn Kiếm", "Đinh Tiên Hoàng, Hoàn Kiếm, Hà Nội", 21.0287, 105.8524), new("Chợ Đồng Xuân", "Đồng Xuân, Hoàn Kiếm, Hà Nội", 21.0382, 105.8493), new("Ga Hà Nội", "Lê Duẩn, Cửa Nam, Hà Nội", 21.0245, 105.8412),
        new("Bến xe Mỹ Đình", "Phạm Hùng, Từ Liêm, Hà Nội", 21.0284, 105.7783), new("Times City", "Minh Khai, Vĩnh Tuy, Hà Nội", 20.9953, 105.8680), new("Royal City", "Nguyễn Trãi, Khương Đình, Hà Nội", 21.0030, 105.8157),
        new("Đại học Bách khoa Hà Nội", "Đại Cồ Việt, Bạch Mai, Hà Nội", 21.0056, 105.8433), new("Lotte Center", "Liễu Giai, Ngọc Hà, Hà Nội", 21.0320, 105.8125), new("Aeon Mall Long Biên", "Cổ Linh, Long Biên, Hà Nội", 21.0269, 105.8990), new("Khu đô thị Linh Đàm", "Hoàng Liệt, Hà Nội", 20.9660, 105.8280)
    ];
    public static readonly PlaceHit[] All = [.. Hcm, .. Hn];
}
