using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

public record QuoteReq(List<Pt> Stops, ServiceKind Service = ServiceKind.Now, int? VehicleTypeId = null, List<int>? ExtraIds = null, string? Voucher = null, DateTimeOffset? At = null);
public record PriceLine(int ExtraId, string Name, decimal Amount);
public record Quote(int VehicleTypeId, decimal Road, decimal Stops, List<PriceLine> Extras, string PeakName, decimal PeakPercent, decimal Peak, decimal Fare, decimal Discount, decimal Total, decimal FreeOfCommission, string? VoucherNote, string? Blocked);

public partial class Ops
{
    /// <summary>Khu vực phục vụ của điểm lấy hàng.</summary>
    public async Task<Region> RegionOf(Pt at)
    {
        AppError.If(!Geo.InVietnam(at.Lat, at.Lng), "Chọn vị trí trên bản đồ Việt Nam.");
        var all = await db.Regions.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        return all.Select(r => (R: r, Km: Geo.Km(at, new(r.Lat, r.Lng)))).Where(x => x.Km <= x.R.RadiusKm).OrderBy(x => x.Km).Select(x => x.R).FirstOrDefault() ?? throw new AppError("Điểm lấy hàng nằm ngoài khu vực phục vụ.");
    }

    /// <summary>Tính tiền đường: phí mở cửa gồm sẵn vài km, phần còn lại theo bậc.</summary>
    public static decimal RoadFee(Tariff t, int meters)
    {
        var km = Math.Ceiling(meters / 100m) / 10;
        var (fee, at) = (t.BaseFee, t.BaseKm);
        foreach (var tier in t.Tiers.OrderBy(x => x.To == 0 ? decimal.MaxValue : x.To))
        {
            if (km <= at) break;
            var upto = tier.To == 0 ? km : Math.Min(km, tier.To);
            if (upto <= at) continue;
            fee += (upto - at) * tier.Price;
            at = upto;
        }
        return fee.Thousand();
    }

    /// <summary>Báo giá mọi loại xe (hoặc một loại) cho cùng một lộ trình.</summary>
    public async Task<(Region Region, RoadPath Road, List<Quote> List)> Quotes(QuoteReq r, int? customerId)
    {
        AppError.If(r.Stops is not { Count: >= 2 and <= 41 }, "Đơn cần một điểm lấy và ít nhất một điểm giao.");
        AppError.If(r.Stops.Any(s => !Geo.InVietnam(s.Lat, s.Lng)), "Chọn vị trí trên bản đồ Việt Nam.");
        var region = await RegionOf(r.Stops[0]);
        var road = await map.Route(r.Stops);
        var when = (r.At ?? Clock.UtcNow).Local();
        var tariffs = await db.Tariffs.AsNoTracking().Include(t => t.VehicleType).Where(t => t.RegionId == region.Id && t.Service == r.Service && t.IsActive && t.VehicleType!.IsActive && (r.VehicleTypeId == null || t.VehicleTypeId == r.VehicleTypeId)).OrderBy(t => t.VehicleType!.SortOrder).ToListAsync();
        AppError.If(tariffs.Count == 0, r.VehicleTypeId is null ? "Khu vực này chưa có bảng giá." : "Loại xe này chưa phục vụ ở khu vực bạn chọn.");
        var extras = await db.Extras.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.SortOrder).ToListAsync();
        var peaks = r.Service == ServiceKind.SameDay ? [] : await db.Peaks.AsNoTracking().Where(p => p.IsActive && (p.RegionId == null || p.RegionId == region.Id)).ToListAsync();
        var time = TimeOnly.FromDateTime(when);
        var peak = peaks.Where(p => (p.Days.Count == 0 || p.Days.Contains((int)when.DayOfWeek)) && (p.From <= p.To ? time >= p.From && time < p.To : time >= p.From || time < p.To)).MaxBy(p => p.Percent);
        var surge = r.Service == ServiceKind.Now && region.SurgePercent > 0 && (region.SurgeUntil is null || region.SurgeUntil > Clock.UtcNow) ? region.SurgePercent : 0;
        var name = string.Join(", ", new[] { peak?.Name, surge > 0 ? (region.SurgeNote == "" ? "Nhu cầu cao" : region.SurgeNote) : null }.Where(x => x is not null));
        var list = new List<Quote>();
        foreach (var t in tariffs)
        {
            var drops = r.Stops.Count - 1;
            var roadFee = RoadFee(t, road.Meters);
            var stopFee = t.StopFee * (drops - 1);
            var lines = extras.Where(e => (r.ExtraIds ?? []).Contains(e.Id) && (e.VehicleTypeIds.Count == 0 || e.VehicleTypeIds.Contains(t.VehicleTypeId))).Select(e => (E: e, Amount: e.Kind == ExtraKind.Fixed ? e.Amount : (roadFee * e.Amount / 100).Thousand())).ToList();
            var percent = (peak?.Percent ?? 0) + surge;
            var peakFee = ((roadFee + stopFee) * percent / 100).Thousand();
            var fare = roadFee + stopFee + lines.Sum(x => x.Amount) + peakFee;
            var (discount, note) = await Discount(r.Voucher, customerId, r.Service, fare);
            var blocked = road.Meters > t.MaxKm * 1000 ? $"Quãng đường tối đa {t.MaxKm:0} km." : drops > t.VehicleType!.MaxStops ? $"Tối đa {t.VehicleType.MaxStops} điểm giao." : null;
            list.Add(new(t.VehicleTypeId, roadFee, stopFee, lines.Select(x => new PriceLine(x.E.Id, x.E.Name, x.Amount)).ToList(), name, percent, peakFee, fare, discount, fare - discount, lines.Where(x => x.E.AllToDriver).Sum(x => x.Amount), note, blocked));
        }
        return (region, road, list);
    }

    private async Task<(decimal, string?)> Discount(string? code, int? customerId, ServiceKind service, decimal fare)
    {
        code = code.Cut(30).ToUpperInvariant();
        if (code == "") return (0, null);
        var v = await db.Vouchers.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code);
        var why = await Refuse(v, customerId, service, fare);
        if (why is not null) return (0, why);
        var d = v!.Amount + (fare * v.Percent / 100).Thousand();
        if (v.MaxDiscount > 0) d = Math.Min(d, v.MaxDiscount);
        return (Math.Min(d, fare), null);
    }
    private async Task<string?> Refuse(Voucher? v, int? customerId, ServiceKind service, decimal fare)
    {
        if (v is null || !v.IsActive || Clock.Today < v.From || Clock.Today > v.To) return "Mã giảm giá không đúng hoặc đã hết hạn.";
        if (v.MaxUses > 0 && v.Used >= v.MaxUses) return "Mã giảm giá đã hết lượt.";
        if (v.Service is { } s && s != service) return "Mã này không dùng cho dịch vụ bạn chọn.";
        if (fare < v.MinFare) return $"Mã này dùng cho đơn từ {v.MinFare.Vnd()}.";
        if (customerId is not { } id) return null;
        if (v.PerCustomer > 0 && await db.Orders.CountAsync(o => o.CustomerId == id && o.VoucherId == v.Id && o.Status != OrderStatus.Cancelled) >= v.PerCustomer) return "Bạn đã dùng hết lượt của mã này.";
        if (v.FirstOrder && await db.Orders.AnyAsync(o => o.CustomerId == id && o.Status != OrderStatus.Cancelled)) return "Mã này chỉ dùng cho đơn đầu tiên.";
        return null;
    }
}
