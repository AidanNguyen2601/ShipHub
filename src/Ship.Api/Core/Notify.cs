using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Thông báo được ghi cùng giao dịch với nghiệp vụ: việc không thành thì không ai nhận tin.</summary>
public partial class Ops
{
    /// <summary>Không ghi thông báo; chỉ dùng khi tạo dữ liệu mẫu.</summary>
    public bool Mute { get; set; }
    private void Tell(Notice n)
    {
        if (Mute || n.DriverId is null && n.CustomerId is null) return;
        (n.At, n.Title, n.Body) = (Clock.UtcNow, n.Title.Cut(100), n.Body.Replace("..", ".").Cut(300));
        n.NextAt = n.At;
        db.Notices.Add(n);
    }
    public void TellDriver(int id, NoticeKind kind, string title, string body, int? trip = null, int? order = null, int? ticket = null, DateTimeOffset? until = null) =>
        Tell(new() { DriverId = id, Kind = kind, Title = title, Body = body, TripId = trip, OrderId = order, TicketId = ticket, Until = until, Push = true });
    /// <summary>Loud: việc khách cần xử lý, vẫn gửi đẩy khi khách chọn chỉ nhận tin quan trọng.</summary>
    public void TellCustomer(Customer c, NoticeKind kind, string title, string body, bool loud = false, int? order = null, int? ticket = null) =>
        Tell(new() { CustomerId = c.Id, Kind = kind, Title = title, Body = body, OrderId = order, TicketId = ticket, Push = loud || !c.QuietPush });
    private void TellOrder(Order o, string title, string body, bool loud = false) { if (o.Customer is { } c) TellCustomer(c, NoticeKind.Order, title, body, loud, o.Id); }
    private async Task TellOwner(Account a, string title, string body)
    {
        if (a.DriverId is { } d) TellDriver(d, NoticeKind.Money, title, body);
        else if (a.CustomerId is { } id && await db.Customers.FirstOrDefaultAsync(c => c.Id == id) is { } c) TellCustomer(c, NoticeKind.Money, title, body, true);
    }
    /// <summary>Phần đầu của địa chỉ, đủ để nhận ra chỗ.</summary>
    public static string Spot(string address) => string.Join(", ", address.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(2)).Cut(80);
}

public enum Sent { Ok, Gone, Later, Bad }

/// <summary>Cổng gửi đẩy qua Firebase. Chưa có tệp khóa thì đứng yên, thông báo vẫn nằm trong hộp thư của app và web.</summary>
public class PushGate(IConfiguration cfg, IHttpClientFactory http, ILogger<PushGate> log)
{
    private record Key(string Project, string Email, string Pem);
    private Key? _key;
    private DateTime _stamp;
    private (string Token, DateTimeOffset Until)? _pass;
    private DateTimeOffset _look;
    public string LastError { get; private set; } = "";
    public DateTimeOffset RestUntil { get; private set; }
    public string Project => Load()?.Project ?? "";
    public bool Ready => Load() is not null;

