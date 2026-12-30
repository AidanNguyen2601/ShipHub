using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Modules;

namespace Ship.Api.Data;

/// <summary>Bản đồ không gọi mạng, cho dữ liệu mẫu và kiểm thử.</summary>
public class GuessMap : IMap
{
    public Task<List<PlaceHit>> Search(string q, Pt? near) => Task.FromResult(Landmarks.All.Where(p => MapService.Fold(p.Name).Contains(MapService.Fold(q))).ToList());
    public Task<PlaceHit?> Reverse(Pt at) => Task.FromResult<PlaceHit?>(null);
    public Task<RoadPath> Route(IReadOnlyList<Pt> points) => Task.FromResult(Geo.Guess(points));
    public Task<object> Tiles() => Task.FromResult<object>(new { provider = "off" });
}

/// <summary>Dữ liệu mẫu: chạy lại nhiều ngày giao hàng bằng đúng nghiệp vụ thật, theo thứ tự thời gian, nên ví và sổ khớp nhau.</summary>
public class Demo(ShipDb db, ILogger log)
{
    private readonly Random _r = new(20263);
    private readonly Me _me = new();
    private Ops _ops = null!;
    private DateTimeOffset _now;
    private readonly PriorityQueue<(int Region, Func<Task> Act), (long, int)> _todo = new();
    private int _n;
    private readonly Dictionary<int, (DateTimeOffset Free, Pt At, int Vehicle, int Region)> _d = [];
    private List<Customer> _shops = [], _people = [];
    private Dictionary<string, User> _u = [];
    private Dictionary<string, VehicleType> _v = [];

    private T One<T>(IReadOnlyList<T> l) => l[_r.Next(l.Count)];
    private bool Chance(double p) => _r.NextDouble() < p;
    private void Plan(DateTimeOffset at, int region, Func<Task> act) { if (at < _now) _todo.Enqueue((region, act), (at.UtcTicks, _n++)); }
    private void As(User? u = null, Customer? c = null, int? driver = null, string name = "") => (_me.User, _me.CustomerId, _me.DriverId, _me.Shown) = (u ?? new() { IsActive = false }, c?.Id, driver, c?.Name ?? name);

    private static readonly string[] Ho = ["Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Vũ", "Đặng", "Bùi", "Đỗ", "Ngô", "Dương", "Lý"], Dem = ["Thị", "Văn", "Minh", "Thu", "Đức", "Ngọc", "Quang", "Hoài", "Thanh", "Khánh"], Ten = ["Hà", "An", "Bình", "Linh", "Nam", "Phương", "Tuấn", "Trang", "Hải", "Mai", "Long", "Yến", "Sơn", "Vy", "Khoa", "Thảo"];
    private static readonly string[] Small = ["Quần áo", "Mỹ phẩm", "Tài liệu", "Phụ kiện điện thoại", "Bánh kem", "Hoa tươi", "Sách", "Đồ ăn", "Giày dép", "Thực phẩm chức năng"], Big = ["Tủ lạnh cũ", "Bàn ghế văn phòng", "Vật liệu xây dựng", "Máy giặt", "Hàng triển lãm", "Đồ chuyển trọ"];
    private string Person() => $"{One(Ho)} {One(Dem)} {One(Ten)}";
    private StopReq Spot(PlaceHit[] city, decimal cod = 0, string? name = null, string? phone = null, PlaceHit? at = null, string? code = null)
    {
        var p = at ?? One(city);
        var (la, ln) = at is null ? (p.Lat + (_r.NextDouble() - 0.5) * 0.014, p.Lng + (_r.NextDouble() - 0.5) * 0.014) : (p.Lat, p.Lng);
        return new(Math.Round(la, 5), Math.Round(ln, 5), at is null ? $"{_r.Next(3, 480)} {p.Address}" : p.Address, name ?? Person(), phone ?? $"0933{_r.Next(100000, 999999)}", at is null && Chance(0.3) ? $"Lầu {_r.Next(1, 9)}" : "", "", cod, code);
    }

