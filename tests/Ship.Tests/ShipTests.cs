using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ship.Api.Core;
using Ship.Api.Data;
using Ship.Api.Modules;
using Xunit;

namespace Ship.Tests;

public class ShipTests(App app) : IClassFixture<App>
{
    // Thứ hai 10:00, ngoài giờ cao điểm.
    private static readonly DateTimeOffset Noon = new(2026, 12, 21, 10, 0, 0, TimeSpan.FromHours(7));
    private static int _seq = 100;
    private static readonly Pt A = new(10.7725, 106.6980), B = new(10.8015, 106.7113), C = new(10.7951, 106.7218), Far = new(10.8552, 106.7850);
    private const int SG = 1;

    private static StopReq S(Pt p, decimal cod = 0, string? note = null) => new(p.Lat, p.Lng, "Số 1 đường Thử", "Người thử", "0909123456", Cod: cod, Note: note);
    private static OrderReq Req(PayBy pay = PayBy.SenderCash, ServiceKind service = ServiceKind.Now, int vehicle = 1, List<int>? extras = null, string? voucher = null, bool pin = false, DateTimeOffset? at = null, params StopReq[] stops) => new(vehicle, service, stops.Length == 0 ? [S(A), S(B)] : [.. stops], "Hàng thử", 2, null, extras, pay, voucher, at, pin);

