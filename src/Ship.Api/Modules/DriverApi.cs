using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record PingReq(double Lat, double Lng, double Heading = 0);
public record OnlineReq(bool Online, double? Lat = null, double? Lng = null);
public record DriverDocReq(string? FullName, string? Address, string? CitizenId, string? TaxCode, string? LicenseNo, DateOnly? LicenseExpiry, DateOnly? InsuranceExpiry, DateOnly? InspectionExpiry, string? Plate, string? VehicleName, string? BankBin, string? BankAccount, string? BankHolder);
public record TollReq(string? Name, decimal Amount);

/// <summary>Phần của tài xế trong app.</summary>
public static class DriverApi
{
    private static async Task<int> Lane(ShipDb db, Me me, int order) => await db.Orders.Where(o => o.Id == order && o.Trip!.DriverId == me.DriverId).Select(o => (int?)o.RegionId).FirstOrDefaultAsync() ?? throw AppError.NotFound("Đơn");
    /// <summary>Việc đang có của tài xế: lời mời, chuyến đang chạy, số chuyến tự chọn quanh đây.</summary>
    private static async Task<object> State(Ops ops, Driver d)
    {
        var (db, now) = (ops.Db, Clock.UtcNow);
        var f = await db.Offers.AsNoTracking().FirstOrDefaultAsync(x => x.DriverId == d.Id && x.Answer == null && x.ExpiresAt > now);
        var trip = await db.Trips.Where(t => t.DriverId == d.Id && t.Status == TripStatus.Active).Select(t => (int?)t.Id).FirstOrDefaultAsync();
        return new
        {
            d.Online, tripId = trip, now,
            offer = f is null ? null : new { f.Id, f.ExpiresAt, seconds = Math.Max(0, (int)(f.ExpiresAt - now).TotalSeconds), trip = await Views.Brief(ops, await ops.Trip(f.TripId), f.Km) },
            open = d.Online && trip is null ? await Around(db, d).CountAsync() : 0,
            unread = await Notices.Unread(db, d.Id, null), news = await Notices.Newest(db, d.Id)
        };
    }
    private static IQueryable<Trip> Around(ShipDb db, Driver d) => db.Trips.Where(t => t.RegionId == d.RegionId && t.VehicleTypeId == d.VehicleTypeId && t.Status == TripStatus.Searching && t.OpenAt != null);