    public async Task Run(string password, int days)
    {
        _now = Clock.UtcNow;
        _ops = new Ops(db, _me, new GuessMap()) { NoPhoto = true, Mute = true };
        var start = Clock.Today.AddDays(-days);
        Clock.Freeze(start.At(new(5, 0)));
        var (sg, hn) = (await db.Regions.FirstAsync(r => r.Code == "SG"), await db.Regions.FirstAsync(r => r.Code == "HN"));
        _v = await db.VehicleTypes.ToDictionaryAsync(v => v.Code);
        _u = new[] { ("chu", "Phan Gia Bảo", Role.Owner), ("quanly", "Đỗ Thu Ngân", Role.Operations), ("dieuphoi", "Lê Hoài Nam", Role.Dispatcher), ("doitac", "Trần Khánh Vy", Role.DriverCare), ("ketoan", "Vũ Thanh Mai", Role.Accountant), ("cskh", "Ngô Minh Trang", Role.Support) }.ToDictionary(x => x.Item1, x => Seed.AddUser(db, x.Item1, x.Item2, x.Item3, password));
        _u["dieuphoihn"] = Seed.AddUser(db, "dieuphoihn", "Hoàng Đức Sơn", Role.Dispatcher, password, hn.Id);
        await db.SaveChangesAsync();
        var hash = _u["chu"].PasswordHash;

        // ---------- Khách ----------
        Customer C(int n, string name, CustomerKind kind, decimal limit = 0, bool bank = true, string tax = "") => new() { Phone = $"09010000{n:00}", Name = name, Kind = kind, PasswordHash = hash, CreatedAt = Clock.UtcNow, CreditLimit = limit, TaxCode = tax, InvoiceName = tax == "" ? "" : name, Email = kind == CustomerKind.Person ? "" : $"khach{n}@example.com", BankBin = bank ? "970436" : "", BankAccount = bank ? $"00000000{n:00}" : "", BankHolder = bank ? VietQr.Ascii(name).ToUpperInvariant() : "" };
        _shops = [C(1, "Shop Mộc An", CustomerKind.Shop), C(2, "Tiệm hoa Cỏ Lá", CustomerKind.Shop), C(3, "Mỹ phẩm Nhà Sen", CustomerKind.Shop), C(4, "Phụ kiện Số Nhanh", CustomerKind.Shop, bank: false), C(5, "Sách cũ Bến Nghé", CustomerKind.Shop), C(6, "Công ty Nội thất Đông Dương (mẫu)", CustomerKind.Company, 30_000_000, tax: "0000000051"), C(7, "Bếp Hà Thành", CustomerKind.Shop)];
        _people = [C(11, "Lý Thu Phương", CustomerKind.Person), C(12, "Bùi Quang Khoa", CustomerKind.Person, bank: false), C(13, "Đặng Ngọc Linh", CustomerKind.Person, bank: false), C(14, "Phạm Đức Long", CustomerKind.Person), C(15, "Dương Hoài Yến", CustomerKind.Person, bank: false)];
        db.Customers.AddRange(_shops); db.Customers.AddRange(_people);
        // ---------- Tài xế ----------
        var drivers = new List<Driver>();
        void D(int count, string vehicle, Region region, PlaceHit[] city)
        {
            for (var i = 0; i < count; i++)
            {
                var (n, p) = (drivers.Count + 1, One(city));
                var moto = vehicle == "XEMAY";
                drivers.Add(new Driver
                {
                    Code = $"TX{n:000}M", Phone = $"09110000{n:00}", FullName = Person(), PasswordHash = hash, RegionId = region.Id, VehicleTypeId = _v[vehicle].Id, Plate = region.Code == "SG" ? moto ? $"59X{_r.Next(1, 4)}{_r.Next(10000, 99999)}" : $"51D{_r.Next(10000, 99999)}" : moto ? $"29B{_r.Next(1, 3)}{_r.Next(10000, 99999)}" : $"29H{_r.Next(10000, 99999)}",
                    VehicleName = moto ? One(new[] { "Honda Wave", "Honda Vision", "Yamaha Sirius", "Honda Air Blade" }) : vehicle == "BAGAC" ? "Ba gác máy" : vehicle == "VAN500" ? "Suzuki Blind Van" : "Hyundai Porter", Address = region.Name, CitizenId = $"0790000000{n:00}", TaxCode = "", LicenseNo = $"7900000000{n:00}", LicenseExpiry = Clock.Today.AddYears(4), InsuranceExpiry = Clock.Today.AddDays(200 + n * 9), InspectionExpiry = moto ? null : Clock.Today.AddDays(150 + n * 11),
                    BankBin = "970436", BankAccount = $"11110000{n:00}", BankHolder = "TAI XE MAU", Status = DriverStatus.Active, CreatedAt = Clock.UtcNow, ApprovedAt = Clock.UtcNow, Lat = p.Lat, Lng = p.Lng, SeenAt = Clock.UtcNow, Bot = true
                });
            }
        }
        D(15, "XEMAY", sg, Landmarks.Hcm); D(3, "BAGAC", sg, Landmarks.Hcm); D(3, "VAN500", sg, Landmarks.Hcm); D(2, "TAI1000", sg, Landmarks.Hcm); D(2, "TAI2000", sg, Landmarks.Hcm); D(5, "XEMAY", hn, Landmarks.Hn);
        drivers[4].InsuranceExpiry = Clock.Today.AddDays(days + 12);
        foreach (var (name, state, note) in new[] { ("Tạ Minh Hùng", DriverStatus.Pending, ""), ("Cao Văn Tín", DriverStatus.NeedMore, "Ảnh giấy phép lái xe bị mờ, vui lòng chụp lại."), ("Mai Quốc Việt", DriverStatus.Suspended, "Bị khóa 7 ngày do giữ hàng quá giờ.") })
        {
            var n = drivers.Count + 1;
            drivers.Add(new Driver { Code = $"TX{n:000}M", Phone = $"09110000{n:00}", FullName = name, PasswordHash = hash, RegionId = sg.Id, VehicleTypeId = _v["XEMAY"].Id, Plate = $"59X1{_r.Next(10000, 99999)}", VehicleName = "Honda Wave", CitizenId = $"0790000000{n:00}", LicenseNo = $"7900000000{n:00}", LicenseExpiry = Clock.Today.AddYears(3), InsuranceExpiry = Clock.Today.AddDays(300), Status = state, StatusNote = note, CreatedAt = _now.AddHours(-_r.Next(3, 40)) });
        }
        db.Drivers.AddRange(drivers);
        await db.SaveChangesAsync();
        foreach (var c in _shops.Concat(_people)) _ops.OpenAccounts(null, c);
        foreach (var d in drivers) { _ops.OpenAccounts(d, null); if (d.Status == DriverStatus.Active) _d[d.Id] = (Clock.UtcNow, new(d.Lat!.Value, d.Lng!.Value), d.VehicleTypeId, d.RegionId); }
        db.Vouchers.AddRange(
            new Voucher { Code = "CHAOBAN", Name = "Giảm 20.000 đ đơn đầu tiên", Amount = 20_000, From = start, To = Clock.Today.AddDays(120), FirstOrder = true, IsPublic = true },
            new Voucher { Code = "SHIPNHANH", Name = "Giảm 15%, tối đa 25.000 đ", Percent = 15, MaxDiscount = 25_000, MinFare = 30_000, From = start, To = Clock.Today.AddDays(60), PerCustomer = 20, IsPublic = true },
            new Voucher { Code = "GOMDON", Name = "Giảm 5.000 đ mỗi đơn trong ngày", Amount = 5_000, From = start, To = Clock.Today.AddDays(60), PerCustomer = 0, Service = ServiceKind.SameDay, MaxUses = 500, IsPublic = true });
        await db.SaveChangesAsync();

        // ---------- Nạp ví ban đầu ----------
        As(_u["ketoan"]);
        await _ops.Run(async () =>
        {
            foreach (var d in drivers.Where(d => d.Status == DriverStatus.Active)) { var q = await _ops.TopUp(await _ops.DriverAccount(d.Id), _r.Next(3, 8) * 500_000); await db.SaveChangesAsync(); await _ops.DoneCash(q.Id, "FT0" + q.Code); }
            foreach (var c in _shops) { var q = await _ops.TopUp(await _ops.CustomerAccount(AccountKind.Wallet, c.Id), _r.Next(4, 10) * 1_000_000); await db.SaveChangesAsync(); await _ops.DoneCash(q.Id, "FT1" + q.Code); }
            await _ops.Post(TxnKind.Transfer, "Chuyển quỹ thu hộ ban đầu", null, (await _ops.Company(AccountKind.Bank), "Chuyển sang tài khoản thu hộ", 20_000_000), (await _ops.Company(AccountKind.BankCod), "Tài khoản thu hộ", -20_000_000));
        });

        // ---------- Từng ngày ----------
        for (var day = start; day <= Clock.Today.AddDays(days); day = day.AddDays(1))
        {
            var (date, weekend) = (day, day.DayOfWeek is DayOfWeek.Sunday);
            var count = (weekend ? 9 : 14) + _r.Next(0, 6);
            for (var i = 0; i < count; i++)
            {
                var hour = One(new[] { 7, 8, 9, 9, 10, 10, 11, 11, 12, 13, 14, 15, 15, 16, 17, 17, 18, 19, 20 });
                Plan(date.At(new(hour, _r.Next(0, 60), _r.Next(0, 60))), Chance(0.82) ? sg.Id : hn.Id, null!);
            }
        }
        Clock.Freeze(start.At(new(5, 0)));
        // Lịch đặt đơn, gom chuyến, trả tiền thu hộ được xếp lại theo giờ rồi chạy lần lượt.
        var seeds = new List<((int Region, Func<Task> Act) E, (long, int) P)>();
        while (_todo.TryDequeue(out var e, out var p)) seeds.Add((e, p));
        foreach (var (e, p) in seeds) { var (region, at) = (e.Region, new DateTimeOffset(p.Item1, TimeSpan.Zero)); Plan(at, region, () => NewOrder(region == sg.Id ? sg : hn, at)); }
        for (var day = start; day.Start() < _now; day = day.AddDays(1))
        {
            var date = day;
            for (var i = 0; i < 16 + _r.Next(0, 7); i++) Plan(date.At(new(_r.Next(7, 15), _r.Next(0, 60))), sg.Id, () => NewSameDay(sg));
            foreach (var t in new[] { new TimeOnly(10, 30), new TimeOnly(15, 0) }) Plan(date.At(t), sg.Id, () => Batch(sg));
            if (date.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Friday) { Plan(date.At(new(9, 5)), 0, async () => { As(_u["ketoan"]); await _ops.CodBatch(50_000); }); Plan(date.At(new(10, 15)), 0, PayWaiting); }
        }
        for (var day = start; day.Start() < _now; day = day.AddDays(1)) Plan(day.At(new(6, 0)), 0, Refill);
        while (_todo.TryDequeue(out var e, out var p))
        {
            Clock.Freeze(new DateTimeOffset(p.Item1, TimeSpan.Zero));
            try { await _ops.Run(e.Region, e.Act); }
            catch (AppError x) { log.LogDebug("Bỏ một việc mẫu: {Message}", x.Message); }
            db.ChangeTracker.Clear();
        }
        Clock.Freeze(null);
        await Today(sg);
        await Staff(password, hn);
        log.LogInformation("Đã tạo {N} đơn mẫu", await db.Orders.CountAsync());
    }

