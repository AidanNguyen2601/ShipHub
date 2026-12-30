using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

/// <summary>Cài đặt: khu vực, loại xe, bảng giá, giờ cao điểm, dịch vụ thêm, mã giảm giá, thuế, cách ghép tài xế.</summary>
public static class Setup
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/settings", async (Ops ops) => await ops.Set());
        api.MapPut("/settings", (Setting r, Ops ops) => ops.Run(async () =>
        {
            AppError.If(r.InviteSeconds is < 10 or > 120 || r.InviteTries is < 0 or > 30 || r.RadiusKm is <= 0 or > 50 || r.OpenRadiusKm is <= 0 or > 100 || r.OpenAfterSeconds is < 10 or > 3600, "Thời gian mời từ 10 đến 120 giây; bán kính và số lượt mời phải hợp lý.");
            AppError.If(r.AlertMinutes is < 1 or > 240 || r.GiveUpMinutes <= r.AlertMinutes || r.GiveUpMinutes > 1440, "Giờ tự hủy phải sau giờ báo động.");
            AppError.If(r.CancelFee < 0 || r.CancelFreeMinutes < 0 || r.ReturnPercent is < 0 or > 100 || r.CodFeePercent is < 0 or > 10 || r.MaxCod < 0 || r.MinWithdraw < 0 || r.SupportLimit < 0 || r.BatchStops is < 2 or > 60 || r.KeepTrackDays is < 7 or > 730, "Số nhập không hợp lệ.");
            r.BatchAt = r.BatchAt.Select(b => TimeOnly.TryParse(b, out var t) ? t.ToString("HH:mm") : throw new AppError($"Giờ gom {b} không đúng, ví dụ đúng: 10:30.")).Distinct().Order().ToList();
            r.BankBin = r.BankBin.Bin();
            var s = await ops.Db.Settings.OrderBy(x => x.Id).FirstAsync();
            r.Id = s.Id;
            ops.Db.Entry(s).CurrentValues.SetValues(r);
            ops.Log("Sửa cài đặt", string.Join(", ", ops.Db.Entry(s).Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name)));
        })).Allow().WholeCompany();
        Role[] boss = [Role.Operations];
        api.MapGet("/regions", async (ShipDb db) => await db.Regions.OrderBy(r => r.Id).ToListAsync());
        api.Editable<Region>("/regions", "Khu vực", (r, _) =>
        {
            r.Code = r.Code.Need("mã khu vực", 4).ToUpperInvariant();
            AppError.If(!r.Code.All(char.IsAsciiLetterOrDigit), "Mã khu vực chỉ gồm chữ và số.");
            r.Name.Need("tên khu vực");
            AppError.If(!Geo.InVietnam(r.Lat, r.Lng) || r.RadiusKm is <= 0 or > 300, "Tâm khu vực hoặc bán kính không hợp lệ.");
            return Task.CompletedTask;
        }, ["SurgePercent", "SurgeUntil", "SurgeNote"], boss);
        api.MapGet("/vehicles", async (ShipDb db) => await db.VehicleTypes.OrderBy(v => v.SortOrder).ToListAsync());
        api.Editable<VehicleType>("/vehicles", "Loại xe", (v, _) =>
        {
            v.Code = v.Code.Need("mã loại xe", 20).ToUpperInvariant(); v.Name.Need("tên loại xe");
            AppError.If(v.Icon is not ("moto" or "trike" or "van" or "truck"), "Chọn hình xe.");
            AppError.If(v.MaxKg <= 0 || v.MaxStops is < 1 or > 40 || v.CommissionPercent is < 0 or > 50 || v.SpeedKmh is < 5 or > 120, "Tải trọng, số điểm, chiết khấu hoặc tốc độ không hợp lệ.");
            return Task.CompletedTask;
        }, null, boss);
        api.MapGet("/tariffs", async (ShipDb db) => await db.Tariffs.OrderBy(t => t.RegionId).ThenBy(t => t.VehicleType!.SortOrder).ThenBy(t => t.Service).ToListAsync());
        api.Editable<Tariff>("/tariffs", "Bảng giá", (t, _) =>
        {
            AppError.If(t.BaseFee < 0 || t.BaseKm < 0 || t.StopFee < 0 || t.MaxKm <= 0 || t.Tiers is not { Count: >= 1 and <= 10 } || t.Tiers.Any(x => x.Price < 0 || x.To < 0), "Giá và quãng đường không được âm, cần ít nhất một bậc.");
            t.Tiers = t.Tiers.OrderBy(x => x.To == 0 ? decimal.MaxValue : x.To).ToList();
            AppError.If(t.Tiers[^1].To != 0, "Bậc cuối cần để trống mốc km để áp dụng cho phần còn lại.");
            AppError.If(t.Tiers.Select(x => x.To).Distinct().Count() != t.Tiers.Count, "Các mốc km phải khác nhau.");
            return Task.CompletedTask;
        }, null, boss);
        api.Remove<Tariff>("/tariffs", "Bảng giá", boss);
        api.MapGet("/extras", async (ShipDb db) => await db.Extras.OrderBy(t => t.SortOrder).ToListAsync());
        api.Editable<Extra>("/extras", "Dịch vụ thêm", (e, _) => { e.Code = e.Code.Need("mã dịch vụ", 20).ToUpperInvariant(); e.Name.Need("tên dịch vụ"); AppError.If(e.Amount < 0 || e.Kind == ExtraKind.Percent && e.Amount > 200, "Mức giá không hợp lệ."); return Task.CompletedTask; }, null, boss);
        api.MapGet("/peaks", async (ShipDb db) => await db.Peaks.OrderBy(t => t.From).ToListAsync());
        api.Editable<PeakRule>("/peaks", "Giờ cao điểm", (p, _) => { p.Name.Need("tên"); AppError.If(p.Percent is <= 0 or > 100 || p.From == p.To || p.Days.Any(d => d is < 0 or > 6), "Khung giờ hoặc mức tăng không hợp lệ."); return Task.CompletedTask; }, null, boss);
        api.Remove<PeakRule>("/peaks", "Giờ cao điểm", boss);
        api.MapGet("/vouchers", async (ShipDb db) => await db.Vouchers.OrderByDescending(t => t.Id).ToListAsync());
        api.Editable<Voucher>("/vouchers", "Mã giảm giá", (v, _) =>
        {
            v.Code = v.Code.Need("mã", 30).ToUpperInvariant(); v.Name.Need("tên chương trình");
            AppError.If(v.To < v.From, "Ngày kết thúc phải sau ngày bắt đầu.");
            AppError.If(v.Percent is < 0 or > 100 || v.Amount < 0 || v.Percent + v.Amount == 0 || v.MaxDiscount < 0 || v.MinFare < 0 || v.MaxUses < 0 || v.PerCustomer < 0, "Mức giảm không hợp lệ.");
            AppError.If(v.Percent > 0 && v.MaxDiscount == 0, "Giảm theo phần trăm cần có mức giảm tối đa.");
            return Task.CompletedTask;
        }, ["Used"], boss);
        api.MapGet("/taxes", async (ShipDb db) => await db.TaxRates.OrderByDescending(t => t.From).ToListAsync());
        api.Editable<TaxRate>("/taxes", "Tỷ lệ thuế", (t, _) => { AppError.If(t.Vat is < 0 or > 20 || t.Pit is < 0 or > 20 || t.CompanyVat is < 0 or > 20, "Tỷ lệ thuế từ 0 đến 20%."); return Task.CompletedTask; }, null, Role.Accountant);
        api.MapGet("/audit", async (ShipDb db, string? q, int? page, int? size) => await db.Audit.Where(a => q == null || q == "" || EF.Functions.ILike(a.Detail, "%" + q + "%") || EF.Functions.ILike(a.Action, "%" + q + "%") || EF.Functions.ILike(a.User!.FullName, "%" + q + "%")).OrderByDescending(a => a.Id).Select(a => new { a.Id, a.At, User = a.User!.FullName, a.Action, a.Detail }).Paged(page ?? 1, size)).Allow(Role.Operations, Role.Accountant).WholeCompany();
    }
}