    /// <summary>Khách mới có sẵn tiền trong ví.</summary>
    private Task<int> Customer(decimal money = 0, decimal credit = 0) => app.Do(0, async (o, db) =>
    {
        var n = Interlocked.Increment(ref _seq);
        var c = new Customer { Phone = $"0977{n:000000}", Name = $"Khách {n}", Kind = CustomerKind.Shop, CreditLimit = credit, BankBin = "970436", BankAccount = "123", BankHolder = "A" };
        Passwords.Set(c, App.Password); db.Customers.Add(c); await db.SaveChangesAsync(); o.OpenAccounts(null, c); await db.SaveChangesAsync();
        if (money > 0) { var q = await o.TopUp(await o.CustomerAccount(AccountKind.Wallet, c.Id), money); await db.SaveChangesAsync(); await o.DoneCash(q.Id, "T" + Guid.NewGuid().ToString("N")); }
        return c.Id;
    });
    /// <summary>Tài xế mới đang bật máy tại một điểm.</summary>
    private Task<int> Driver(Pt at, decimal money = 1_000_000, int vehicle = 1, DateTimeOffset? seen = null) => app.Do(0, async (o, db) =>
    {
        var n = Interlocked.Increment(ref _seq);
        var d = new Driver { Code = $"T{n}", Phone = $"0988{n:000000}", FullName = $"Tài xế {n}", Plate = $"59T{n:00000}", RegionId = SG, VehicleTypeId = vehicle, Status = DriverStatus.Active, Online = true, Lat = at.Lat, Lng = at.Lng, SeenAt = seen ?? Clock.UtcNow, LicenseExpiry = new(2030, 1, 1), InsuranceExpiry = new(2030, 1, 1), BankBin = "970436", BankAccount = "123", BankHolder = "A" };
        Passwords.Set(d, App.Password); db.Drivers.Add(d); await db.SaveChangesAsync(); o.OpenAccounts(d, null); await db.SaveChangesAsync();
        if (money > 0) { var q = await o.TopUp(await o.DriverAccount(d.Id), money); await db.SaveChangesAsync(); await o.DoneCash(q.Id, "T" + Guid.NewGuid().ToString("N")); }
        return d.Id;
    });
    private Task<Order> Place(int customer, OrderReq r, DateTimeOffset? at = null) => app.Do(SG, (o, _) => o.Place(customer, r, Source.Web), at ?? Noon);
    private Task Tick(DateTimeOffset at) => app.Do(SG, (o, _) => o.Tick(SG), at);
    private Task<Order> Load(int id) => app.Do(SG, (o, _) => o.Order(id));
    private Task<(decimal Balance, decimal Held)> Wallet(AccountKind kind, int id) => app.Do(0, async (_, db) => { var a = await db.Accounts.FirstAsync(x => x.Kind == kind && (kind == AccountKind.Driver ? x.DriverId == id : x.CustomerId == id)); return (a.Balance, a.Held); });
    /// <summary>Tắt mọi tài xế khác để kết quả ghép không phụ thuộc dữ liệu mẫu.</summary>
    private Task Alone() => app.Do(SG, async (_, db) =>
    {
        await db.Drivers.ExecuteUpdateAsync(u => u.SetProperty(d => d.Online, false));
        await db.Offers.Where(o => o.Answer == null).ExecuteUpdateAsync(u => u.SetProperty(o => o.Answer, Answer.Revoked));
        foreach (var id in await db.Trips.Where(t => t.Status == TripStatus.Searching).Select(t => t.Id).ToListAsync()) await db.Trips.Where(t => t.Id == id).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, TripStatus.Cancelled));
        foreach (var o in await db.Orders.Where(o => o.Status == OrderStatus.Searching || o.Status == OrderStatus.Waiting).ToListAsync()) o.Status = OrderStatus.Cancelled;
    });
    private async Task Assign(Order o, int driver, DateTimeOffset? at = null) => await app.Do(SG, (x, _) => x.Assign(o.TripId!.Value, driver), at ?? Noon.AddMinutes(1), "dieuphoi");
    private Task PickUp(int order, int driver, DateTimeOffset at) => app.Do(SG, async (o, _) => { await o.ArrivePickup(order, driver); await o.PickUp(order, driver); }, at);

    [Fact]
    public async Task Price_follows_tiers_peak_extras_and_voucher()
    {
        var t = new Tariff { BaseFee = 16_000, BaseKm = 2, Tiers = [new() { To = 10, Price = 5_000 }, new() { To = 25, Price = 4_500 }, new() { To = 0, Price = 4_000 }] };
        Assert.Equal(16_000, Ops.RoadFee(t, 1_900));
        Assert.Equal(31_000, Ops.RoadFee(t, 5_000));                       // 16 + 3 km x 5
        Assert.Equal(56_000 + 45_000, Ops.RoadFee(t, 20_000));             // 16 + 8x5 + 10x4,5
        Assert.Equal(144_000, Ops.RoadFee(t, 30_000));                     // thêm 15x4,5 + 5x4, làm tròn nghìn
        async Task<Quote> Q(DateTimeOffset at, ServiceKind s = ServiceKind.Now, List<int>? ex = null, string? v = null, params Pt[] p) => await app.Do(SG, async (o, _) => (await o.Quotes(new(p.Length == 0 ? [A, B] : [.. p], s, 1, ex, v), null)).List[0], at);
        var plain = await Q(Noon);
        Assert.Equal(0, plain.Peak);
        var peak = await Q(Noon.AddHours(7.5));                             // 17:30 thứ hai: 15%
        Assert.Equal(15, peak.PeakPercent);
        Assert.Equal((plain.Road * 0.15m / 1000 is var k ? Math.Round(k, 0, MidpointRounding.AwayFromZero) * 1000 : 0), peak.Peak);
        Assert.Equal(20, (await Q(Noon.AddHours(13))).PeakPercent);         // 23:00 qua nửa đêm
        Assert.Equal(0, (await Q(Noon.AddHours(7.5), ServiceKind.SameDay)).PeakPercent);
        Assert.Equal(5_000, (await Q(Noon, p: [A, B, C])).Stops);
        var two = await app.Do(0, async (_, db) => (await db.Extras.FirstAsync(e => e.Code == "HAICHIEU")).Id);
        Assert.Equal(Math.Round(plain.Road * 0.7m / 1000, 0, MidpointRounding.AwayFromZero) * 1000, (await Q(Noon, ex: [two])).Extras.Single().Amount);
        Assert.NotNull((await Q(Noon, v: "KHONGCO")).VoucherNote);
        await Assert.ThrowsAsync<AppError>(() => Q(Noon, p: [new(16.05, 108.2), B]));  // Đà Nẵng chưa phục vụ
    }

    [Fact]
    public async Task Cash_order_settles_to_the_dong_and_books_balance()
    {
        var (c, d) = (await Customer(), await Driver(A));
        var o = await Place(c, Req());
        await Assign(o, d);
        var (_, held) = await Wallet(AccountKind.Driver, d);
        Assert.True(held > 0);
        await PickUp(o.Id, d, Noon.AddMinutes(10));
        await app.Do(SG, (x, _) => x.AddToll(o.Id, "Cầu đường", 15_000, d), Noon.AddMinutes(12));
        var fee = (await Load(o.Id)).TollFees.Single().Id;
        await app.Do(SG, (x, _) => x.DecideToll(o.Id, fee, true, c), Noon.AddMinutes(13));
        await app.Do(SG, (x, _) => x.Deliver(o.Id, o.Drops.First().Id, new(null, null, B.Lat, B.Lng), d), Noon.AddMinutes(30));
        o = await Load(o.Id);
        Assert.Equal(OrderStatus.Completed, o.Status);
        Assert.Equal(o.Fare * 0.2m, o.Commission);
        Assert.Equal(Math.Round(o.Fare * 0.03m, 0, MidpointRounding.AwayFromZero), o.Vat);
        Assert.Equal(Math.Round(o.Fare * 0.015m, 0, MidpointRounding.AwayFromZero), o.Pit);
        Assert.Equal(o.Fare + 15_000 - o.Commission - o.Vat - o.Pit, o.DriverNet);
        // Tài xế đã cầm tiền mặt nên ví chỉ bị trừ chiết khấu và thuế.
        Assert.Equal((1_000_000 - o.Commission - o.Vat - o.Pit, 0m), await Wallet(AccountKind.Driver, d));
        Assert.Equal(0, o.Stops[1].OffM);
        await Books();
    }

    [Fact]
    public async Task Wallet_order_with_cod_and_a_failed_stop_returns_goods()
    {
        var (c, d) = (await Customer(500_000), await Driver(A, 1_000_000));
        var o = await Place(c, Req(PayBy.Wallet, stops: [S(A), S(B, 300_000), S(C, 200_000)]));
        Assert.Equal(o.Fare, (await Wallet(AccountKind.Wallet, c)).Held);
        await Assign(o, d);
        Assert.Equal(500_000, (await Wallet(AccountKind.Driver, d)).Held);
        await PickUp(o.Id, d, Noon.AddMinutes(10));
        var drops = o.Drops.ToList();
        await app.Do(SG, (x, _) => x.Deliver(o.Id, drops[0].Id, new("Chị Hà", null), d), Noon.AddMinutes(20));
        Assert.Equal((700_000m, 200_000m), await Wallet(AccountKind.Driver, d));
        Assert.Equal(300_000, (await Wallet(AccountKind.Cod, c)).Balance);
        await app.Do(SG, (x, _) => x.FailStop(o.Id, drops[1].Id, "Không nghe máy", d), Noon.AddMinutes(30));
        o = await Load(o.Id);
        Assert.Equal(OrderStatus.Returning, o.Status);
        Assert.Equal(Math.Round(o.Fare * 0.25m / 1000, 0, MidpointRounding.AwayFromZero) * 1000, o.ReturnFee);  // 50% cho một trên hai điểm
        Assert.Equal((700_000m, 0m), await Wallet(AccountKind.Driver, d));
        await app.Do(SG, (x, _) => x.ReturnGoods(o.Id, d), Noon.AddMinutes(50));
        o = await Load(o.Id);
        Assert.Equal((500_000 - o.Fare - o.ReturnFee, 0m), await Wallet(AccountKind.Wallet, c));
        Assert.Equal(700_000 + o.DriverNet, (await Wallet(AccountKind.Driver, d)).Balance);
        Assert.Equal(300_000, (await Wallet(AccountKind.Cod, c)).Balance);
        await Books();
    }

    [Fact]
    public async Task Only_one_of_many_drivers_gets_an_open_trip()
    {
        var c = await Customer();
        var ids = new List<int>(); for (var i = 0; i < 8; i++) ids.Add(await Driver(A));
        var o = await Place(c, Req());
        await app.Do(SG, async (x, _) => { (await x.Trip(o.TripId!.Value)).OpenAt = Clock.UtcNow; });
        var won = await Task.WhenAll(ids.Select(id => Task.Run(async () => { try { await app.Do(SG, (x, _) => x.TakeOpen(o.TripId!.Value, id)); return true; } catch (AppError) { return false; } })));
        Assert.Equal(1, won.Count(x => x));
        var t = await app.Do(SG, (x, _) => x.Trip(o.TripId!.Value));
        Assert.Equal(TripStatus.Active, t.Status);
        Assert.Contains(t.DriverId!.Value, ids);
        foreach (var id in ids.Where(i => i != t.DriverId)) Assert.Equal(0, (await Wallet(AccountKind.Driver, id)).Held);
    }

    [Fact]
    public async Task Parallel_withdrawals_and_vouchers_never_overspend()
    {
        var c = await Customer(300_000);
        var ok = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(async () => { try { await app.Do(i, async (o, _) => await o.Withdraw(await o.CustomerAccount(AccountKind.Wallet, c), 200_000, "970436", "1", "A")); return true; } catch (AppError) { return false; } })));
        Assert.Equal(1, ok.Count(x => x));
        Assert.Equal((300_000m, 200_000m), await Wallet(AccountKind.Wallet, c));
        await app.Do(0, async (_, db) => { db.Vouchers.Add(new Voucher { Code = "BASUAT", Name = "Ba suất", Amount = 10_000, From = new(2026, 1, 1), To = new(2027, 12, 31), MaxUses = 3, PerCustomer = 0 }); await db.SaveChangesAsync(); });
        var people = new List<int>(); for (var i = 0; i < 6; i++) people.Add(await Customer());
        // Hai khu vực khác nhau không chung khóa, nên lượt dùng phải được giữ bằng khóa dòng.
        var used = await Task.WhenAll(people.Select((p, i) => Task.Run(async () => { try { await app.Do(i % 2 == 0 ? SG : 2, (o, _) => o.Place(p, Req(voucher: "BASUAT"), Source.Web), Noon); return true; } catch (AppError) { return false; } })));
        Assert.Equal(3, used.Count(x => x));
        Assert.Equal(3, await app.Do(0, async (_, db) => (await db.Vouchers.FirstAsync(v => v.Code == "BASUAT")).Used));
    }

    [Fact]
    public async Task Invites_go_nearest_first_then_open_then_alert_then_give_up()
    {
        await Alone();
        var c = await Customer(200_000);
        var (near, second, poor, far) = (await Driver(new(10.7735, 106.6990), seen: Noon), await Driver(new(10.7800, 106.7050), seen: Noon), await Driver(A, 0, seen: Noon), await Driver(Far, seen: Noon));
        await app.Do(0, async (_, db) => { (await db.Settings.FirstAsync()).InviteTries = 5; });
        var o = await Place(c, Req(PayBy.Wallet, stops: [S(A), S(B, 100_000)]));
        async Task<Offer?> Live() => await app.Do(SG, async (_, db) => await db.Offers.FirstOrDefaultAsync(f => f.TripId == o.TripId && f.Answer == null));
        await Tick(Noon.AddSeconds(2));
        Assert.Equal(near, (await Live())!.DriverId);                 // người đứng ngay điểm lấy nhưng ví rỗng bị bỏ qua
        var first = (await Live())!.Id;
        await app.Do(SG, (x, _) => x.DeclineOffer(first, near), Noon.AddSeconds(5));
        await Tick(Noon.AddSeconds(6));
        Assert.Equal(second, (await Live())!.DriverId);
        await Tick(Noon.AddSeconds(30));                              // hết 20 giây, không còn ai trong bán kính
        Assert.Null(await Live());
        await Tick(Noon.AddSeconds(100));
        Assert.NotNull((await app.Do(SG, (x, _) => x.Trip(o.TripId!.Value))).OpenAt);
        await Tick(Noon.AddMinutes(9));
        Assert.NotNull((await app.Do(SG, (x, _) => x.Trip(o.TripId!.Value))).AlertAt);
        await Tick(Noon.AddMinutes(41));
        o = await Load(o.Id);
        Assert.Equal((OrderStatus.Cancelled, By.System), (o.Status, o.CancelBy!.Value));
        Assert.Equal((200_000m, 0m), await Wallet(AccountKind.Wallet, c));
        _ = (poor, far);
    }

    [Fact]
    public async Task Customer_cancel_fee_goes_to_driver_and_debt_blocks_next_order()
    {
        var (c, d) = (await Customer(), await Driver(A));
        var free = await Place(c, Req());
        await Assign(free, d);
        await app.Do(SG, (x, _) => x.Cancel(free.Id, "Đổi ý", By.Customer), Noon.AddMinutes(2));
        Assert.Equal(0, (await Load(free.Id)).CancelFee);
        Assert.Equal((1_000_000m, 0m), await Wallet(AccountKind.Driver, d));
        var late = await Place(c, Req());
        await Assign(late, d);
        await app.Do(SG, (x, _) => x.Cancel(late.Id, "Đổi ý", By.Customer), Noon.AddMinutes(20));
        Assert.Equal(-10_000, (await Wallet(AccountKind.Wallet, c)).Balance);
        Assert.Equal(1_009_550, (await Wallet(AccountKind.Driver, d)).Balance);   // 10.000 trừ 3% và 1,5%
        var e = await Assert.ThrowsAsync<AppError>(() => Place(c, Req()));
        Assert.Contains("còn nợ", e.Message);
        await Books();
    }

    [Fact]
    public async Task Driver_leaving_frees_the_hold_and_cannot_leave_with_goods()
    {
        var (c, d, d2) = (await Customer(), await Driver(A), await Driver(A));
        var o = await Place(c, Req(stops: [S(A), S(B, 400_000)]));
        await Assign(o, d);
        await app.Do(SG, (x, _) => x.Leave(o.TripId!.Value, "Hỏng xe", false), Noon.AddMinutes(3));
        Assert.Equal((1_000_000m, 0m), await Wallet(AccountKind.Driver, d));
        Assert.Equal(OrderStatus.Searching, (await Load(o.Id)).Status);
        await Assign(o, d2, Noon.AddMinutes(4));
        await PickUp(o.Id, d2, Noon.AddMinutes(9));
        await Assert.ThrowsAsync<AppError>(() => app.Do(SG, (x, _) => x.Leave(o.TripId!.Value, "Mệt", false), Noon.AddMinutes(10)));
        // Điều phối đổi người khi hàng đang trên xe: người sau giữ tiền thu hộ và nhận cước.
        await app.Do(SG, (x, _) => x.Leave(o.TripId!.Value, "Tai nạn nhẹ", true), Noon.AddMinutes(11), "dieuphoi");
        Assert.Equal(0, (await Wallet(AccountKind.Driver, d2)).Held);
        await Assign(o, d, Noon.AddMinutes(12));
        await app.Do(SG, (x, _) => x.Deliver(o.Id, o.Drops.First().Id, new(null, null), d), Noon.AddMinutes(30));
        o = await Load(o.Id);
        Assert.Equal(1_000_000 - 400_000 - o.Commission - o.Vat - o.Pit, (await Wallet(AccountKind.Driver, d)).Balance);
        Assert.Equal((1_000_000m, 0m), await Wallet(AccountKind.Driver, d2));
        await Books();
    }

    [Fact]
    public async Task Same_day_batches_respect_order_weight_and_settle_each_order()
    {
        await Alone();
        var (c, d) = (await Customer(1_000_000), await Driver(A, 3_000_000));
        var made = new List<Order>();
        for (var i = 0; i < 12; i++) made.Add(await Place(c, Req(PayBy.Wallet, ServiceKind.SameDay, stops: [S(A), S(new(10.79 + i * 0.002, 106.71 + i * 0.002), 50_000)]) with { WeightKg = 5 }));
        Assert.All(made, o => Assert.Equal(OrderStatus.Waiting, o.Status));
        var plans = await app.Do(SG, (o, _) => o.PlanBatches(SG), Noon);
        Assert.Equal(12, plans.Sum(p => p.OrderIds.Count));
        Assert.Equal(2, plans.Count);                                 // 12 x 5 kg, xe máy chở 30 kg
        Assert.All(plans, p => { Assert.True(p.WeightKg <= 30); Assert.True(p.Km < p.AloneKm); });
        var bad = plans[0] with { StopIds = [.. plans[0].StopIds.AsEnumerable().Reverse()] };
        Assert.Contains("lấy hàng trước", (await Assert.ThrowsAsync<AppError>(() => app.Do(SG, (o, _) => o.MakeTrip(SG, bad), Noon))).Message);
        var t = await app.Do(SG, (o, _) => o.MakeTrip(SG, plans[0]), Noon);
        await Assert.ThrowsAsync<AppError>(() => app.Do(SG, (o, _) => o.MakeTrip(SG, plans[0]), Noon));
        await app.Do(SG, (o, _) => o.Assign(t.Id, d), Noon, "dieuphoi");
        Assert.Equal(300_000, (await Wallet(AccountKind.Driver, d)).Held);
        foreach (var id in plans[0].OrderIds) { await PickUp(id, d, Noon.AddMinutes(10)); }
        foreach (var id in plans[0].OrderIds) { var o = await Load(id); await app.Do(SG, (x, _) => x.Deliver(id, o.Drops.First().Id, new(null, null), d), Noon.AddMinutes(40)); }
        var done = await app.Do(SG, (o, _) => o.Trip(t.Id));
        Assert.Equal((TripStatus.Done, 0m), (done.Status, done.Held));
        Assert.Equal(3_000_000 - 300_000 + done.Orders.Sum(o => o.DriverNet), (await Wallet(AccountKind.Driver, d)).Balance);
        Assert.Equal(300_000, (await Wallet(AccountKind.Cod, c)).Balance);
        await Books();
    }

    [Fact]
    public async Task Cash_requests_payouts_tax_and_reversal()
    {
        var (c, d, acc) = (await Customer(), await Driver(A), await app.As("ketoan"));
        var o = await Place(c, Req(stops: [S(A), S(B, 250_000)]), DateTimeOffset.UtcNow);
        await Assign(o, d, DateTimeOffset.UtcNow);
        await PickUp(o.Id, d, DateTimeOffset.UtcNow);
        await app.Do(SG, (x, _) => x.Deliver(o.Id, o.Drops.First().Id, new(null, null), d));
        var batch = await acc.Post("/money/cod-batch", new { amount = 0 });
        Assert.True(batch.Num("made") >= 1);
        var row = (await acc.Get("/money/requests?kind=CodPayout&status=Waiting&size=100")).GetProperty("items").EnumerateArray().First(r => r.Num("amount") == 250_000);
        await acc.Post($"/money/requests/{row.Id()}/done", new { bankRef = "FTX-1" });
        await acc.Fail($"/money/requests/{row.Id()}/done", new { bankRef = "FTX-2" }, HttpStatusCode.BadRequest, "đã được xử lý");
        Assert.Equal((0m, 0m), await Wallet(AccountKind.Cod, c));
        var top = await (await Phone(c, "customer")).Post("/me/wallet/topup", new { amount = 100_000 });
        Assert.StartsWith("000201", top.Str("qr"));
        await acc.Fail($"/money/requests/{top.Id()}/done", new { bankRef = "FTX-1" }, HttpStatusCode.Conflict, "đã được ghi");   // một mã ngân hàng ghi hai lần
        Assert.Equal(0, (await Wallet(AccountKind.Wallet, c)).Balance);
        await acc.Post("/money/adjust", new { customerId = c, amount = 40_000, reason = "Tặng" });
        var txn = (await acc.Get("/money/ledger?q=T%E1%BA%B7ng")).GetProperty("items")[0].GetProperty("id").GetInt64();
        await acc.Post($"/money/reverse/{txn}", new { reason = "Ghi nhầm" });
        await acc.Fail($"/money/reverse/{txn}", new { reason = "Ghi nhầm" }, HttpStatusCode.BadRequest, "đã được đảo");
        Assert.Equal(0, (await Wallet(AccountKind.Wallet, c)).Balance);
        var tax = await acc.Get($"/money/tax?month={Clock.Today:yyyy-MM-dd}");
        Assert.Equal(tax.GetProperty("rows").EnumerateArray().Sum(r => r.Num("total")), tax.Num("posted"));
        await acc.Fail("/money/tax/paid", new { vat = 999_999_999, pit = 0 }, HttpStatusCode.BadRequest, "lớn hơn");
        await Books();
    }
    private async Task<HttpClient> Phone(int id, string kind) => await app.As(await app.Do(0, async (_, db) => kind == "driver" ? (await db.Drivers.FindAsync(id))!.Phone : (await db.Customers.FindAsync(id))!.Phone), kind);

    [Fact]
    public async Task Whole_flow_over_http_with_photos_pin_and_private_links()
    {
        await Alone();
        var (c, d, other) = (await Customer(), await Driver(A), await Customer());
        var (cust, drv, stranger, desk) = (await Phone(c, "customer"), await Phone(d, "driver"), await Phone(other, "customer"), await app.As("dieuphoi"));
        await drv.Post("/driver/online", new { online = true, lat = A.Lat, lng = A.Lng });
        var body = new { vehicleTypeId = 1, service = "Now", goods = "Bánh", weightKg = 1, payBy = "ReceiverCash", needPin = true, stops = new[] { new { lat = A.Lat, lng = A.Lng, address = "1 Lê Lợi", name = "Shop", phone = "0901234567" }, new { lat = B.Lat, lng = B.Lng, address = "2 Điện Biên Phủ", name = "Chị Hoa", phone = "0907654321" } } };
        var o = await cust.Post("/me/orders", body);
        await Tick(DateTimeOffset.UtcNow);
        var state = await drv.Post("/driver/ping", new { lat = A.Lat, lng = A.Lng });
        var offer = state.GetProperty("offer");
        Assert.DoesNotContain("0907654321", offer.GetRawText());
        await drv.Post($"/driver/offers/{offer.Id()}/accept");
        var id = o.Id();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/me/orders/{id}")).StatusCode);
        await stranger.Fail($"/me/orders/{id}/cancel", new { reason = "x" }, HttpStatusCode.NotFound);
        var mine = (await cust.Get($"/me/orders/{id}")).GetProperty("order");
        var (pick, drop) = (mine.GetProperty("stops")[0], mine.GetProperty("stops")[1]);
        await drv.Post($"/driver/orders/{id}/arrive");
        await drv.Fail($"/driver/orders/{id}/pickup", null, HttpStatusCode.BadRequest, "Chụp ảnh hàng");
        await drv.Photo("/driver", "stop:" + pick.Id());
        await drv.Post($"/driver/orders/{id}/pickup");
        await cust.Fail($"/me/orders/{id}/cancel", new { reason = "x" }, HttpStatusCode.BadRequest, "tổng đài");
        // Liên kết của người nhận: có tài xế, có mã nhận hàng, không có số người gửi và cước chia.
        var open = app.CreateClient();
        var track = (await open.Get($"/public/track/{mine.Str("code")}?k={drop.Str("key")}")).GetProperty("order");
        Assert.Equal(drop.Str("pin"), track.GetProperty("stops")[1].Str("pin"));
        Assert.DoesNotContain("0901234567", track.GetRawText());
        Assert.Equal(JsonValueKind.Null, track.GetProperty("fare").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await open.GetAsync($"/api/public/track/{mine.Str("code")}?k=sai")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await drv.Get($"/driver/trips/{state.GetProperty("offer").GetProperty("trip").Id()}")).GetProperty("orders")[0].GetProperty("stops")[1].GetProperty("pin").ValueKind);
        await drv.Photo("/driver", "stop:" + drop.Id());
        await drv.Fail($"/driver/orders/{id}/stops/{drop.Id()}/deliver", new { pin = "xxxx" }, HttpStatusCode.BadRequest, "Mã nhận hàng");
        await drv.Post($"/driver/orders/{id}/stops/{drop.Id()}/deliver", new { pin = drop.Str("pin"), lat = B.Lat, lng = B.Lng });
        var end = await cust.Get($"/me/orders/{id}");
        Assert.Equal("Completed", end.GetProperty("order").Str("status"));
        Assert.Equal(2, end.GetProperty("photos").GetArrayLength());
        Assert.Contains("****", end.GetProperty("order").GetProperty("driver").Str("phone"));
        await cust.Post($"/me/orders/{id}/rate", new { stars = 5, review = "Tốt" });
        await cust.Fail($"/me/orders/{id}/rate", new { stars = 1 }, HttpStatusCode.BadRequest);
        Assert.Equal(1, (await desk.Get($"/orders/{id}")).GetProperty("offers").GetArrayLength());
    }

    [Fact]
    public async Task Driver_signup_needs_documents_and_approval()
    {
        var open = app.CreateClient();
        var n = Interlocked.Increment(ref _seq);
        var r = await open.Post("/public/driver-signup", new { phone = $"0966{n:000000}", fullName = "Người mới", password = "Matkhau@1", regionId = 1, vehicleTypeId = 1, plate = $"59Z1{n:00000}", vehicleName = "Wave" });
        var me = app.CreateClient(); me.DefaultRequestHeaders.Authorization = new("Bearer", r.Str("token"));
        await me.Fail("/driver/online", new { online = true, lat = A.Lat, lng = A.Lng }, HttpStatusCode.BadRequest, "chưa được duyệt");
        var id = (await me.Get("/driver/profile")).GetProperty("driver").Id();
        var care = await app.As("doitac");
        await care.Fail($"/drivers/{id}/status", new { status = "Active" }, HttpStatusCode.BadRequest, "còn thiếu");
        var put = await me.PutAsync("/api/driver/profile", System.Net.Http.Json.JsonContent.Create(new { fullName = "Người mới", citizenId = "079000000001", licenseNo = "790001", licenseExpiry = "2030-01-01", insuranceExpiry = "2027-12-01", plate = $"59Z1{n:00000}" }));
        Assert.True(put.IsSuccessStatusCode, await put.Content.ReadAsStringAsync());
        await care.Fail($"/drivers/{id}/status", new { status = "Active" }, HttpStatusCode.BadRequest, "ảnh giấy tờ");
        foreach (var k in Ship.Api.Modules.Files.Docs) await me.Photo("/driver", $"doc-{k}:{id}");
        await care.Post($"/drivers/{id}/status", new { status = "Active" });
        // Điều phối không xem được ảnh giấy tờ; tài xế khác cũng không.
        Assert.Equal(HttpStatusCode.NotFound, (await (await app.As("dieuphoi")).GetAsync($"/api/files?owner=doc-citizen1:{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await Phone(await Driver(A), "driver")).GetAsync($"/api/driver/files?owner=doc-citizen1:{id}")).StatusCode);
        await me.Post("/driver/online", new { online = true, lat = A.Lat, lng = A.Lng });
        await care.Fail($"/drivers/{id}/status", new { status = "Suspended" }, HttpStatusCode.BadRequest, "lý do");
    }

    [Fact]
    public async Task Roles_and_scopes_hold()
    {
        var (desk, hn, acc, care, sup) = (await app.As("dieuphoi"), await app.As("dieuphoihn"), await app.As("ketoan"), await app.As("doitac"), await app.As("cskh"));
        foreach (var (who, url) in new[] { (desk, "/money/overview"), (care, "/money/ledger"), (acc, "/tickets"), (desk, "/users"), (sup, "/audit"), (desk, "/reports/revenue?from=2026-12-01&to=2026-12-02"), (care, "/customers") }) Assert.Equal(HttpStatusCode.Forbidden, (await who.GetAsync("/api" + url)).StatusCode);
        var sgOrder = await app.Do(0, async (_, db) => await db.Orders.Where(o => o.RegionId == 1).Select(o => o.Id).FirstAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await hn.GetAsync($"/api/orders/{sgOrder}")).StatusCode);
        Assert.All((await hn.Get("/orders?size=100")).GetProperty("items").EnumerateArray(), o => Assert.Equal(2, o.GetProperty("regionId").GetInt32()));
        var c = await Customer();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Phone(c, "customer")).GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/me/orders")).StatusCode);
        // Hoàn tiền vượt hạn mức cần quản lý vận hành.
        var t = await app.Do(0, async (_, db) => await db.Tickets.Where(x => x.CustomerId != null).Select(x => x.Id).FirstAsync());
        await sup.Fail($"/tickets/{t}/refund", new { amount = 500_000, reason = "Hỏng hàng" }, HttpStatusCode.BadRequest, "Hạn mức");
        await sup.Post($"/tickets/{t}/refund", new { amount = 150_000, reason = "Hỏng hàng" });
        await sup.Fail($"/tickets/{t}/refund", new { amount = 100_000, reason = "Hỏng hàng" }, HttpStatusCode.BadRequest, "Hạn mức");
        await (await app.As("quanly")).Post($"/tickets/{t}/refund", new { amount = 500_000, fromDriver = true, reason = "Hỏng hàng" });
        await Books();
    }

    [Fact]
    public async Task Region_limited_staff_reach_only_their_region()
    {
        const int HN = 2;
        await app.Do(0, async (_, db) => { if (!await db.Users.AnyAsync(u => u.UserName == "qlhn")) { Seed.AddUser(db, "qlhn", "Quản lý Hà Nội", Role.Operations, App.Password, HN); Seed.AddUser(db, "kthn", "Kế toán Hà Nội", Role.Accountant, App.Password, HN); await db.SaveChangesAsync(); } });
        var (boss, ops, acc, hn) = (await app.As("quanly"), await app.As("qlhn"), await app.As("kthn"), await app.As("dieuphoihn"));
        var c = await Customer(500_000);
        var sg = await Place(c, Req(PayBy.Wallet, stops: [S(A), S(B)]));
        var ticket = (await boss.Post("/tickets", new { kind = "Other", text = "Thử vùng dữ liệu", orderId = sg.Id })).Id();
        var (sgDriver, hnDriver) = await app.Do(0, async (_, db) => (await db.Drivers.Where(d => d.RegionId == SG).Select(d => d.Id).FirstAsync(), await db.Drivers.Where(d => d.RegionId == HN).Select(d => d.Id).FirstAsync()));
        async Task Is(HttpClient who, string url, HttpStatusCode code) => Assert.True((await who.GetAsync("/api" + url)).StatusCode == code, url);

        // Báo cáo: chọn khu vực khác bị chặn; không chọn thì chỉ tính khu vực của mình, kể cả phí thu hộ và bồi hoàn.
        var month = "from=2026-12-01&to=2026-12-31";
        foreach (var r in new[] { "revenue", "service", "drivers", "customers", "heat" }) await Is(ops, $"/reports/{r}?{month}&region={SG}", HttpStatusCode.Forbidden);
        Assert.Equal((await boss.Get($"/reports/revenue?{month}&region={HN}")).GetProperty("total").ToString(), (await ops.Get($"/reports/revenue?{month}")).GetProperty("total").ToString());
        var hnDrivers = await app.Do(0, async (_, db) => await db.Drivers.Where(d => d.RegionId == HN).Select(d => d.Id).ToListAsync());
        Assert.All((await ops.Get($"/reports/drivers?{month}")).EnumerateArray(), d => Assert.Contains(d.Id(), hnDrivers));
        Assert.DoesNotContain((await ops.Get($"/reports/customers?{month}")).EnumerateArray(), x => x.Id() == c);
        await Is(hn, $"/dashboard?region={SG}", HttpStatusCode.Forbidden);
        await Is(hn, $"/live?region={SG}", HttpStatusCode.Forbidden);
        await Is(hn, $"/orders?region={SG}", HttpStatusCode.Forbidden);

        // Tài xế, khách, khiếu nại, ảnh của khu vực khác coi như không có.
        await Is(hn, $"/drivers/{sgDriver}", HttpStatusCode.NotFound);
        await Is(hn, $"/drivers/{hnDriver}", HttpStatusCode.OK);
        await Is(hn, $"/customers/{c}", HttpStatusCode.NotFound);
        Assert.DoesNotContain((await hn.Get("/customers?size=100")).GetProperty("items").EnumerateArray(), x => x.Id() == c);
        await Is(hn, $"/tickets/{ticket}", HttpStatusCode.NotFound);
        Assert.DoesNotContain((await hn.Get("/tickets?tab=all&size=100")).GetProperty("items").EnumerateArray(), x => x.Id() == ticket);
        await hn.Fail($"/tickets/{ticket}/notes", new { text = "Xin chào" }, HttpStatusCode.NotFound);
        await hn.Fail("/tickets", new { kind = "Other", text = "Thử", orderId = sg.Id }, HttpStatusCode.NotFound);
        await Is(hn, $"/files?owner=goods:{sg.Id}", HttpStatusCode.NotFound);
        await Is(boss, $"/files?owner=goods:{sg.Id}", HttpStatusCode.OK);
        // Đặt hộ khách: điểm lấy ở khu vực khác bị chặn.
        var order = new { vehicleTypeId = 1, service = "Now", goods = "Bánh", weightKg = 1, payBy = "SenderCash", stops = new[] { new { lat = A.Lat, lng = A.Lng, address = "1 Lê Lợi", name = "Shop", phone = "0901234567" }, new { lat = B.Lat, lng = B.Lng, address = "2 Điện Biên Phủ", name = "Chị Hoa", phone = "0907654321" } } };
        await hn.Fail("/orders", new { customerId = c, order }, HttpStatusCode.Forbidden, "không thuộc phần việc");

        // Số liệu toàn công ty và danh mục dùng chung cần tài khoản không giới hạn khu vực.
        foreach (var url in new[] { "/money/overview", "/money/ledger", $"/customers/{c}/statement?from=2026-12-01&to=2026-12-31" }) await Is(acc, url, HttpStatusCode.Forbidden);
        await Is(ops, "/audit", HttpStatusCode.Forbidden);
        await ops.Fail("/peaks", new { name = "Thử", percent = 10, from = "10:00:00", to = "11:00:00" }, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await ops.PutAsJsonAsync("/api/settings", await boss.Get("/settings"))).StatusCode);
        await Is(boss, "/audit", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Permission_groups_grants_and_denies_take_effect_without_escalation()
    {
        async Task Is(HttpClient who, string url, HttpStatusCode code) => Assert.True((await who.GetAsync("/api" + url)).StatusCode == code, $"{url}: mong {code}");
        async Task<HttpStatusCode> Put(HttpClient who, string url, object body) => (await who.PutAsJsonAsync("/api" + url, body)).StatusCode;
        var admin = await app.As("admin");
        var month = "/reports/revenue?from=2026-12-01&to=2026-12-31";

        // Nhóm hệ thống tạo sẵn theo vai trò, mỗi người đã vào nhóm của vai trò mình.
        var groups = (await admin.Get("/groups")).EnumerateArray().ToList();
        Assert.Equal(6, groups.Count(g => g.GetProperty("system").ValueKind == JsonValueKind.String));
        Assert.True(groups.Single(g => g.Str("name") == "Chủ").GetProperty("everything").GetBoolean());
        Assert.Contains("orders.view", (await (await app.As("cskh")).Get("/auth/me")).GetProperty("perms").EnumerateArray().Select(x => x.GetString()));

        // Nhóm mới chỉ xem báo cáo; người trong nhóm xem được báo cáo nhưng không xem được khiếu nại.
        var report = (await admin.Post("/groups", new { name = "Chỉ xem báo cáo", perms = new[] { "reports.view" } })).Id();
        var uid = await app.Do(0, async (_, db) => { var u = Seed.AddUser(db, "xembc", "Người xem báo cáo", Role.Support, App.Password); await db.SaveChangesAsync(); u.GroupIds = [report]; await db.SaveChangesAsync(); return u.Id; });
        var viewer = await app.As("xembc");
        await Is(viewer, month, HttpStatusCode.OK);
        await Is(viewer, "/tickets", HttpStatusCode.Forbidden);
        var body = new { userName = "xembc", fullName = "Người xem báo cáo", role = "Support", isActive = true, groupIds = new[] { report }, grants = new[] { "tickets.view" }, denies = Array.Empty<string>() };
        // Cấp riêng có hiệu lực ngay, không cần đăng nhập lại.
        Assert.Equal(HttpStatusCode.OK, await Put(admin, $"/users/{uid}", body));
        await Is(viewer, "/tickets", HttpStatusCode.OK);
        // Thu hồi riêng thắng cả nhóm.
        Assert.Equal(HttpStatusCode.OK, await Put(admin, $"/users/{uid}", body with { denies = new[] { "reports.view" } }));
        await Is(viewer, month, HttpStatusCode.Forbidden);
        // Bỏ quyền khỏi nhóm thì mọi người trong nhóm mất quyền.
        Assert.Equal(HttpStatusCode.OK, await Put(admin, $"/groups/{report}", new { name = "Chỉ xem báo cáo", perms = Array.Empty<string>() }));
        Assert.DoesNotContain("reports.view", (await viewer.Get("/auth/me")).GetProperty("perms").EnumerateArray().Select(x => x.GetString()));

        // Người quản lý tài khoản không phải chủ: chỉ cấp được quyền mình có, không sửa được người nhiều quyền hơn.
        var opsGroup = groups.Single(g => g.Str("name") == "Quản lý vận hành").Id();
        await app.Do(0, async (_, db) => { var u = Seed.AddUser(db, "qlnv", "Quản lý nhân sự", Role.Operations, App.Password); await db.SaveChangesAsync(); u.Grants = ["users.manage"]; await db.SaveChangesAsync(); });
        var hr = await app.As("qlnv");
        await hr.Fail("/groups", new { name = "Kế toán phụ", perms = new[] { "money.view" } }, HttpStatusCode.Forbidden, "không cấp được");
        var small = (await hr.Post("/groups", new { name = "Điều phối phụ", perms = new[] { "orders.view", "dispatch.view" } })).Id();
        Assert.Equal(HttpStatusCode.Forbidden, await Put(hr, $"/users/{uid}", body with { grants = new[] { "money.cash" } }));
        var owner = await app.Do(0, async (_, db) => await db.Users.Where(u => u.UserName == "chu").Select(u => u.Id).FirstAsync());
        Assert.Equal(HttpStatusCode.Forbidden, await Put(hr, $"/users/{owner}", new { fullName = "Chủ", role = "Owner", isActive = false }));
        await hr.Fail($"/users/{owner}/reset-password", null, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, await Put(hr, $"/groups/{groups.Single(g => g.Str("name") == "Kế toán").Id()}", new { name = "Kế toán", perms = new[] { "orders.view" } }));
        // Tự đổi quyền của mình cũng bị chặn.
        var self = await app.Do(0, async (_, db) => await db.Users.Where(u => u.UserName == "qlnv").Select(u => u.Id).FirstAsync());
        Assert.Equal(HttpStatusCode.BadRequest, await Put(hr, $"/users/{self}", new { fullName = "Quản lý nhân sự", role = "Operations", isActive = true, groupIds = new[] { opsGroup, small }, grants = new[] { "users.manage" } }));

        // Nhóm hệ thống và nhóm còn người không xóa được.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"/api/groups/{opsGroup}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Put(admin, $"/users/{uid}", body with { groupIds = new[] { report, small } }));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"/api/groups/{small}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Put(admin, $"/users/{uid}", body with { groupIds = new[] { report } }));
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/groups/{small}")).StatusCode);
        await Is(admin, "/audit?q=nhóm quyền", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Audit_log_keeps_logins_and_before_after_values()
    {
        var admin = await app.As("admin");
        async Task<JsonElement> Last(string query) => (await admin.Get("/audit?" + query)).GetProperty("items").EnumerateArray().First();
        async Task<List<JsonElement>> Changes(JsonElement row) => (await admin.Get($"/audit/{row.GetProperty("id").GetInt64()}")).GetProperty("changes").EnumerateArray().ToList();

        // Đăng nhập sai vẫn ghi, kể cả tên không tồn tại.
        var open = app.CreateClient();
        await open.PostAsJsonAsync("/api/public/login", new { userName = "admin", password = "sai-mat-khau" });
        await open.PostAsJsonAsync("/api/public/login", new { userName = "khongcoai", password = "x" });
        var wrong = await Last("kind=login&action=" + Uri.EscapeDataString("Đăng nhập sai") + "&q=khongcoai");
        Assert.Equal("khongcoai", wrong.Str("user"));
        Assert.Contains("Không có tài khoản", wrong.Str("detail"));
        var adminId = (await admin.Get("/auth/me")).GetProperty("user").Id();
        Assert.Contains("Sai mật khẩu", (await Last("action=" + Uri.EscapeDataString("Đăng nhập sai") + $"&user={adminId}")).Str("detail"));
        Assert.Equal(JsonValueKind.String, wrong.GetProperty("ip").ValueKind);

        // Sửa: ghi giá trị trước và sau của đúng trường đã đổi.
        var id = (await admin.Post("/groups", new { name = "Nhóm thử nhật ký", perms = new[] { "reports.view" } })).Id();
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/groups/{id}", new { name = "Nhóm thử nhật ký", note = "", perms = new[] { "reports.view", "tickets.view" } })).StatusCode);
        var edit = (await Changes(await Last("action=" + Uri.EscapeDataString("Sửa nhóm quyền")))).Single(c => c.Str("field") == "Perms");
        Assert.Equal(("PermGroup", id.ToString()), (edit.Str("table"), edit.Str("key")));
        Assert.Equal("[\"reports.view\"]", edit.Str("from"));
        Assert.Contains("tickets.view", edit.Str("to"));
        // Thêm mới ghi tên và mã vừa tạo.
        Assert.Contains(await Changes(await Last("action=" + Uri.EscapeDataString("Thêm nhóm quyền"))), c => c.Str("field") == "*" && c.Str("key") == id.ToString() && c.Str("to") == "Nhóm thử nhật ký");
        // Xóa giữ lại đủ giá trị cũ.
        Assert.True((await admin.DeleteAsync($"/api/groups/{id}")).IsSuccessStatusCode);
        var gone = await Changes(await Last("action=" + Uri.EscapeDataString("Xóa nhóm quyền")));
        Assert.Contains(gone, c => c.Str("field") == "Perms" && c.Str("from").Contains("tickets.view"));

        // Thao tác không tự ghi vẫn có dòng nhật ký; mật khẩu chỉ ghi là đã đổi.
        await app.Do(0, async (_, db) => { Seed.AddUser(db, "nkdoi", "Người đổi mật khẩu", Role.Support, App.Password); await db.SaveChangesAsync(); });
        await (await app.As("nkdoi")).Post("/auth/change-password", new { current = App.Password, @new = "Moi@123456789" });
        var pass = await Last("action=" + Uri.EscapeDataString("Đổi mật khẩu"));
        Assert.Equal("Người đổi mật khẩu", pass.Str("user"));
        var hash = (await Changes(pass)).Single(c => c.Str("field") == "PasswordHash");
        Assert.Equal(JsonValueKind.Null, hash.GetProperty("from").ValueKind);
        Assert.Equal("(đã đổi)", hash.Str("to"));
        // Lọc theo người và theo ngày.
        Assert.All((await admin.Get($"/audit?user={pass.GetProperty("userId").GetInt32()}")).GetProperty("items").EnumerateArray(), r => Assert.Equal("Người đổi mật khẩu", r.Str("user")));
        Assert.Equal(0, (await admin.Get("/audit?from=2099-01-01")).GetProperty("total").GetInt32());
        Assert.Contains("Đổi mật khẩu", (await admin.Get("/audit/actions")).EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Shop_api_key_places_orders_and_webhooks_stay_public()
    {
        var c = await Customer(500_000);
        var cust = await Phone(c, "customer");
        var key = (await cust.Post("/me/api-key")).Str("key");
        var http = app.CreateClient(); http.DefaultRequestHeaders.Add("X-Api-Key", key);
        var bad = app.CreateClient(); bad.DefaultRequestHeaders.Add("X-Api-Key", "ship_khongdungkhongdungkhongdung");
        await bad.Fail("/open/quote", new { stops = new[] { A, B } }, HttpStatusCode.Unauthorized);
        var o = await http.Post("/open/orders", Json(Req(PayBy.Wallet)));
        Assert.Equal("Searching", (await http.Get($"/open/orders/{o.Str("code")}")).Str("status"));
        await http.Post($"/open/orders/{o.Str("code")}/cancel", new { reason = "Khách đổi ý" });
        Assert.Equal((500_000m, 0m), await Wallet(AccountKind.Wallet, c));
        Assert.Equal(HttpStatusCode.BadRequest, (await cust.PutAsync("/api/me/webhook", System.Net.Http.Json.JsonContent.Create(new { url = "http://example.com" }))).StatusCode);
        foreach (var ip in new[] { "127.0.0.1", "10.1.2.3", "192.168.1.1", "172.20.0.2", "169.254.169.254", "::1", "::ffff:10.0.0.1", "fd00::1", "0.0.0.0" }) Assert.False(Keeper.IsPublic(IPAddress.Parse(ip)), ip);
        Assert.True(Keeper.IsPublic(IPAddress.Parse("8.8.8.8")));
        var bulk = await cust.Post("/me/orders/bulk", new { orders = new[] { Json(Req()), Json(Req(stops: [S(A), S(new(16.05, 108.2)) with { Phone = "1" }])) } });
        Assert.Equal(JsonValueKind.Null, bulk[0].GetProperty("error").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, bulk[1].GetProperty("error").ValueKind);
    }
    private static JsonElement Json(object o) => JsonSerializer.SerializeToElement(o, new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });

    [Theory]
    [InlineData("45 Lê Lợi, Quận 1", "45 Lê Lợi"), InlineData("123 nguyễn trãi q5", "123 nguyễn trãi"), InlineData("12 Lý Tự Trọng, P. Bến Thành", "12 Lý Tự Trọng")]
    [InlineData("số 10 Quang Trung", "số 10 Quang Trung"), InlineData("nguyen tri phuong quan 10", "nguyen tri phuong"), InlineData("300 Nguyễn Tri Phương", "300 Nguyễn Tri Phương"), InlineData("Phường Sài Gòn", "Phường Sài Gòn")]
    public void Street_drops_old_district(string q, string street) => Assert.Equal(street, MapService.Street(q));

    [Fact]
    public void Search_puts_matching_nearby_place_first()
    {
        PlaceHit far = new("45 Lê Lợi", "Cái Khế, Cần Thơ", 10.04, 105.79), near = new("45 Lê Lợi", "Sài Gòn, Thành phố Hồ Chí Minh", 10.774, 106.70), other = new("Trường Mầm non 13", "Thành phố Hồ Chí Minh", 10.777, 106.701);
        Assert.Equal([near, far, other], MapService.Rank("45 lê lợi", A, [other, far, near]));
        PlaceHit road = new("Đại lộ Lê Lợi", "Sài Gòn, Thành phố Hồ Chí Minh", 10.773, 106.70);
        Assert.Equal([road, far], MapService.Rank("45 lê lợi", A, [far, road]));
        Assert.Equal(far, MapService.Rank("45 lê lợi cần thơ", A, [other, near, far])[0]);
    }

    [Fact]
    public void Polyline_and_qr_match_known_values()
    {
        Pt[] p = [new(38.5, -120.2), new(40.7, -120.95), new(43.252, -126.453)];
        Assert.Equal("_p~iF~ps|U_ulLnnqC_mqNvxq`@", Geo.Encode(p));
        Assert.Equal(p, Geo.Decode("_p~iF~ps|U_ulLnnqC_mqNvxq`@"));
        Assert.EndsWith(VietQr.Payload("970436", "123", 50_000, "NAPABC")[^4..], VietQr.Payload("970436", "123", 50_000, "NAPABC"));
    }

    private Task<List<Notice>> Mail(int? driver = null, int? customer = null) => app.Do(0, (_, db) => db.Notices.AsNoTracking().Where(n => driver != null ? n.DriverId == driver : n.CustomerId == customer).OrderBy(n => n.Id).ToListAsync());

    [Fact]
    public async Task Each_step_tells_the_right_person_once()
    {
        await Alone();
        var (c, d) = (await Customer(500_000), await Driver(A, seen: Noon));
        var o = await Place(c, Req(PayBy.Wallet, stops: [S(A), S(B, 200_000)]));
        await Tick(Noon.AddSeconds(2));
        var offer = (await Mail(d)).Single(n => n.Kind == NoticeKind.Offer);
        Assert.Contains("bạn nhận", offer.Title);
        Assert.DoesNotContain("0909123456", offer.Title + offer.Body);
        Assert.Equal(Noon.AddSeconds(22), offer.Until);
        await app.Do(SG, async (x, db) => await x.AcceptOffer(await db.Offers.Where(f => f.DriverId == d && f.Answer == null).Select(f => f.Id).SingleAsync(), d), Noon.AddSeconds(6));
        await PickUp(o.Id, d, Noon.AddMinutes(10));
        await app.Do(SG, (x, _) => x.AddToll(o.Id, "Cầu đường", 15_000, d), Noon.AddMinutes(12));
        // Nghiệp vụ hỏng giữa chừng thì không ai nhận tin.
        await Assert.ThrowsAsync<AppError>(() => app.Do(SG, async (x, _) => { await x.Cancel(o.Id, "thử", By.Staff); throw new AppError("hỏng"); }, Noon.AddMinutes(13)));
        await app.Do(SG, (x, _) => x.Deliver(o.Id, o.Drops.First().Id, new(null, null), d), Noon.AddMinutes(30));
        Assert.Equal(["Đã nạp 500.000 đ vào ví", "Đã có tài xế", "Tài xế đã tới lấy hàng", "Đang giao hàng", "Duyệt khoản Cầu đường 15.000 đ", "Đã giao xong"], (await Mail(customer: c)).Select(n => n.Title));
        Assert.Contains("200.000", (await Mail(customer: c))[^1].Body);
    }

    [Fact]
    public async Task Inbox_is_private_and_quiet_customers_only_get_urgent_push()
    {
        var (c, d) = (await Customer(500_000), await Driver(A));
        var o = await Place(c, Req());
        await app.Do(0, (_, db) => db.Customers.Where(x => x.Id == c).ExecuteUpdateAsync(u => u.SetProperty(x => x.QuietPush, true)));
        await Assign(o, d);
        await app.Do(SG, (x, _) => x.ArrivePickup(o.Id, d), Noon.AddMinutes(9));
        var mail = await Mail(customer: c);
        Assert.Equal([false, true], mail.TakeLast(2).Select(n => n.Push));
        string phone = "", rider = "";
        await app.Do(0, async (_, db) => { phone = (await db.Customers.FirstAsync(x => x.Id == c)).Phone; rider = (await db.Drivers.FirstAsync(x => x.Id == d)).Phone; });
        var (cust, drv, other) = (await app.As(phone, "customer"), await app.As(rider, "driver"), await app.As("0901000002", "customer"));
        Assert.Equal(3, (await cust.Get("/me/notices")).GetProperty("unread").GetInt32());
        await other.Post("/me/notices/read", new { id = mail[^1].Id });
        await other.Post("/me/notices/read");
        Assert.Equal(3, (await cust.Get("/me/profile")).GetProperty("unread").GetInt32());
        Assert.Equal(2, (await cust.Post("/me/notices/read", new { id = mail[^1].Id })).GetProperty("unread").GetInt32());
        Assert.Equal("Bạn được gán một chuyến", (await drv.Get("/driver/state")).GetProperty("news").Str("title"));
        Assert.Equal(HttpStatusCode.Forbidden, (await cust.GetAsync("/api/push")).StatusCode);
        // Đổi người đăng nhập trên cùng một máy thì máy thuộc về người sau.
        await cust.Post("/me/device", new { token = "may-1", platform = "android" });
        await drv.Post("/driver/device", new { token = "may-1", platform = "android" });
        await cust.Post("/me/device/forget", new { token = "may-1" });
        Assert.Equal((d, (int?)null), await app.Do(0, async (_, db) => { var x = await db.Devices.SingleAsync(x => x.Token == "may-1"); return (x.DriverId!.Value, x.CustomerId); }));
        // Điều phối Hà Nội không nhắn được tài xế Sài Gòn.
        await (await app.As("dieuphoihn")).Fail("/drivers/message", new { title = "Mưa lớn", body = "Chạy chậm", driverId = d, onlineOnly = false }, HttpStatusCode.BadRequest);
        Assert.Equal(1, (await (await app.As("dieuphoi")).Post("/drivers/message", new { title = "Mưa lớn", body = "Chạy chậm", driverId = d, onlineOnly = false })).GetProperty("count").GetInt32());
        Assert.Equal("Mưa lớn", (await Mail(d))[^1].Title);
    }

    [Fact]
    public async Task Firebase_sender_signs_retries_and_drops_dead_devices()
    {
        var (d, seen, replies) = (await Driver(A), new List<(string Url, string Body, string? Auth)>(), new Queue<(int Code, string Body)>());
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var file = Path.GetTempFileName();
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new { project_id = "duan-thu", client_email = "gui@duan-thu.iam", private_key = rsa.ExportPkcs8PrivateKeyPem() }));
        var web = new FakeHttp(async r =>
        {
            var body = await r.Content!.ReadAsStringAsync();
            lock (seen) seen.Add((r.RequestUri!.ToString(), body, r.Headers.Authorization?.ToString()));
            if (r.RequestUri!.Host == "oauth2.googleapis.com")
            {
                var jwt = Uri.UnescapeDataString(body.Split("assertion=")[1]).Split('.');
                byte[] B(string x) => Convert.FromBase64String(x.Replace('-', '+').Replace('_', '/').PadRight((x.Length + 3) / 4 * 4, '='));
                Assert.True(rsa.VerifyData(System.Text.Encoding.ASCII.GetBytes(jwt[0] + "." + jwt[1]), B(jwt[2]), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1));
                return (200, """{"access_token":"the-vao","expires_in":3599}""");
            }
            lock (replies) return replies.Count > 0 ? replies.Dequeue() : (200, "{}");
        });
        var gate = new PushGate(new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Push:KeyFile"] = file }).Build(), web, Microsoft.Extensions.Logging.Abstractions.NullLogger<PushGate>.Instance);
        Assert.Equal("duan-thu", gate.Project);
        var scopes = app.Services.GetRequiredService<IServiceScopeFactory>();
        await app.Do(0, async (_, db) => { await db.Notices.ExecuteUpdateAsync(u => u.SetProperty(n => n.PushedAt, DateTimeOffset.UtcNow)); await db.Devices.ExecuteDeleteAsync(); db.Devices.Add(new Device { DriverId = d, Token = "fid-song", SeenAt = DateTimeOffset.UtcNow }); });
        Task Send(DateTimeOffset? until = null) => app.Do(0, (x, _) => { x.TellDriver(d, until is null ? NoticeKind.Message : NoticeKind.Offer, "Tiêu đề", "Nội dung", until: until); return Task.CompletedTask; });
        Task Due() => app.Do(0, (_, db) => db.Notices.ExecuteUpdateAsync(u => u.SetProperty(n => n.NextAt, DateTimeOffset.UtcNow.AddSeconds(-1))));

        await Send(DateTimeOffset.UtcNow.AddSeconds(20));
        Assert.Equal(1, await Pusher.Round(scopes, gate, default));
        var sent = seen.Last();
        Assert.Equal(("https://fcm.googleapis.com/v1/projects/duan-thu/messages:send", "Bearer the-vao"), (sent.Url, sent.Auth));
        var m = JsonDocument.Parse(sent.Body).RootElement.GetProperty("message");
        Assert.Equal(("fid-song", "don_moi", "HIGH"), (m.Str("fid"), m.GetProperty("android").GetProperty("notification").Str("channel_id"), m.GetProperty("android").Str("priority")));
        Assert.InRange(int.Parse(m.GetProperty("android").Str("ttl").TrimEnd('s')), 15, 20);

        // Lời mời đã hết giờ thì không gửi.
        var before = seen.Count;
        await Send(DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.Equal((0, before), (await Pusher.Round(scopes, gate, default), seen.Count));

        // Firebase bận: thử lại rồi thành công, thẻ vào cửa được dùng lại.
        replies.Enqueue((503, "{}"));
        await Send();
        Assert.Equal(0, await Pusher.Round(scopes, gate, default));
        Assert.Equal(0, await Pusher.Round(scopes, gate, default));
        await Due();
        Assert.Equal(1, await Pusher.Round(scopes, gate, default));
        Assert.Equal((2, true), (await Mail(d)).Last() is var n ? (n.Tries, n.Reached) : default);
        Assert.Single(seen, x => x.Url.Contains("oauth2"));

        // Máy đã gỡ app: xóa khỏi danh sách.
        replies.Enqueue((404, """{"error":{"status":"NOT_FOUND","details":[{"errorCode":"UNREGISTERED"}]}}"""));
        await Send();
        await Pusher.Round(scopes, gate, default);
        Assert.Equal(0, await app.Do(0, (_, db) => db.Devices.CountAsync()));
        File.Delete(file);
    }
    private class FakeHttp(Func<HttpRequestMessage, Task<(int, string)>> reply) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { var (code, body) = await reply(r); return new((HttpStatusCode)code) { Content = new StringContent(body) }; }
    }

    /// <summary>Tổng mọi bút toán bằng 0, số dư từng ví khớp bút toán, không ví nào giữ quá số có.</summary>
    [Fact]
    public async Task Books()
    {
        await app.Do(0, async (_, db) =>
        {
            Assert.Equal(0, await db.Entries.SumAsync(e => e.Amount));
            Assert.Empty(await db.Txns.Where(t => t.Entries.Sum(e => e.Amount) != 0).Select(t => t.Id).ToListAsync());
            foreach (var a in await db.Accounts.Where(a => a.DriverId != null || a.CustomerId != null).Select(a => new { a.Id, a.Kind, a.Balance, a.Held, Sum = db.Entries.Where(e => e.AccountId == a.Id).Sum(e => (decimal?)e.Amount) ?? 0 }).ToListAsync()) { Assert.Equal(a.Sum, a.Balance); Assert.True(a.Held >= 0); }
            // Tiền đang giữ của tài xế đúng bằng tiền giữ của chuyến đang chạy và lệnh rút đang chờ.
            foreach (var a in await db.Accounts.Where(a => a.Kind == AccountKind.Driver).Select(a => new { a.Held, Trips = db.Trips.Where(t => t.DriverId == a.DriverId && t.Status == TripStatus.Active).Sum(t => (decimal?)t.Held) ?? 0, Cash = db.Cash.Where(c => c.AccountId == a.Id && c.Status == CashStatus.Waiting && c.Kind != CashKind.TopUp).Sum(c => (decimal?)c.Amount) ?? 0 }).ToListAsync()) Assert.Equal(a.Trips + a.Cash, a.Held);
            Assert.False(await db.Trips.AnyAsync(t => t.Status != TripStatus.Active && t.Held != 0));
        });
        var o = await (await app.As("ketoan")).Get("/money/overview");
        Assert.Equal((0m, 0m), (o.Num("balance"), o.Num("wrong")));
    }

    /// <summary>Báo cáo chạy bằng tài khoản chỉ đọc: chỉ thấy view của lược đồ report, không ghi được, theo vùng dữ liệu.</summary>
    [Fact]
    public async Task Reports_run_read_only_and_follow_region()
    {
        const int HN = 2;
        await app.Do(0, async (_, db) => { if (!await db.Users.AnyAsync(u => u.UserName == "bchn")) { Seed.AddUser(db, "bchn", "Báo cáo Hà Nội", Role.Operations, App.Password, HN); await db.SaveChangesAsync(); } });
        var (admin, boss, hn) = (await app.As("admin"), await app.As("quanly"), await app.As("bchn"));
        async Task<HttpStatusCode> Code(HttpClient who, string url) => (await who.GetAsync("/api" + url)).StatusCode;
        var month = "from=2026-12-01&to=2026-12-31";

        var list = await admin.Get("/reports/list");
        Assert.True(list.GetProperty("problem").ValueKind == JsonValueKind.Null, list.GetProperty("problem").ToString());
        Assert.True(list.GetProperty("canSql").GetBoolean());
        Assert.Equal(StandardReports.All.Length, list.GetProperty("standard").GetArrayLength());
        foreach (var s in StandardReports.All) Assert.True((await admin.Get($"/reports/run/{s.Id}?{month}")).GetProperty("result").GetProperty("columns").GetArrayLength() > 1, s.Id);
        // Báo cáo động mẫu chạy được.
        Assert.True(list.GetProperty("saved").GetArrayLength() >= 3);
        foreach (var s in list.GetProperty("saved").EnumerateArray()) await admin.Get($"/reports/run/{s.GetProperty("id").GetString()}?{month}");

        // Doanh thu theo ngày cộng lại bằng báo cáo doanh thu có sẵn.
        decimal Sum(JsonElement r, string col) { var res = r.GetProperty("result"); var i = res.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToList().IndexOf(col); return res.GetProperty("rows").EnumerateArray().Sum(x => x[i].GetDecimal()); }
        Assert.Equal((await boss.Get($"/reports/revenue?{month}")).GetProperty("total").Num("gross"), Sum(await boss.Get($"/reports/run/s-revenue-day?{month}"), "Cước"));

        // Người giới hạn khu vực: chỉ ra khu vực của mình, không chọn được khu vực khác, không xem số liệu toàn công ty.
        var byRegion = (await hn.Get($"/reports/run/s-revenue-region?{month}")).GetProperty("result").GetProperty("rows");
        Assert.All(byRegion.EnumerateArray(), r => Assert.Equal("Hà Nội", r[0].GetString()));
        Assert.Equal((await boss.Get($"/reports/revenue?{month}&region={HN}")).GetProperty("total").Num("gross"), Sum(await hn.Get($"/reports/run/s-revenue-day?{month}"), "Cước"));
        Assert.Equal(HttpStatusCode.Forbidden, await Code(hn, $"/reports/run/s-revenue-day?{month}&region={SG}"));
        Assert.Equal(HttpStatusCode.Forbidden, await Code(boss, $"/reports/run/s-cash?{month}"));
        Assert.DoesNotContain((await hn.Get("/reports/list")).GetProperty("standard").EnumerateArray(), r => r.GetProperty("id").GetString() == "s-ledger");

        // Báo cáo động: chỉ một câu đọc, không chạm được bảng gốc, không ghi được, dừng sau 10 giây.
        var day = new { from = "2026-12-01", to = "2026-12-31" };
        var n = await admin.Post("/reports/try", new { sql = "select count(*) as n from orders where created_at >= @from and created_at < @to and (cardinality(@regions) = 0 or region_id = any(@regions))", day.from, day.to });
        Assert.True(n.GetProperty("rows")[0][0].GetInt64() > 0);
        await admin.Fail("/reports/try", new { sql = "update orders set fare = 0", day.from, day.to }, HttpStatusCode.BadRequest, "SELECT");
        await admin.Fail("/reports/try", new { sql = "select 1; select 2", day.from, day.to }, HttpStatusCode.BadRequest, "một câu");
        await admin.Fail("/reports/try", new { sql = "select \"PasswordHash\" from public.\"Users\"", day.from, day.to }, HttpStatusCode.BadRequest, "permission denied");
        await admin.Fail("/reports/try", new { sql = "with x as (delete from report.regions returning 1) select * from x", day.from, day.to }, HttpStatusCode.BadRequest, "Câu SQL lỗi");
        await admin.Fail("/reports/try", new { sql = "select set_config('role', 'postgres', false)", day.from, day.to }, HttpStatusCode.BadRequest, "Câu SQL lỗi");
        await admin.Fail("/reports/try", new { sql = "select pg_sleep(30)", day.from, day.to }, HttpStatusCode.BadRequest, "10 giây");
        Assert.Equal(HttpStatusCode.Forbidden, (await boss.PostAsJsonAsync("/api/reports/try", new { sql = "select 1", day.from, day.to })).StatusCode);

        // Lưu báo cáo động: người có quyền xem báo cáo chạy được nhưng không thấy câu SQL, không sửa được.
        var id = (await admin.Post("/reports/saved", new { name = "Đơn theo nguồn", group = "Thử", sql = "select source as \"Nguồn\", count(*) as \"Đơn\" from orders where created_at >= @from and created_at < @to group by 1", chart = "bars" })).GetProperty("id").GetString();
        await admin.Fail("/reports/saved", new { name = "Đơn theo nguồn", sql = "select 1", chart = "table" }, HttpStatusCode.BadRequest, "đã có");
        var run = await boss.Get($"/reports/run/{id}?{month}");
        Assert.Equal(JsonValueKind.Null, run.GetProperty("report").GetProperty("sql").ValueKind);
        Assert.True(run.GetProperty("result").GetProperty("rows").GetArrayLength() > 0);
        Assert.Equal(HttpStatusCode.Forbidden, await Code(hn, $"/reports/run/{id}?{month}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await boss.DeleteAsync($"/api/reports/saved/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"/api/reports/saved/{id}")).StatusCode);
        Assert.Equal(2, await app.Do(0, (_, db) => db.Audit.CountAsync(a => a.Action.EndsWith("báo cáo động") && a.Detail == "Đơn theo nguồn")));
    }

    /// <summary>Bảng điều khiển riêng từng người, có bảng mặc định của công ty.</summary>
    [Fact]
    public async Task Board_is_per_user_with_company_default()
    {
        var (admin, boss, acc) = (await app.As("admin"), await app.As("quanly"), await app.As("cskh"));
        async Task<HttpStatusCode> Put(HttpClient who, string url, object body) => (await who.PutAsJsonAsync("/api" + url, body)).StatusCode;
        var first = await boss.Get("/board");
        Assert.False(first.GetProperty("mine").GetBoolean());
        Assert.Equal(Boards.First.Count, first.GetProperty("widgets").GetArrayLength());

        var two = new[] { new { id = "x", kind = "stats", w = 12 }, new { id = "y", kind = "days", w = 6 } };
        Assert.Equal(HttpStatusCode.NoContent, await Put(boss, "/board", new { widgets = two }));
        Assert.Equal(2, (await boss.Get("/board")).GetProperty("widgets").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, await Put(boss, "/board", new { widgets = new[] { new { id = "x", kind = "stats", w = 5 } } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Put(boss, "/board", new { widgets = new[] { new { id = "x", kind = "report", w = 6 } } }));
        Assert.Equal(HttpStatusCode.Forbidden, await Put(boss, "/board/default", new { widgets = two }));

        // Mặc định của công ty áp cho người chưa tự sắp; người đã tự sắp giữ bảng của mình cho tới khi về mặc định.
        Assert.Equal(HttpStatusCode.OK, await Put(admin, "/board/default", new { widgets = new[] { new { id = "z", kind = "hours", w = 4 } } }));
        Assert.Equal("hours", (await acc.Get("/board")).GetProperty("widgets")[0].GetProperty("kind").GetString());
        Assert.Equal(2, (await boss.Get("/board")).GetProperty("widgets").GetArrayLength());
        await boss.DeleteAsync("/api/board");
        Assert.Equal("hours", (await boss.Get("/board")).GetProperty("widgets")[0].GetProperty("kind").GetString());
        await admin.DeleteAsync("/api/board/default");
        Assert.Equal(Boards.First.Count, (await boss.Get("/board")).GetProperty("widgets").GetArrayLength());
    }

    /// <summary>Dữ liệu mẫu có đủ ví dụ cho phân quyền, vùng dữ liệu, báo cáo động, bảng điều khiển và nhật ký.</summary>
    [Fact]
    public async Task Demo_data_covers_admin_features()
    {
        var me = await (await app.As("truongca")).Get("/auth/me");
        var perms = me.GetProperty("perms").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.True(me.GetProperty("demo").GetBoolean());
        Assert.Contains("tickets.handle", perms);
        Assert.Contains("customers.edit", perms);
        Assert.DoesNotContain("batches.manage", perms);
        Assert.Equal([2], (await (await app.As("quanlyhn")).Get("/auth/me")).GetProperty("user").GetProperty("regionIds").EnumerateArray().Select(x => x.GetInt32()));
        Assert.True((await (await app.As("ketoan")).Get("/board")).GetProperty("mine").GetBoolean());
        Assert.True(await app.Do(0, (_, db) => db.Audit.AnyAsync(a => a.Action == "Đăng nhập sai")));
    }
}