    public static void Map(RouteGroupBuilder g)
    {
        Auth.MapSelf(g);
        async Task<Driver> Self(ShipDb db, Me me) => await db.Drivers.Include(d => d.VehicleType).Include(d => d.Region).FirstAsync(d => d.Id == me.DriverId);

        g.MapGet("/profile", async (ShipDb db, Me me, Ops ops) =>
        {
            var d = await Self(db, me);
            var (from, a) = (Clock.UtcNow.AddDays(-30), await db.Accounts.AsNoTracking().FirstAsync(x => x.Kind == AccountKind.Driver && x.DriverId == d.Id));
            var offers = await db.Offers.Where(o => o.DriverId == d.Id && o.SentAt > from).GroupBy(o => 1).Select(x => new { All = x.Count(o => o.Answer != Answer.Revoked && o.Answer != null), Yes = x.Count(o => o.Answer == Answer.Accepted) }).FirstOrDefaultAsync();
            return new
            {
                driver = d, wallet = new { a.Balance, a.Held, a.Free }, expired = Ops.Expired(d), acceptPercent = offers is { All: > 0 } ? Math.Round(100.0 * offers.Yes / offers.All) : (double?)null,
                docs = await db.Files.Where(f => f.Owner.StartsWith("doc-") && f.Owner.EndsWith(":" + d.Id)).OrderBy(f => f.At).Select(f => new { f.Id, f.Owner }).ToListAsync(), needDocs = Files.Docs, hotline = (await ops.Set()).Hotline
            };
        });
        g.MapPut("/profile", (DriverDocReq r, Ops ops) => ops.Run(async () =>
        {
            var d = await Self(ops.Db, ops.Me);
            // Đã duyệt thì chỉ đổi được tài khoản nhận tiền; giấy tờ do bộ phận tài xế mở lại.
            if (d.Status != DriverStatus.Active)
            {
                Drivers.Fill(d, r);
                if (d.Status is DriverStatus.NeedMore or DriverStatus.Rejected) (d.Status, d.StatusNote) = (DriverStatus.Pending, "");
            }
            (d.BankBin, d.BankAccount, d.BankHolder) = (r.BankBin.Bin(), r.BankAccount.Cut(30), r.BankHolder.Cut(100).ToUpperInvariant());
        }));
        g.MapPost("/online", (OnlineReq r, Ops ops) => ops.Run(async () =>
        {
            var d = await Self(ops.Db, ops.Me);
            if (r.Online)
            {
                AppError.If(d.Status != DriverStatus.Active, "Hồ sơ chưa được duyệt nên chưa nhận đơn được.");
                if (Ops.Expired(d) is { } doc) throw new AppError($"{doc} đã hết hạn. Hãy cập nhật để nhận đơn.");
                AppError.If(r.Lat is null && d.Lat is null, "Cần bật định vị để nhận đơn.");
                if (r.Lat is { } la && r.Lng is { } ln) { AppError.If(!Geo.InVietnam(la, ln), "Vị trí không ở Việt Nam."); (d.Lat, d.Lng) = (la, ln); }
                d.SeenAt = Clock.UtcNow;
            }
            (d.Online, d.Bot) = (r.Online, false);
            await ops.Db.SaveChangesAsync();
            return await State(ops, d);
        }));
        // Gửi vị trí vài giây một lần, trả về việc đang có. Không giữ khóa khu vực.
        g.MapPost("/ping", async (PingReq r, ShipDb db, Me me, Ops ops) =>
        {
            AppError.If(!Geo.InVietnam(r.Lat, r.Lng), "Vị trí không ở Việt Nam.");
            var d = await db.Drivers.AsNoTracking().FirstAsync(x => x.Id == me.DriverId);
            var now = Clock.UtcNow;
            await db.Drivers.Where(x => x.Id == d.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Lat, r.Lat).SetProperty(x => x.Lng, r.Lng).SetProperty(x => x.Heading, r.Heading).SetProperty(x => x.SeenAt, now).SetProperty(x => x.Bot, false));
            var trip = await db.Trips.Where(t => t.DriverId == d.Id && t.Status == TripStatus.Active).Select(t => (int?)t.Id).FirstOrDefaultAsync();
            if (trip is not null && (d.Lat is null || Geo.Km(new(d.Lat.Value, d.Lng!.Value), new(r.Lat, r.Lng)) > 0.03 || d.SeenAt < now.AddMinutes(-1))) { db.Track.Add(new TrackPoint { DriverId = d.Id, TripId = trip, At = now, Lat = r.Lat, Lng = r.Lng }); await db.SaveChangesAsync(); }
            return await State(ops, d);
        });
        g.MapGet("/state", async (ShipDb db, Me me, Ops ops) => await State(ops, await db.Drivers.AsNoTracking().FirstAsync(x => x.Id == me.DriverId)));
        g.MapPost("/offers/{id:int}/accept", async (int id, Ops ops) => await ops.Run(await Region(ops), () => ops.AcceptOffer(id, ops.Me.DriverId!.Value)));
        g.MapPost("/offers/{id:int}/decline", async (int id, Ops ops) => await ops.Run(await Region(ops), () => ops.DeclineOffer(id, ops.Me.DriverId!.Value)));
        static async Task<int> Region(Ops ops) => await ops.Db.Drivers.Where(d => d.Id == ops.Me.DriverId).Select(d => d.RegionId).FirstAsync();
        g.MapGet("/open", async (ShipDb db, Me me, Ops ops) =>
        {
            var d = await db.Drivers.AsNoTracking().FirstAsync(x => x.Id == me.DriverId);
            if (d.Lat is null) return [];
            var (at, max, list) = (new Pt(d.Lat.Value, d.Lng!.Value), (await ops.Set()).OpenRadiusKm, new List<(double, object)>());
            foreach (var id in await Around(db, d).OrderBy(t => t.SearchAt).Select(t => t.Id).Take(60).ToListAsync()) { var t = await ops.Trip(id); var km = Geo.Km(at, Ops.First(t)); if (km <= max) list.Add((km, await Views.Brief(ops, t, km))); }
            return list.OrderBy(x => x.Item1).Select(x => x.Item2).Take(30).ToList();
        });
        g.MapPost("/trips/{id:int}/take", async (int id, Ops ops) => await ops.Run(await Region(ops), () => ops.TakeOpen(id, ops.Me.DriverId!.Value)));
        g.MapGet("/trips/{id:int}", async (int id, Ops ops) =>
        {
            var t = await ops.Trip(id);
            if (t.DriverId != ops.Me.DriverId) throw AppError.NotFound("Chuyến");
            var orders = new List<object>();
            foreach (var o in t.Orders.OrderBy(o => o.Pickup.TripSeq)) orders.Add(await Views.Order(ops, o, Eye.Driver));
            var owners = t.Orders.SelectMany(o => o.Stops).Select(s => "stop:" + s.Id).Concat(t.Orders.Select(o => "return:" + o.Id)).ToList();
            return new { trip = new { t.Id, t.Code, t.Status, t.Service, t.DistanceM, t.Line, t.WeightKg, t.AssignedAt, t.DoneAt, net = await ops.NetOf(t.Orders.Where(o => o.Status != OrderStatus.Cancelled)), cash = t.Orders.Where(o => o.Status != OrderStatus.Cancelled && o.PayBy != PayBy.Wallet).Sum(o => o.Due), cod = t.Orders.Sum(o => o.Stops.Where(s => s.Status == StopStatus.Done).Sum(s => s.Cod)), t.Held }, orders, photos = await ops.Db.Files.Where(f => owners.Contains(f.Owner)).Select(f => new { f.Id, f.Owner }).ToListAsync() };
        });
        g.MapPost("/trips/{id:int}/leave", async (int id, ReasonReq r, Ops ops) => await ops.Run(await Region(ops), async () => { AppError.If((await ops.Trip(id)).DriverId != ops.Me.DriverId, "Chuyến không thuộc về bạn."); await ops.Leave(id, r.Reason, false); }));