    /// <summary>Đầu ngày, tài xế có ví gần cạn nạp lại tiền mặt đã thu.</summary>
    private async Task Refill()
    {
        As(_u["ketoan"]);
        foreach (var id in await db.Accounts.Where(a => a.Kind == AccountKind.Driver && a.Balance < 1_500_000 && _d.Keys.Contains(a.DriverId!.Value)).OrderBy(a => a.Id).Select(a => a.DriverId!.Value).ToListAsync())
        { var q = await _ops.TopUp(await _ops.DriverAccount(id), 2_000_000); await db.SaveChangesAsync(); await _ops.DoneCash(q.Id, "FT3" + q.Code); }
    }
    private async Task PayWaiting()
    {
        As(_u["ketoan"]);
        var cod = await db.Cash.Where(c => c.Status == CashStatus.Waiting && c.Kind == CashKind.CodPayout).SumAsync(c => c.Amount);
        await _ops.Post(TxnKind.Transfer, "Chuyển quỹ thu hộ cho đợt chi", null, (await _ops.Company(AccountKind.Bank), "Chuyển sang tài khoản thu hộ", cod), (await _ops.Company(AccountKind.BankCod), "Tài khoản thu hộ", -cod));
        foreach (var c in await db.Cash.Where(c => c.Status == CashStatus.Waiting && c.Kind != CashKind.TopUp).OrderBy(c => c.Id).ToListAsync()) await _ops.DoneCash(c.Id, "FT2" + c.Code);
    }
    private async Task NewOrder(Region region, DateTimeOffset at)
    {
        var city = region.Code == "SG" ? Landmarks.Hcm : Landmarks.Hn;
        var shop = Chance(0.65);
        var c = shop ? region.Code == "HN" ? _shops[6] : One(_shops.Take(6).ToList()) : One(_people);
        var big = region.Code == "SG" && (c.Kind == CustomerKind.Company || Chance(0.07));
        var type = !big ? _v["XEMAY"] : One(new[] { _v["BAGAC"], _v["VAN500"], _v["TAI1000"], _v["TAI2000"] });
        var drops = big ? 1 + (Chance(0.2) ? 1 : 0) : Chance(0.18) ? _r.Next(2, 5) : 1;
        var stops = new List<StopReq> { shop ? Spot(city, name: c.Name, phone: c.Phone, at: city[c.Id % city.Length]) : Spot(city, name: c.Name, phone: c.Phone) };
        for (var i = 0; i < drops; i++) stops.Add(Spot(city, shop && !big && Chance(0.55) ? _r.Next(3, 40) * 20_000 : 0, code: shop && Chance(0.5) ? $"DH{_r.Next(1000, 9999)}" : null));
        var extras = await db.Extras.AsNoTracking().Where(e => e.VehicleTypeIds.Count == 0 || e.VehicleTypeIds.Contains(type.Id)).ToListAsync();
        As(c: c);
        var pay = c.Kind == CustomerKind.Company || shop && Chance(0.6) ? PayBy.Wallet : drops == 1 && Chance(0.3) ? PayBy.ReceiverCash : PayBy.SenderCash;
        var o = await _ops.Place(c.Id, new(type.Id, ServiceKind.Now, stops, One(big ? Big : Small), big ? _r.Next(4, (int)type.MaxKg / 25) * 20 : _r.Next(1, 12), Chance(0.2) ? "Gọi trước khi tới" : "", Chance(big ? 0.6 : 0.15) ? [One(extras).Id] : null, pay, Chance(0.12) ? "SHIPNHANH" : null), Chance(0.5) ? Source.App : Source.Web);
        Plan(at.AddSeconds(_r.Next(8, 25)), region.Id, () => Match(o.Id, 0));
    }
    private static readonly string[] Nope = ["Đặt nhầm địa chỉ", "Không cần giao nữa", "Chờ lâu quá", "Muốn đổi loại xe"];
    private async Task Match(int orderId, int turn)
    {
        var o = await _ops.Order(orderId);
        if (o.Status != OrderStatus.Searching) return;
        var (t, now) = (await _ops.Trip(o.TripId!.Value), Clock.UtcNow);
        if (Chance(0.025)) { As(c: o.Customer); await _ops.Cancel(orderId, One(Nope), By.Customer); return; }
        var from = new Pt(o.Pickup.Lat, o.Pickup.Lng);
        var need = await _ops.NeedOf([o]);
        var pick = _d.Where(x => x.Value.Vehicle == o.VehicleTypeId && x.Value.Region == o.RegionId && x.Value.Free <= now && t.Offers.All(f => f.DriverId != x.Key)).OrderBy(x => Geo.Km(x.Value.At, from)).Select(x => (int?)x.Key).FirstOrDefault();
        if (pick is not { } id || turn > 9 || (await _ops.DriverAccount(id)).Free < need)
        {
            if ((now - t.SearchAt!.Value).TotalMinutes > 40) { As(name: "Hệ thống"); await _ops.Cancel(orderId, "Chưa tìm được tài xế, tiền giữ đã trả lại", By.System); }
            else { if (pick is { } broke && turn <= 9) db.Offers.Add(new Offer { TripId = t.Id, DriverId = broke, SentAt = now, ExpiresAt = now.AddSeconds(20), AnsweredAt = now.AddSeconds(20), Answer = Answer.Expired, Km = 1 }); Plan(now.AddMinutes(2), o.RegionId, () => Match(orderId, 0)); }
            return;
        }
        var km = Geo.Km(_d[id].At, from);
        var f = new Offer { TripId = t.Id, DriverId = id, SentAt = now, ExpiresAt = now.AddSeconds(20), Km = Math.Round(km, 2) };
        db.Offers.Add(f);
        await db.SaveChangesAsync();
        if (Chance(0.2)) { (f.Answer, f.AnsweredAt) = (Chance(0.5) ? Answer.Declined : Answer.Expired, now); Plan(now.AddSeconds(12), o.RegionId, () => Match(orderId, turn + 1)); return; }
        As(driver: id, name: (await db.Drivers.FirstAsync(d => d.Id == id)).FullName);
        await _ops.AcceptOffer(f.Id, id);
        Ride(id, t.Id, now, km);
    }
    /// <summary>Xếp lịch các bước của một chuyến sau khi có tài xế.</summary>
    private void Ride(int driver, int tripId, DateTimeOffset now, double kmToFirst)
    {
        var trip = db.Trips.Local.First(t => t.Id == tripId);
        var (region, speed, clock) = (trip.RegionId, trip.VehicleTypeId == _v["XEMAY"].Id ? 26.0 : 22.0, now.AddMinutes(1 + kmToFirst * Geo.Bend / 24 * 60));
        var name = trip.Driver!.FullName;
        Pt? last = null;
        async Task Me(Func<Task> act) { As(driver: driver, name: name); await act(); }
        foreach (var s in trip.Orders.SelectMany(o => o.Stops).OrderBy(s => s.TripSeq).ToList())
        {
            var (order, stop, here) = (s.OrderId, s.Id, new Pt(s.Lat, s.Lng));
            if (last is { } l) clock = clock.AddMinutes(Geo.Km(l, here) * Geo.Bend / speed * 60);
            if (s.Seq == 0)
            {
                Plan(clock, region, () => Me(() => _ops.ArrivePickup(order, driver)));
                clock = clock.AddMinutes(_r.Next(3, 9));
                Plan(clock, region, () => Me(async () => { if (await db.Orders.AnyAsync(o => o.Id == order && o.Status == OrderStatus.AtPickup)) await _ops.PickUp(order, driver); }));
            }
            else
            {
                Plan(clock, region, () => Me(() => _ops.ArriveStop(order, stop, driver)));
                clock = clock.AddMinutes(_r.Next(2, 6));
                var fail = Chance(0.045);
                Plan(clock, region, () => Me(() => fail ? _ops.FailStop(order, stop, One(new[] { "Người nhận không nghe máy", "Người nhận từ chối nhận hàng", "Sai địa chỉ" }), driver) : _ops.Deliver(order, stop, new(null, null, here.Lat + (_r.NextDouble() - 0.5) * 0.001, here.Lng), driver)));
                Plan(clock.AddMinutes(25), region, () => Me(async () => { if (await db.Orders.AnyAsync(o => o.Id == order && o.Status == OrderStatus.Returning)) await _ops.ReturnGoods(order, driver); }));
                if (fail) clock = clock.AddMinutes(26);
                if (Chance(0.45)) { var stars = Chance(0.8) ? 5 : _r.Next(2, 5); Plan(clock.AddMinutes(_r.Next(10, 200)), region, async () => { var o = await _ops.Order(order); if (o.Status != OrderStatus.Completed || o.Stars is not null) return; As(c: o.Customer); await _ops.Rate(o, stars, stars == 5 ? One(new[] { "", "", "Giao nhanh, thân thiện", "Hàng nguyên vẹn" }) : One(new[] { "Tới trễ hơn dự kiến", "Tài xế không gọi trước" })); }); }
            }
            last = here;
        }
        _d[driver] = (clock.AddMinutes(2), last!.Value, trip.VehicleTypeId, region);
    }
    private async Task NewSameDay(Region region)
    {
        var c = _shops[_r.Next(0, 3)];
        As(c: c);
        await _ops.Place(c.Id, new(_v["XEMAY"].Id, ServiceKind.SameDay, [Spot(Landmarks.Hcm, name: c.Name, phone: c.Phone, at: Landmarks.Hcm[c.Id % Landmarks.Hcm.Length]), Spot(Landmarks.Hcm, Chance(0.7) ? _r.Next(3, 25) * 20_000 : 0, code: $"DH{_r.Next(1000, 9999)}")], One(Small), _r.Next(1, 4), "", null, PayBy.Wallet, Chance(0.4) ? "GOMDON" : null), Source.Web);
    }
    private async Task Batch(Region region)
    {
        var now = Clock.UtcNow;
        foreach (var p in await _ops.PlanBatches(region.Id))
        {
            As(_u["dieuphoi"]);
            var t = await _ops.MakeTrip(region.Id, p);
            t = await _ops.Trip(t.Id);
            await Hand(t.Id);
        }
    }
    /// <summary>Điều phối gán chuyến gom cho tài xế rảnh gần nhất đủ tiền ví; chưa có ai thì vài phút sau thử lại.</summary>
    private async Task Hand(int tripId)
    {
        var (t, now) = (await _ops.Trip(tripId), Clock.UtcNow);
        var need = await _ops.NeedOf(t.Orders);
        foreach (var (id, _) in _d.Where(x => x.Value.Vehicle == t.VehicleTypeId && x.Value.Region == t.RegionId && x.Value.Free <= now).OrderBy(x => Geo.Km(x.Value.At, Ops.First(t))).ToList())
        {
            if ((await _ops.DriverAccount(id)).Free < need) continue;
            As(_u["dieuphoi"]);
            await _ops.Assign(t.Id, id);
            Ride(id, t.Id, now, Geo.Km(_d[id].At, Ops.First(t)));
            return;
        }
        Plan(now.AddMinutes(6), t.RegionId, () => Hand(tripId));
    }