    /// <summary>Đọc lại khi tệp thay đổi, nên chép khóa vào là dùng được ngay.</summary>
    private Key? Load()
    {
        if (_look > DateTimeOffset.UtcNow) return _key;
        _look = DateTimeOffset.UtcNow.AddSeconds(15);
        var path = cfg["Push:KeyFile"] ?? "";
        if (path == "" || !File.Exists(path)) return _key = null;
        var at = File.GetLastWriteTimeUtc(path);
        if (_key is not null && at == _stamp) return _key;
        try
        {
            using var j = JsonDocument.Parse(File.ReadAllText(path));
            string S(string n) => j.RootElement.GetProperty(n).GetString() is { Length: > 0 } v ? v : throw new KeyNotFoundException(n);
            var k = new Key(S("project_id"), S("client_email"), S("private_key"));
            using (var rsa = RSA.Create()) rsa.ImportFromPem(k.Pem);
            (_key, _stamp, _pass, LastError, RestUntil) = (k, at, null, "", default);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or ArgumentException or CryptographicException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Không ghi nội dung tệp ra nhật ký.
            LastError = "Tệp khóa Firebase không đọc được. Hãy tải lại tệp khóa của tài khoản dịch vụ.";
            log.LogWarning("{Message} ({Kind})", LastError, ex.GetType().Name);
            _key = null;
        }
        return _key;
    }
    private async Task<string> Pass(Key k, CancellationToken ct)
    {
        if (_pass is { } p && p.Until > DateTimeOffset.UtcNow) return p.Token;
        var (url, now) = (cfg["Push:TokenUrl"] ?? "https://oauth2.googleapis.com/token", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        static string B(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var text = B("""{"alg":"RS256","typ":"JWT"}"""u8.ToArray()) + "." + B(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["iss"] = k.Email, ["scope"] = "https://www.googleapis.com/auth/firebase.messaging", ["aud"] = "https://oauth2.googleapis.com/token", ["iat"] = now, ["exp"] = now + 3600 }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(k.Pem);
        var jwt = text + "." + B(rsa.SignData(Encoding.ASCII.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var r = await http.CreateClient("push").PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = jwt }), ct);
        if ((int)r.StatusCode is >= 400 and < 500) throw new AppError("Google không nhận khóa Firebase. Kiểm tra tệp khóa và giờ của máy chủ.");
        r.EnsureSuccessStatusCode();
        using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        _pass = (j.RootElement.GetProperty("access_token").GetString()!, DateTimeOffset.UtcNow.AddSeconds(j.RootElement.GetProperty("expires_in").GetInt32() - 300));
        return _pass.Value.Token;
    }
    /// <summary>Lấy thẻ vào cửa trước khi gửi cả loạt. Lỗi thì nghỉ một phút rồi thử lại.</summary>
    public async Task<bool> Open(CancellationToken ct)
    {
        if (RestUntil > DateTimeOffset.UtcNow || Load() is not { } k) return false;
        try { await Pass(k, ct); return true; }
        catch (Exception ex) when (ex is AppError or HttpRequestException or JsonException or KeyNotFoundException || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            Rest(ex is AppError ? ex.Message : "Không kết nối được Google để gửi thông báo.", TimeSpan.FromMinutes(1));
            return false;
        }
    }
    private void Rest(string why, TimeSpan time) { (LastError, RestUntil) = (why, DateTimeOffset.UtcNow + time); log.LogWarning("Gửi đẩy tạm nghỉ: {Message}", why); }

    public static object Message(Notice n, string device, DateTimeOffset now)
    {
        var offer = n.Kind == NoticeKind.Offer;
        var ttl = Math.Max(1, (int)((n.Until ?? now.AddHours(offer ? 0 : 12)) - now).TotalSeconds);
        var data = new Dictionary<string, string> { ["id"] = n.Id.ToString(), ["kind"] = n.Kind.ToString() };
        if (n.OrderId is { } o) data["order"] = o.ToString();
        if (n.TripId is { } t) data["trip"] = t.ToString();
        if (n.TicketId is { } k) data["ticket"] = k.ToString();
        return new
        {
            message = new
            {
                fid = device, notification = new { title = n.Title, body = n.Body }, data,
                android = new { priority = "HIGH", ttl = ttl + "s", notification = new { channel_id = offer ? "don_moi" : "tin", tag = offer ? "offer" : "n" + n.Id, sound = "default", visibility = offer ? "PUBLIC" : "PRIVATE", notification_priority = offer ? "PRIORITY_MAX" : "PRIORITY_DEFAULT" } },
                apns = new { headers = new Dictionary<string, string> { ["apns-priority"] = "10", ["apns-expiration"] = now.AddSeconds(ttl).ToUnixTimeSeconds().ToString() }, payload = new { aps = new { sound = "default" } } }
            }
        };
    }
    public async Task<(Sent Result, string Error, TimeSpan Wait)> Send(Notice n, string device, CancellationToken ct)
    {
        if (Load() is not { } k) return (Sent.Later, "Chưa có khóa Firebase.", TimeSpan.FromMinutes(1));
        try
        {
            using var m = new HttpRequestMessage(HttpMethod.Post, $"{(cfg["Push:SendUrl"] ?? "https://fcm.googleapis.com").TrimEnd('/')}/v1/projects/{Uri.EscapeDataString(k.Project)}/messages:send") { Content = JsonContent.Create(Message(n, device, Clock.UtcNow)) };
            m.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Pass(k, ct));
            using var r = await http.CreateClient("push").SendAsync(m, ct);
            if (r.IsSuccessStatusCode) { LastError = ""; return (Sent.Ok, "", default); }
            var text = await r.Content.ReadAsStringAsync(ct);
            var code = Code(text);
            var wait = r.Headers.RetryAfter?.Delta ?? TimeSpan.Zero;
            switch (r.StatusCode)
            {
                case HttpStatusCode.NotFound when code == "UNREGISTERED": case HttpStatusCode.Forbidden when code == "SENDER_ID_MISMATCH": return (Sent.Gone, code, default);
                case HttpStatusCode.TooManyRequests: return (Sent.Later, code, wait > TimeSpan.FromMinutes(1) ? wait : TimeSpan.FromMinutes(1));
                case >= HttpStatusCode.InternalServerError: return (Sent.Later, code, wait);
                case HttpStatusCode.Unauthorized: _pass = null; Rest("Google từ chối quyền gửi thông báo. Kiểm tra tệp khóa Firebase.", TimeSpan.FromMinutes(1)); return (Sent.Later, code, TimeSpan.FromMinutes(1));
                case HttpStatusCode.Forbidden: Rest("Tài khoản dịch vụ chưa có quyền gửi, hoặc dự án chưa bật Firebase Cloud Messaging API.", TimeSpan.FromMinutes(1)); return (Sent.Later, code, TimeSpan.FromMinutes(1));
                default: LastError = $"Firebase trả lỗi {code}."; return (Sent.Bad, code, default);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or AppError || ex is TaskCanceledException && !ct.IsCancellationRequested) { return (Sent.Later, ex.GetType().Name, default); }
    }
    private static string Code(string body)
    {
        try
        {
            var e = JsonDocument.Parse(body).RootElement.GetProperty("error");
            if (e.TryGetProperty("details", out var list)) foreach (var d in list.EnumerateArray()) if (d.TryGetProperty("errorCode", out var c)) return c.GetString().Cut(60);
            return e.TryGetProperty("status", out var s) ? s.GetString().Cut(60) : "UNKNOWN";
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return "UNKNOWN"; }
    }
}

/// <summary>Mỗi giây lấy các thông báo chờ gửi. Không giữ khóa nghiệp vụ trong lúc gọi ra ngoài.</summary>
public class Pusher(IServiceScopeFactory scopes, PushGate gate, ILogger<Pusher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stop))
            try { if (gate.Ready) await Round(scopes, gate, stop); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Gửi đẩy gặp lỗi, thử lại sau."); }
    }
    public static async Task<int> Round(IServiceScopeFactory scopes, PushGate gate, CancellationToken stop)
    {
        using var s = scopes.CreateScope();
        var (db, now) = (s.ServiceProvider.GetRequiredService<ShipDb>(), Clock.UtcNow);
        // Tin cũ hơn một giờ không gửi nữa, để vừa nối Firebase thì máy khách không nhận dồn tin cũ.
        var old = now.AddHours(-1);
        var list = await db.Notices.AsNoTracking().Where(n => n.Push && n.PushedAt == null && n.NextAt <= now && n.At > old).OrderBy(n => n.Kind == NoticeKind.Offer ? 0 : 1).ThenBy(n => n.Id).Take(100).ToListAsync(stop);
        if (list.Count == 0) return 0;
        var (drivers, customers) = (list.Select(n => n.DriverId).ToList(), list.Select(n => n.CustomerId).ToList());
        var devices = await db.Devices.AsNoTracking().Where(d => d.DriverId != null && drivers.Contains(d.DriverId) || d.CustomerId != null && customers.Contains(d.CustomerId)).ToListAsync(stop);
        List<Device> Of(Notice n) => devices.Where(d => n.DriverId is not null ? d.DriverId == n.DriverId : d.CustomerId == n.CustomerId).ToList();
        var quiet = list.Where(n => n.Until < now || Of(n).Count == 0).Select(n => n.Id).ToList();
        if (quiet.Count > 0) await db.Notices.Where(n => quiet.Contains(n.Id)).ExecuteUpdateAsync(u => u.SetProperty(n => n.PushedAt, now), stop);
        var work = list.Where(n => !quiet.Contains(n.Id)).ToList();
        if (work.Count == 0 || !await gate.Open(stop)) return 0;
        var results = new System.Collections.Concurrent.ConcurrentBag<(Notice N, Device D, Sent Result, string Error, TimeSpan Wait)>();
        await Parallel.ForEachAsync(work.SelectMany(n => Of(n).Select(d => (n, d))), new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = stop }, async (x, ct) => { var (r, e, w) = await gate.Send(x.n, x.d.Token, ct); results.Add((x.n, x.d, r, e, w)); });
        var gone = results.Where(r => r.Result == Sent.Gone).Select(r => r.D.Id).Distinct().ToList();
        if (gone.Count > 0) await db.Devices.Where(d => gone.Contains(d.Id)).ExecuteDeleteAsync(stop);
        foreach (var g in results.GroupBy(r => r.N))
        {
            var (id, tries, error, end) = (g.Key.Id, g.Key.Tries + 1, string.Join(", ", g.Select(r => r.Error).Where(e => e != "").Distinct()).Cut(200), Clock.UtcNow);
            var again = g.Any(r => r.Result == Sent.Later) && tries < 5;
            var wait = g.Max(r => r.Wait) is { Ticks: > 0 } w ? w : TimeSpan.FromSeconds(Math.Pow(2, tries));
            DateTimeOffset? done = again ? null : end;
            var (next, ok) = (end + wait, g.Any(r => r.Result == Sent.Ok));
            await db.Notices.Where(n => n.Id == id).ExecuteUpdateAsync(u => u.SetProperty(n => n.Tries, tries).SetProperty(n => n.Error, error).SetProperty(n => n.NextAt, next).SetProperty(n => n.PushedAt, done).SetProperty(n => n.Reached, n => n.Reached || ok), stop);
        }
        return results.Count(r => r.Result == Sent.Ok);
    }
}