        // ---------- Các bước của đơn ----------
        g.MapPost("/orders/{id:int}/arrive", async (int id, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.ArrivePickup(id, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/pickup", async (int id, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.PickUp(id, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/stops/{stop:int}/arrive", async (int id, int stop, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.ArriveStop(id, stop, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/stops/{stop:int}/deliver", async (int id, int stop, StopDone r, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.Deliver(id, stop, r, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/stops/{stop:int}/fail", async (int id, int stop, ReasonReq r, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.FailStop(id, stop, r.Reason, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/return", async (int id, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), () => ops.ReturnGoods(id, ops.Me.DriverId)));
        g.MapPost("/orders/{id:int}/tolls", async (int id, TollReq r, Ops ops) => await ops.Run(await Lane(ops.Db, ops.Me, id), async () => { await ops.AddToll(id, r.Name, r.Amount, ops.Me.DriverId); await ops.Db.SaveChangesAsync(); return new { id = await ops.Db.TollFees.Where(f => f.OrderId == id).MaxAsync(f => f.Id) }; }));

        // ---------- Ví, thu nhập ----------
        g.MapGet("/wallet", async (Ops ops, int? page) =>
        {
            var (db, me) = (ops.Db, ops.Me.DriverId);
            var a = await db.Accounts.AsNoTracking().FirstAsync(x => x.Kind == AccountKind.Driver && x.DriverId == me);
            return new
            {
                wallet = new { a.Balance, a.Held, a.Free }, minWithdraw = (await ops.Set()).MinWithdraw,
                requests = await db.Cash.Where(r => r.AccountId == a.Id).OrderByDescending(r => r.Id).Take(20).Select(r => new { r.Id, r.Code, r.Kind, r.Status, r.Amount, r.At, r.DoneAt, r.Note }).ToListAsync(),
                entries = await CustomerApi.Entries(db, db.Entries.Where(e => e.AccountId == a.Id)).Paged(page ?? 1, 40)
            };
        });
        g.MapPost("/wallet/topup/{id:int}/payhub", (int id, Ops ops, PayHubGate gate) => PayHubLink.Start(ops, gate, id, ""));
        g.MapPost("/wallet/topup", (AmountReq r, Ops ops, PayHubGate gate) => ops.Run(async () => await CustomerApi.TopUpInfo(ops, gate.On, await ops.TopUp(await ops.DriverAccount(ops.Me.DriverId!.Value), r.Amount))));
        g.MapPost("/wallet/withdraw", (AmountReq r, Ops ops) => ops.Run(async () => { var d = await Self(ops.Db, ops.Me); await ops.Withdraw(await ops.DriverAccount(d.Id), r.Amount, d.BankBin, d.BankAccount, d.BankHolder); }));
        g.MapGet("/earnings", async (ShipDb db, Me me, DateOnly from, DateOnly to) => await Drivers.Earnings(db, me.DriverId!.Value, from, to));
        g.MapGet("/history", async (ShipDb db, Me me, int? page) => await db.Trips.Where(t => t.DriverId == me.DriverId && t.Status != TripStatus.Active).OrderByDescending(t => t.Id).Select(t => new { t.Id, t.Code, t.Status, t.Service, t.AssignedAt, t.DoneAt, t.DistanceM, Orders = t.Orders.Count, Net = t.Orders.Sum(o => o.DriverNet), Stars = t.Orders.Max(o => o.Stars), From = t.Orders.SelectMany(o => o.Stops).Where(s => s.Seq == 0).Select(s => s.Address).First(), To = t.Orders.SelectMany(o => o.Stops).Where(s => s.Seq > 0).OrderByDescending(s => s.TripSeq).Select(s => s.Address).First() }).Paged(page ?? 1, 30));
        Tickets.MapSelf(g);
        Notices.MapSelf(g);
        Files.Map(g);
    }
}