    /// <summary>Những việc đang mở lúc này: tài xế bật máy, đơn chờ gom, đơn hẹn giờ, khiếu nại, lệnh rút.</summary>
    private async Task Today(Region sg)
    {
        foreach (var d in await db.Drivers.Where(d => d.Status == DriverStatus.Active).ToListAsync())
        {
            var at = _d[d.Id].At;
            var active = await db.Trips.AnyAsync(t => t.DriverId == d.Id && t.Status == TripStatus.Active);
            (d.Online, d.Lat, d.Lng, d.SeenAt) = (active || Chance(0.85), at.Lat, at.Lng, Clock.UtcNow);
        }
        await db.SaveChangesAsync();
        await _ops.Run(sg.Id, async () => { for (var i = 0; i < 12; i++) await NewSameDay(sg); });
        await _ops.Run(sg.Id, async () =>
        {
            var c = _people[0]; As(c: c);
            await _ops.Place(c.Id, new(_v["XEMAY"].Id, ServiceKind.Now, [Spot(Landmarks.Hcm, name: c.Name, phone: c.Phone), Spot(Landmarks.Hcm)], "Bánh kem", 2, "Giữ thẳng hộp", null, PayBy.SenderCash, null, Clock.UtcNow.AddHours(3)), Source.App);
            var k = _shops[5]; As(c: k);
            await _ops.Place(k.Id, new(_v["TAI1000"].Id, ServiceKind.Now, [Spot(Landmarks.Hcm, name: k.Name, phone: k.Phone), Spot(Landmarks.Hcm)], "Bàn ghế văn phòng", 450, "", null, PayBy.Wallet, null, Clock.UtcNow.AddHours(20)), Source.Web);
        });
        db.ChangeTracker.Clear();
        await _ops.Run(async () =>
        {
            var done = await db.Orders.Include(o => o.Customer).Include(o => o.Trip).ThenInclude(t => t!.Driver).Where(o => o.Status == OrderStatus.Completed).OrderByDescending(o => o.Id).Take(30).ToListAsync();
            foreach (var (i, kind, text) in new[] { (0, TicketKind.Damaged, "Hộp bánh bị móp một góc, khách của tôi không nhận."), (4, TicketKind.Late, "Đơn báo 40 phút nhưng hơn hai tiếng mới tới."), (9, TicketKind.Money, "Tiền thu hộ đơn này chưa thấy trong sổ."), (15, TicketKind.Attitude, "Tài xế nói chuyện chưa lịch sự với người nhận.") })
                if (i < done.Count) db.Tickets.Add(new Ticket { Code = "KN" + Ops.Code(6), Kind = kind, OrderId = done[i].Id, CustomerId = done[i].CustomerId, DriverId = done[i].Trip!.DriverId, At = Clock.UtcNow.AddHours(-_r.Next(1, 30)), Status = i > 5 ? TicketStatus.Working : TicketStatus.Open, UserId = i > 5 ? _u["cskh"].Id : null, Notes = [new() { At = Clock.UtcNow.AddHours(-1), By = By.Customer, Who = done[i].Customer!.Name, Text = text }] });
            foreach (var d in await db.Drivers.Where(d => d.Status == DriverStatus.Active).OrderBy(d => d.Id).Take(12).ToListAsync())
            {
                var a = await _ops.DriverAccount(d.Id);
                As(driver: d.Id, name: d.FullName);
                if (a.Free > 900_000 && Chance(0.5)) await _ops.Withdraw(a, 300_000, d.BankBin, d.BankAccount, d.BankHolder); else if (Chance(0.3)) await _ops.TopUp(a, 500_000);
            }
        });
        As();
    }

