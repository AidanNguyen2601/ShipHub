using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record DriverReq(string? Phone, int RegionId, int VehicleTypeId, DriverDocReq Doc);
public record DriverState(DriverStatus Status, string? Note);
public record CustomerReq(string? Phone, string? Name, CustomerKind Kind, string? Email, string? Address, string? TaxCode, string? InvoiceName, string? BankBin, string? BankAccount, string? BankHolder, decimal CreditLimit, string? Note, bool IsActive = true);
public record AdjustReq(decimal Amount, string? Reason);

/// <summary>Hồ sơ tài xế: đăng ký, duyệt giấy tờ, khóa, thu nhập.</summary>
public static class Drivers
{
    public static async Task<Driver> Create(Ops ops, DriverSignUp r)
    {
        var db = ops.Db;
        var d = new Driver { Phone = r.Phone.Phone(), FullName = r.FullName.Need("họ tên", 100), RegionId = r.RegionId, VehicleTypeId = r.VehicleTypeId, Plate = r.Plate.Plate(), VehicleName = r.VehicleName.Cut(100), CreatedAt = Clock.UtcNow };
        AppError.If(await db.Drivers.AnyAsync(x => x.Phone == d.Phone), "Số điện thoại này đã đăng ký tài xế.");
        AppError.If(!await db.Regions.AnyAsync(x => x.Id == d.RegionId && x.IsActive) || !await db.VehicleTypes.AnyAsync(x => x.Id == d.VehicleTypeId && x.IsActive), "Chọn khu vực và loại xe.");
        AppError.If(await db.Drivers.AnyAsync(x => x.Plate == d.Plate && x.Status != DriverStatus.Rejected), "Biển số này đã có tài xế đăng ký.");
        do d.Code = "TX" + Ops.Code(5); while (await db.Drivers.AnyAsync(x => x.Code == d.Code));
        Passwords.Set(d, r.Password ?? "");
        db.Drivers.Add(d);
        await db.SaveChangesAsync();
        ops.OpenAccounts(d, null);
        await db.SaveChangesAsync();
        return d;
    }
    public static void Fill(Driver d, DriverDocReq r)
    {
        (d.FullName, d.Address, d.TaxCode, d.LicenseNo) = (r.FullName.Need("họ tên", 100), r.Address.Cut(300), r.TaxCode.Cut(20), r.LicenseNo.Cut(20));
        var id = r.CitizenId.Cut(20);
        AppError.If(id != "" && (id.Length != 12 || !id.All(char.IsAsciiDigit)), "Số căn cước gồm 12 chữ số.");
        (d.CitizenId, d.LicenseExpiry, d.InsuranceExpiry, d.InspectionExpiry, d.Plate, d.VehicleName) = (id, r.LicenseExpiry, r.InsuranceExpiry, r.InspectionExpiry, r.Plate.Plate(), r.VehicleName.Cut(100));
    }
    public static async Task<object> Earnings(ShipDb db, int id, DateOnly from, DateOnly to)
    {
        AppError.If(to < from || to.DayNumber - from.DayNumber > 400, "Khoảng ngày không hợp lệ.");
        var (a, b) = (from.Start(), to.AddDays(1).Start());
        var rows = await db.Orders.AsNoTracking().Where(o => o.Trip!.DriverId == id && o.DoneAt >= a && o.DoneAt < b && (o.Status == OrderStatus.Completed || o.CancelFee > 0)).Select(o => new { At = o.DoneAt!.Value, Gross = o.Status == OrderStatus.Completed ? o.Fare + o.ReturnFee : o.CancelFee, o.Tolls, o.Commission, o.Vat, o.Pit, o.DriverNet, o.DistanceM, Done = o.Status == OrderStatus.Completed, Cod = o.Stops.Where(s => s.Status == StopStatus.Done).Sum(s => s.Cod) }).ToListAsync();
        return new
        {
            total = new { orders = rows.Count(r => r.Done), gross = rows.Sum(r => r.Gross), tolls = rows.Sum(r => r.Tolls), commission = rows.Sum(r => r.Commission), vat = rows.Sum(r => r.Vat), pit = rows.Sum(r => r.Pit), net = rows.Sum(r => r.DriverNet), km = Math.Round(rows.Sum(r => r.DistanceM) / 1000.0, 1), cod = rows.Sum(r => r.Cod) },
            days = rows.GroupBy(r => DateOnly.FromDateTime(r.At.Local())).OrderBy(g => g.Key).Select(g => new { date = g.Key, orders = g.Count(r => r.Done), net = g.Sum(r => r.DriverNet) })
        };
    }
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/drivers", async (ShipDb db, Me me, string? tab, string? q, int? region, int? vehicle, int? page, int? size) =>
        {
            var (text, soon, today) = (q.Cut(60), Clock.Today.AddDays(30), Clock.Today);
            region = me.Region(region);
            var x = db.Drivers.AsNoTracking().Mine(me).Where(d => (region == null || d.RegionId == region) && (vehicle == null || d.VehicleTypeId == vehicle));
            x = tab switch { "pending" => x.Where(d => d.Status == DriverStatus.Pending), "active" => x.Where(d => d.Status == DriverStatus.Active), "online" => x.Where(d => d.Online), "blocked" => x.Where(d => d.Status == DriverStatus.Suspended || d.Status == DriverStatus.Rejected || d.Status == DriverStatus.NeedMore), "expiring" => x.Where(d => d.Status == DriverStatus.Active && (d.LicenseExpiry < soon || d.InsuranceExpiry < soon || d.InspectionExpiry < soon)), _ => x };
            if (text != "") { var p = text.Where(char.IsAsciiLetterOrDigit).ToArray(); var plate = new string(p).ToUpperInvariant(); x = x.Where(d => d.Phone.Contains(text) || d.Code == text.ToUpper() || EF.Functions.ILike(d.FullName, "%" + text + "%") || plate != "" && d.Plate.Contains(plate)); }
            var from = Clock.UtcNow.AddDays(-30);
            return await x.OrderByDescending(d => d.Id).Select(d => new { d.Id, d.Code, d.FullName, d.Phone, d.Plate, d.VehicleName, Vehicle = d.VehicleType!.Name, d.VehicleType.Icon, Region = d.Region!.Name, d.Status, d.Online, d.SeenAt, d.CreatedAt, d.LicenseExpiry, d.InsuranceExpiry, d.InspectionExpiry, Rating = d.RatingCount == 0 ? 5 : Math.Round((double)d.RatingSum / (d.RatingCount == 0 ? 1 : d.RatingCount), 2), d.RatingCount, Balance = db.Accounts.Where(a => a.Kind == AccountKind.Driver && a.DriverId == d.Id).Select(a => a.Balance).First(), Done = db.Orders.Count(o => o.Trip!.DriverId == d.Id && o.Status == OrderStatus.Completed && o.DoneAt > from) }).Paged(page ?? 1, size);
        }).Allow(Role.DriverCare, Role.Operations, Role.Dispatcher, Role.Support, Role.Accountant);
        api.MapGet("/drivers/{id:int}", async (int id, ShipDb db, Me me) =>
        {
            var d = await db.Drivers.AsNoTracking().Mine(me).Include(x => x.VehicleType).Include(x => x.Region).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Tài xế");
            var private_ = me.Is(Role.DriverCare, Role.Operations);
            if (!private_) { d.CitizenId = d.CitizenId.Hide(); d.LicenseNo = d.LicenseNo.Hide(); if (!me.Is(Role.Accountant)) d.BankAccount = d.BankAccount.Hide(); }
            var from = Clock.UtcNow.AddDays(-30);
            var a = await db.Accounts.AsNoTracking().FirstAsync(x => x.Kind == AccountKind.Driver && x.DriverId == id);
            return new
            {
                driver = d, wallet = new { a.Id, a.Balance, a.Held, a.Free }, needDocs = Files.Docs,
                docs = private_ ? await db.Files.Where(f => f.Owner.StartsWith("doc-") && f.Owner.EndsWith(":" + id)).OrderBy(f => f.At).Select(f => new { f.Id, f.Owner, f.At }).ToListAsync() : [],
                offers = await db.Offers.Where(o => o.DriverId == id && o.SentAt > from && o.Answer != null).GroupBy(o => o.Answer).Select(g => new { g.Key, N = g.Count() }).ToListAsync(),
                reviews = await db.Orders.Where(o => o.Trip!.DriverId == id && o.Stars != null).OrderByDescending(o => o.DoneAt).Take(20).Select(o => new { o.Id, o.Code, o.Stars, o.Review, o.DoneAt }).ToListAsync()
            };
        }).Allow(Role.DriverCare, Role.Operations, Role.Dispatcher, Role.Support, Role.Accountant);
        api.MapGet("/drivers/{id:int}/earnings", async (int id, DateOnly from, DateOnly to, ShipDb db, Me me) => { await me.Driver(db, id); return await Earnings(db, id, from, to); }).Allow(Role.DriverCare, Role.Operations, Role.Accountant);
        Role[] care = [Role.DriverCare, Role.Operations];
        api.MapPost("/drivers", (DriverReq r, Ops ops) => ops.Run(async () =>
        {
            ops.Me.Need(r.RegionId);
            var password = Passwords.Generate();
            var d = await Create(ops, new(r.Phone, r.Doc.FullName, password, r.RegionId, r.VehicleTypeId, r.Doc.Plate, r.Doc.VehicleName));
            Fill(d, r.Doc);
            (d.BankBin, d.BankAccount, d.BankHolder) = (r.Doc.BankBin.Bin(), r.Doc.BankAccount.Cut(30), r.Doc.BankHolder.Cut(100).ToUpperInvariant());
            ops.Log("Thêm tài xế", $"{d.FullName} {d.Phone}");
            return new { d.Id, d.FullName, userName = d.Phone, password };
        })).Allow(care);
        api.MapPut("/drivers/{id:int}", (int id, DriverReq r, Ops ops) => ops.Run(async () =>
        {
            var d = await ops.Db.Drivers.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Tài xế");
            ops.Me.Need(r.RegionId);
            AppError.If((d.VehicleTypeId != r.VehicleTypeId || d.RegionId != r.RegionId) && await ops.Db.Trips.AnyAsync(t => t.DriverId == id && t.Status == TripStatus.Active), "Tài xế đang chạy chuyến, chưa đổi loại xe hoặc khu vực được.");
            var phone = r.Phone.Phone();
            AppError.If(await ops.Db.Drivers.AnyAsync(x => x.Phone == phone && x.Id != id), "Số điện thoại này đã có tài xế khác dùng.");
            Fill(d, r.Doc);
            (d.Phone, d.RegionId, d.VehicleTypeId) = (phone, r.RegionId, r.VehicleTypeId);
            (d.BankBin, d.BankAccount, d.BankHolder) = (r.Doc.BankBin.Bin(), r.Doc.BankAccount.Cut(30), r.Doc.BankHolder.Cut(100).ToUpperInvariant());
            ops.Log("Sửa hồ sơ tài xế", $"{d.FullName} {d.Phone}");
        })).Allow(care);
        api.MapPost("/drivers/{id:int}/status", (int id, DriverState r, Ops ops) => ops.Run(async () =>
        {
            var d = await ops.Db.Drivers.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Tài xế");
            var note = r.Status == DriverStatus.Active ? r.Note.Cut(500) : r.Note.Need("lý do", 500);
            if (r.Status == DriverStatus.Active)
            {
                AppError.If(d.CitizenId == "" || d.LicenseNo == "" || d.LicenseExpiry is null || d.InsuranceExpiry is null, "Hồ sơ còn thiếu số căn cước, giấy phép lái xe hoặc bảo hiểm.");
                if (Ops.Expired(d) is { } doc) throw new AppError($"{doc} đã hết hạn.");
                var have = await ops.Db.Files.Where(f => f.Owner.StartsWith("doc-") && f.Owner.EndsWith(":" + id)).Select(f => f.Owner).Distinct().CountAsync();
                AppError.If(!ops.NoPhoto && have < Files.Docs.Length, $"Mới có {have} trên {Files.Docs.Length} ảnh giấy tờ.");
                d.ApprovedAt ??= Clock.UtcNow;
            }
            else d.Online = false;
            if (d.Status != r.Status) ops.TellDriver(d.Id, NoticeKind.Account, r.Status switch { DriverStatus.Active => "Hồ sơ đã được duyệt", DriverStatus.NeedMore => "Hồ sơ cần bổ sung", DriverStatus.Rejected => "Hồ sơ chưa được duyệt", DriverStatus.Suspended => "Tài khoản tạm khóa", _ => "Hồ sơ đang được xem lại" }, r.Status == DriverStatus.Active ? "Bật nhận đơn trong app để bắt đầu chạy." : note);
            (d.Status, d.StatusNote) = (r.Status, note);
            ops.Log("Đổi trạng thái tài xế", $"{d.FullName}: {r.Status}. {note}");
        })).Allow(care);
        api.MapPost("/drivers/{id:int}/reset-password", (int id, Ops ops) => ops.Run(async () => { var d = await ops.Db.Drivers.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Tài xế"); return Auth.Reset(ops, d, d.Phone, d.FullName); })).Allow(care);
    }
}

public static class Customers
{
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/customers").Allow(Role.Support, Role.Operations, Role.Dispatcher, Role.Accountant);
        g.MapGet("/", async (ShipDb db, Me me, string? q, CustomerKind? kind, string? tab, int? page, int? size) =>
        {
            var (text, from) = (q.Cut(60), Clock.UtcNow.AddDays(-30));
            var x = db.Customers.AsNoTracking().Mine(me, db).Where(c => (kind == null || c.Kind == kind) && (text == "" || c.Phone.Contains(text) || EF.Functions.ILike(c.Name, "%" + text + "%")));
            if (tab == "debt") x = x.Where(c => db.Accounts.Any(a => a.Kind == AccountKind.Wallet && a.CustomerId == c.Id && a.Balance < 0));
            return await x.OrderByDescending(c => c.Id).Select(c => new { c.Id, c.Phone, c.Name, c.Kind, c.IsActive, c.CreditLimit, c.CreatedAt, HasBank = c.BankAccount != "", Wallet = db.Accounts.Where(a => a.Kind == AccountKind.Wallet && a.CustomerId == c.Id).Select(a => a.Balance).First(), Cod = db.Accounts.Where(a => a.Kind == AccountKind.Cod && a.CustomerId == c.Id).Select(a => a.Balance).First(), Orders = db.Orders.Count(o => o.CustomerId == c.Id && o.CreatedAt > from) }).Paged(page ?? 1, size);
        });
        g.MapGet("/{id:int}", async (int id, ShipDb db, Ops ops, Me me) =>
        {
            var c = await db.Customers.AsNoTracking().Mine(me, db).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khách hàng");
            if (!me.Is(Role.Accountant, Role.Operations)) c.BankAccount = c.BankAccount.Hide();
            // Ví và thu hộ là số liệu toàn công ty của khách; người giới hạn khu vực chỉ thấy đơn trong khu vực.
            return new { customer = c, money = me.Limited() ? null : await CustomerApi.WalletOf(ops, id, 1), stats = await db.Orders.Mine(me).Where(o => o.CustomerId == id).GroupBy(o => o.Status).Select(x => new { x.Key, N = x.Count(), Total = x.Sum(o => o.Fare + o.ReturnFee - o.Discount) }).ToListAsync() };
        });
        async Task<object> Save(int id, CustomerReq r, Ops ops) => await ops.Run(async () =>
        {
            var db = ops.Db;
            var c = id == 0 ? new Customer { CreatedAt = Clock.UtcNow } : await db.Customers.Mine(ops.Me, db).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khách hàng");
            var phone = r.Phone.Phone();
            AppError.If(await db.Customers.AnyAsync(x => x.Phone == phone && x.Id != id), "Số điện thoại này đã có khách khác dùng.");
            AppError.If(r.CreditLimit is < 0 or > 1_000_000_000, "Hạn mức nợ không hợp lệ.");
            AppError.If(r.CreditLimit != c.CreditLimit && !ops.Me.Is(Role.Accountant), "Hạn mức nợ do kế toán đặt.");
            (c.Phone, c.Name, c.Kind, c.Email, c.Address, c.TaxCode, c.InvoiceName, c.CreditLimit, c.Note, c.IsActive) = (phone, r.Name.Need("tên khách", 100), r.Kind, r.Email.Mail(), r.Address.Cut(300), r.TaxCode.Cut(20), r.InvoiceName.Cut(200), r.CreditLimit, r.Note.Cut(1000), r.IsActive);
            // Người không xem được số tài khoản đầy đủ thì cũng không ghi đè.
            if (ops.Me.Is(Role.Accountant, Role.Operations)) (c.BankBin, c.BankAccount, c.BankHolder) = (r.BankBin.Bin(), r.BankAccount.Cut(30), r.BankHolder.Cut(100).ToUpperInvariant());
            Credential? made = null;
            if (id == 0) { var p = Passwords.Generate(); Passwords.Set(c, p); db.Customers.Add(c); await db.SaveChangesAsync(); ops.OpenAccounts(null, c); made = new(c.Phone, c.Name, p); }
            ops.Log(id == 0 ? "Thêm khách" : "Sửa khách", $"{c.Name} {c.Phone}, hạn mức {c.CreditLimit.Vnd()}");
            return new { c.Id, made };
        });
        g.MapPost("/", (CustomerReq r, Ops ops) => Save(0, r, ops)).Allow(Role.Support, Role.Operations, Role.Accountant);
        g.MapPut("/{id:int}", (int id, CustomerReq r, Ops ops) => Save(id, r, ops)).Allow(Role.Support, Role.Operations, Role.Accountant);
        g.MapPost("/{id:int}/reset-password", (int id, Ops ops) => ops.Run(async () => { var c = await ops.Db.Customers.Mine(ops.Me, ops.Db).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khách hàng"); return Auth.Reset(ops, c, c.Phone, c.Name); })).Allow(Role.Support, Role.Operations);
        g.MapGet("/{id:int}/statement", async (int id, DateOnly from, DateOnly to, ShipDb db, Me me) =>
        {
            me.Whole();
            var (a, b) = (from.Start(), to.AddDays(1).Start());
            var acc = await db.Accounts.Where(x => x.Kind == AccountKind.Wallet && x.CustomerId == id).Select(x => x.Id).FirstOrDefaultAsync();
            return new
            {
                opening = await db.Entries.Where(e => e.AccountId == acc && e.Txn!.At < a).SumAsync(e => e.Amount),
                rows = await db.Entries.Where(e => e.AccountId == acc && e.Txn!.At >= a && e.Txn.At < b).OrderBy(e => e.Id).Select(e => new { e.Id, e.Txn!.At, e.Txn.OrderCode, e.Label, e.Amount, e.After }).ToListAsync()
            };
        }).Allow(Role.Accountant, Role.Operations, Role.Support);
    }
}
