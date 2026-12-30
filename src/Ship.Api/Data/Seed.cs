using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;

namespace Ship.Api.Data;

public static class Seed
{
    public static async Task RunAsync(IServiceProvider sp, IConfiguration cfg, ILogger log)
    {
        var db = sp.GetRequiredService<ShipDb>();
        await db.Database.MigrateAsync();
        // CSDL cũ chưa có nhóm quyền: tạo nhóm hệ thống, xếp mỗi người vào nhóm theo vai trò để quyền như trước.
        await Perms.Ensure(db);
        // Tài khoản chỉ đọc và các view cho báo cáo: tạo lại mỗi lần chạy để luôn khớp với bảng.
        await sp.GetRequiredService<ReportDb>().Prepare(db);
        if (await db.Users.AnyAsync()) return;
        var password = cfg["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(password)) { password = Passwords.Generate(); log.LogWarning("Mật khẩu admin được sinh tự động: {Password}", password); }
        AddUser(db, "admin", "Quản trị hệ thống", Role.Admin, password);
        await Basics(db);
        await db.SaveChangesAsync();
        if (cfg["Seed:DemoPassword"] is { Length: >= 8 } demo)
        {
            try { await new Demo(db, log).Run(demo, int.TryParse(cfg["Seed:DemoDays"], out var n) ? n : 14); }
            catch (Exception ex) { log.LogError(ex, "Chưa tạo đủ dữ liệu mẫu; hệ thống vẫn chạy bình thường."); }
            finally { Clock.Freeze(null); }
        }
        db.ChangeTracker.Clear();
    }

    /// <summary>Những thứ cần có để nhận đơn đầu tiên. Mọi mức giá là số tạm, sửa trong cài đặt.</summary>
    public static async Task Basics(ShipDb db)
    {
        db.Settings.Add(new Setting { Hotline = "1900 0000", BankBin = "970436", BankAccount = "0000000000", BankHolder = "TAI KHOAN MAU" });
        db.TaxRates.AddRange(
            new TaxRate { From = new(2026, 7, 1), Vat = 3, Pit = 1.5m, CompanyVat = 8, Note = "Khấu trừ thay tài xế 3% + 1,5%. Kế toán xác nhận trước khi chạy thật" },
            new TaxRate { From = new(2027, 1, 1), Vat = 3, Pit = 1.5m, CompanyVat = 10, Note = "Hết thời gian giảm thuế GTGT. Sửa nếu có văn bản gia hạn" });
        foreach (var k in new[] { AccountKind.Bank, AccountKind.BankCod, AccountKind.Commission, AccountKind.TaxVat, AccountKind.TaxPit, AccountKind.Promo, AccountKind.Adjust }) db.Accounts.Add(new Account { Kind = k });
        Region hcm = new() { Code = "SG", Name = "TP. Hồ Chí Minh", Lat = 10.7769, Lng = 106.7009, RadiusKm = 45 }, hn = new() { Code = "HN", Name = "Hà Nội", Lat = 21.0285, Lng = 105.8542, RadiusKm = 40 };
        db.Regions.AddRange(hcm, hn);
        VehicleType[] v =
        [
            new() { Code = "XEMAY", Name = "Xe máy", Icon = "moto", MaxKg = 30, LengthCm = 50, WidthCm = 40, HeightCm = 50, MaxStops = 15, CommissionPercent = 20, SpeedKmh = 26, SortOrder = 1 },
            new() { Code = "BAGAC", Name = "Xe ba gác", Icon = "trike", MaxKg = 500, LengthCm = 200, WidthCm = 120, HeightCm = 100, MaxStops = 8, CommissionPercent = 18, SpeedKmh = 22, SortOrder = 2 },
            new() { Code = "VAN500", Name = "Xe van 500 kg", Icon = "van", MaxKg = 500, LengthCm = 170, WidthCm = 120, HeightCm = 120, MaxStops = 12, CommissionPercent = 18, SpeedKmh = 24, SortOrder = 3 },
            new() { Code = "TAI1000", Name = "Xe tải 1 tấn", Icon = "truck", MaxKg = 1000, LengthCm = 300, WidthCm = 160, HeightCm = 160, MaxStops = 10, CommissionPercent = 15, SpeedKmh = 22, Note = "Một số tuyến nội thành cấm tải theo giờ. Tài xế sẽ báo nếu phải đi vòng.", SortOrder = 4 },
            new() { Code = "TAI2000", Name = "Xe tải 2 tấn", Icon = "truck", MaxKg = 2000, LengthCm = 430, WidthCm = 180, HeightCm = 180, MaxStops = 10, CommissionPercent = 15, SpeedKmh = 22, Note = "Một số tuyến nội thành cấm tải theo giờ. Tài xế sẽ báo nếu phải đi vòng.", SortOrder = 5 }
        ];
        db.VehicleTypes.AddRange(v);
        await db.SaveChangesAsync();
        foreach (var (r, k) in new[] { (hcm, 1m), (hn, 1.05m) })
        {
            Tariff T(int i, ServiceKind s, decimal fee, decimal km, decimal stop, params (decimal, decimal)[] tiers) => new() { RegionId = r.Id, VehicleTypeId = v[i].Id, Service = s, BaseFee = (fee * k).Thousand(), BaseKm = km, StopFee = stop, Tiers = tiers.Select(t => new Tier { To = t.Item1, Price = Math.Round(t.Item2 * k / 100) * 100 }).ToList() };
            db.Tariffs.AddRange(
                T(0, ServiceKind.Now, 16_000, 2, 5_000, (10, 5_000), (25, 4_500), (0, 4_000)), T(0, ServiceKind.SameDay, 14_000, 5, 4_000, (15, 2_500), (0, 2_000)),
                T(1, ServiceKind.Now, 120_000, 3, 25_000, (15, 12_000), (0, 10_000)), T(2, ServiceKind.Now, 135_000, 3, 30_000, (15, 13_000), (0, 11_000)), T(2, ServiceKind.SameDay, 90_000, 5, 20_000, (0, 8_000)),
                T(3, ServiceKind.Now, 190_000, 3, 40_000, (15, 16_000), (0, 13_000)), T(4, ServiceKind.Now, 260_000, 3, 50_000, (15, 20_000), (0, 16_000)));
        }
        int[] big = [v[1].Id, v[2].Id, v[3].Id, v[4].Id];
        db.Extras.AddRange(
            new Extra { Code = "TUIGIU", Name = "Túi giữ nhiệt", Amount = 5_000, VehicleTypeIds = [v[0].Id], Description = "Cho đồ ăn, thức uống, hàng lạnh", SortOrder = 1 },
            new Extra { Code = "CONGKENH", Name = "Hàng cồng kềnh", Amount = 10_000, VehicleTypeIds = [v[0].Id], Description = "Hàng tới 60 x 50 x 60 cm", SortOrder = 2 },
            new Extra { Code = "GIAOTAY", Name = "Giao tận tay", Amount = 5_000, Description = "Tài xế lên tận cửa, giao đúng người nhận", SortOrder = 3 },
            new Extra { Code = "HAICHIEU", Name = "Giao hai chiều", Kind = ExtraKind.Percent, Amount = 70, Description = "Mang hàng hoặc chứng từ quay lại điểm lấy", SortOrder = 4 },
            new Extra { Code = "BOCXEP1", Name = "Tài xế bốc xếp một đầu", Amount = 60_000, VehicleTypeIds = [.. big], AllToDriver = true, Description = "Bốc lên hoặc dỡ xuống tại sàn xe", SortOrder = 5 },
            new Extra { Code = "BOCXEP2", Name = "Tài xế bốc xếp hai đầu", Amount = 110_000, VehicleTypeIds = [.. big], AllToDriver = true, Description = "Bốc lên và dỡ xuống tại sàn xe", SortOrder = 6 },
            new Extra { Code = "PHUXE", Name = "Thêm một người bốc xếp", Amount = 180_000, VehicleTypeIds = [.. big], AllToDriver = true, Description = "Đi cùng tài xế cả chuyến", SortOrder = 7 });
        db.Peaks.AddRange(new PeakRule { Name = "Cao điểm sáng", Days = [1, 2, 3, 4, 5], From = new(7, 0), To = new(9, 0), Percent = 10 }, new PeakRule { Name = "Cao điểm chiều", Days = [1, 2, 3, 4, 5], From = new(16, 30), To = new(19, 0), Percent = 15 }, new PeakRule { Name = "Giao đêm", From = new(22, 0), To = new(5, 0), Percent = 20 });
        await db.SaveChangesAsync();
    }

    public static User AddUser(ShipDb db, string name, string full, Role role, string password, params int[] regions)
    {
        var u = new User { UserName = name, FullName = full, Role = role, RegionIds = [.. regions], GroupIds = Perms.GroupOf(db, role) is { } g ? [g] : [] };
        Passwords.Set(u, password);
        return db.Users.Add(u).Entity;
    }
}