    /// <summary>
    /// Mẫu cho các tính năng quản trị: nhóm quyền tự tạo, người có cấp và thu hồi riêng, quản lý chỉ một khu vực,
    /// báo cáo động, bảng điều khiển riêng của kế toán, và vài lần đăng nhập trong nhật ký.
    /// </summary>
    private async Task Staff(string password, Region hn)
    {
        var dispatch = Perms.All.Where(p => p.Default.Contains(Role.Dispatcher)).Select(p => p.Key);
        var lead = new PermGroup { Name = "Trưởng ca điều phối", Note = "Nhóm mẫu tự tạo: quyền điều phối, thêm khiếu nại và xem báo cáo", Perms = [.. dispatch.Concat(["tickets.view", "tickets.handle", "reports.view"]).Distinct()] };
        db.PermGroups.Add(lead);
        await db.SaveChangesAsync();
        var u = Seed.AddUser(db, "truongca", "Ngô Minh Trí", Role.Dispatcher, password);
        (u.GroupIds, u.Grants, u.Denies) = ([lead.Id], ["customers.edit"], ["batches.manage"]);
        Seed.AddUser(db, "quanlyhn", "Dương Thanh Hà", Role.Operations, password, hn.Id);
        var admin = await db.Users.FirstAsync(x => x.Role == Role.Admin);
        db.ReportDefs.AddRange(
            new ReportDef { Name = "Đơn theo nguồn đặt", Group = "Mẫu báo cáo động", Note = "Đơn đặt từ web, app, kết nối API hay tổng đài.", Chart = "bars", UserId = admin.Id, At = Clock.UtcNow, Sql = """
                SELECT CASE source WHEN 'Web' THEN 'Web' WHEN 'App' THEN 'App' WHEN 'Api' THEN 'Kết nối API' ELSE 'Tổng đài' END AS "Nguồn", count(*) AS "Đơn", sum(gross) FILTER (WHERE status = 'Completed') AS "Cước hoàn tất"
                FROM orders WHERE created_at >= @from AND created_at < @to AND (cardinality(@regions) = 0 OR region_id = ANY(@regions))
                GROUP BY source ORDER BY 2 DESC
                """ },
            new ReportDef { Name = "Thu hộ theo shop", Group = "Mẫu báo cáo động", Note = "Tiền thu hộ của đơn hoàn tất, theo từng shop.", Chart = "table", UserId = admin.Id, At = Clock.UtcNow, Sql = """
                SELECT c.name AS "Shop", c.phone AS "Điện thoại", count(*) AS "Đơn có thu hộ", sum(o.cod_total) AS "Tiền thu hộ"
                FROM orders o JOIN customers c ON c.id = o.customer_id
                WHERE o.status = 'Completed' AND o.cod_total > 0 AND o.done_at >= @from AND o.done_at < @to
                GROUP BY c.id, c.name, c.phone ORDER BY 4 DESC
                """ },
            new ReportDef { Name = "Tài xế ít đơn", Group = "Mẫu báo cáo động", Note = "Tài xế đang chạy có dưới 3 đơn hoàn tất trong khoảng ngày, để chăm sóc.", Chart = "table", UserId = admin.Id, At = Clock.UtcNow, Sql = """
                SELECT d.name AS "Tài xế", d.phone AS "Điện thoại", r.name AS "Khu vực", count(o.id) AS "Đơn hoàn tất"
                FROM drivers d JOIN regions r ON r.id = d.region_id
                LEFT JOIN orders o ON o.driver_id = d.id AND o.status = 'Completed' AND o.done_at >= @from AND o.done_at < @to
                WHERE d.status = 'Active' GROUP BY d.id, d.name, d.phone, r.name HAVING count(o.id) < 3 ORDER BY 4, 1
                """ });
        // Kế toán tự sắp bảng điều khiển theo việc của mình; người khác dùng bảng có sẵn.
        db.Boards.Add(new Board
        {
            UserId = _u["ketoan"].Id, At = Clock.UtcNow,
            Widgets = [new("a", "todo", 12), new("b", "report", 4, "s-revenue-day", "number", "month", "Cước tháng này"), new("c", "report", 8, "s-cash", "columns", "30d"), new("d", "report", 12, "s-ledger", "table", "month")],
        });
        foreach (var (who, ok, h) in new[] { ("quanly", true, 2), ("dieuphoi", true, 3), ("ketoan", true, 4), ("cskh", false, 5), ("cskh", true, 5) })
            db.Audit.Add(new AuditLog { At = Clock.UtcNow.AddHours(-h), Action = ok ? "Đăng nhập" : "Đăng nhập sai", UserId = ok ? _u[who].Id : null, Who = ok ? _u[who].FullName : who, Ip = "203.113.0." + (10 + h), Detail = ok ? "Trang quản trị" : "Trang quản trị. Sai mật khẩu" });
        await db.SaveChangesAsync();
    }
}
