using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record RateReq(int Stars, string? Review);

/// <summary>Trang công khai: khu vực, bảng giá, báo giá, tìm địa chỉ, theo dõi đơn bằng liên kết riêng.</summary>
public static class PublicApi
{
    /// <summary>Đơn theo khóa trong liên kết. Khóa của người gửi thấy cả đơn, khóa của người nhận chỉ thấy phần của mình.</summary>
    private static async Task<(Order, Stop?)> Open(Ops ops, string code, string? key)
    {
        code = code.Cut(20).ToUpperInvariant();
        var id = await ops.Db.Orders.Where(o => o.Code == code).Select(o => (int?)o.Id).FirstOrDefaultAsync();
        if (id is null || string.IsNullOrEmpty(key)) throw AppError.NotFound("Đơn");
        var o = await ops.Order(id.Value);
        if (o.Secret.ToString("N") == key) return (o, null);
        var s = o.Stops.FirstOrDefault(x => x.Seq > 0 && x.Key == key) ?? throw AppError.NotFound("Đơn");
        return (o, s);
    }
    public static async Task<object> Catalog(ShipDb db, Ops ops)
    {
        var s = await ops.Set();
        return new
        {
            company = s.Company, hotline = s.Hotline, s.CancelFee, s.CancelFreeMinutes, s.ReturnPercent, s.CodFeePercent, s.MaxCod, s.BatchAt,
            regions = await db.Regions.Where(r => r.IsActive).OrderBy(r => r.Id).Select(r => new { r.Id, r.Code, r.Name, r.Lat, r.Lng, r.RadiusKm }).ToListAsync(),
            vehicles = await db.VehicleTypes.Where(v => v.IsActive).OrderBy(v => v.SortOrder).ToListAsync(),
            extras = await db.Extras.Where(e => e.IsActive).OrderBy(e => e.SortOrder).Select(e => new { e.Id, e.Name, e.Kind, e.Amount, e.VehicleTypeIds, e.Description }).ToListAsync(),
            tariffs = await db.Tariffs.Where(t => t.IsActive).Select(t => new { t.RegionId, t.VehicleTypeId, t.Service, t.BaseFee, t.BaseKm, t.Tiers, t.StopFee, t.MaxKm }).ToListAsync()
        };
    }
    public static async Task<object> Ask(Ops ops, QuoteReq r, int? customer)
    {
        var (region, road, list) = await ops.Quotes(r, customer);
        return new { regionId = region.Id, region = region.Name, distanceM = road.Meters, durationS = road.Seconds, road.Estimated, road.Line, list };
    }
    public static void Map(RouteGroupBuilder g)
    {
        Auth.MapPublic(g);
        g.MapGet("/catalog", (ShipDb db, Ops ops) => Catalog(db, ops));
        g.MapGet("/map", (IMap map) => map.Tiles());
        g.MapGet("/places", (string? q, double? lat, double? lng, IMap map) => map.Search(q ?? "", lat is { } a && lng is { } b ? new Pt(a, b) : null));
        g.MapGet("/places/at", async (double lat, double lng, IMap map) => { AppError.If(!Geo.InVietnam(lat, lng), "Chọn vị trí trên bản đồ Việt Nam."); return await map.Reverse(new(lat, lng)) ?? new PlaceHit("", "", lat, lng); });
        g.MapPost("/quote", (QuoteReq r, Ops ops) => Ask(ops, r, null));
        g.MapGet("/track/{code}", async (string code, string? k, Ops ops) =>
        {
            var (o, s) = await Open(ops, code, k);
            return new { order = await Views.Order(ops, o, s is null ? Eye.Customer : Eye.Receiver, s?.Id), photos = await Views.Photos(ops.Db, o, s?.Id), events = s is null ? await Views.Events(ops.Db, o.Id) : null, hotline = (await ops.Set()).Hotline };
        });
        g.MapGet("/track/{code}/files/{id:guid}", async (string code, Guid id, string? k, Ops ops, IConfiguration cfg) =>
        {
            var (o, s) = await Open(ops, code, k);
            var f = await ops.Db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Ảnh");
            if (s is null ? !o.Stops.Any(x => f.Owner == "stop:" + x.Id) && f.Owner != "return:" + o.Id : f.Owner != "stop:" + s.Id) throw AppError.NotFound("Ảnh");
            return Files.Send(cfg, f);
        });
        g.MapPost("/track/{code}/rate", async (string code, string? k, RateReq r, Ops ops) => { var (o, s) = await Open(ops, code, k); AppError.If(s is not null && o.PayBy != PayBy.ReceiverCash, "Người gửi mới đánh giá được đơn này."); await ops.Run(o.RegionId, () => ops.Rate(o, r.Stars, r.Review)); });
    }
}
