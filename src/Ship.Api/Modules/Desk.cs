using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record StaffOrderReq(int? CustomerId, string? Phone, string? Name, OrderReq Order);
public record AssignReq(int DriverId);
public record MakeReq(int RegionId, List<Ops.Plan> Plans);
public record SurgeReq(decimal Percent, int Minutes, string? Note);

/// <summary>Bàn điều phối: đơn, bản đồ, gán tài xế, gom chuyến.</summary>
public static class Desk
{
    private static readonly Role[] Crew = [Role.Operations, Role.Dispatcher];
    private static async Task<int> Lane(Ops ops, int order)
    {
        var region = await ops.Db.Orders.Where(o => o.Id == order).Select(o => (int?)o.RegionId).FirstOrDefaultAsync();
        return region is { } r && ops.Me.Sees(r) ? r : throw AppError.NotFound("Đơn");
    }
    private static async Task<int> LaneOfTrip(Ops ops, int trip)
    {
        var region = await ops.Db.Trips.Where(o => o.Id == trip).Select(o => (int?)o.RegionId).FirstOrDefaultAsync();
        return region is { } r && ops.Me.Sees(r) ? r : throw AppError.NotFound("Chuyến");
    }
    private static IQueryable<T> See<T>(IQueryable<T> q, Me me, System.Linq.Expressions.Expression<Func<T, bool>> inside) => me.User.RegionIds.Count == 0 ? q : q.Where(inside);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/orders", async (ShipDb db, Me me, string? tab, string? q, int? region, ServiceKind? service, DateOnly? from, DateOnly? to, int? customer, int? driver, int? page, int? size) =>
        {
            var x = Views.Filter(See(db.Orders.AsNoTracking(), me, o => me.User.RegionIds.Contains(o.RegionId)), tab, q);
            if (region is { } r) x = x.Where(o => o.RegionId == r);
            if (service is { } s) x = x.Where(o => o.Service == s);
            if (customer is { } c) x = x.Where(o => o.CustomerId == c);
            if (driver is { } d) x = x.Where(o => o.Trip!.DriverId == d);
            if (from is { } f) { var a = f.Start(); x = x.Where(o => o.CreatedAt >= a); }
            if (to is { } t) { var b = t.AddDays(1).Start(); x = x.Where(o => o.CreatedAt < b); }
            return await Views.Rows(db, x.OrderByDescending(o => o.Id)).Paged(page ?? 1, size);
        });
        api.MapGet("/orders/{id:int}", async (int id, Ops ops) =>
        {
            await Lane(ops, id);
            var o = await ops.Order(id);
            return new
            {
                order = await Views.Order(ops, o, Eye.Staff), photos = await Views.Photos(ops.Db, o), events = await Views.Events(ops.Db, id),
                offers = o.TripId is null ? [] : await ops.Db.Offers.Where(f => f.TripId == o.TripId).OrderBy(f => f.Id).Select(f => new { f.Id, Driver = f.Driver!.FullName, f.DriverId, f.SentAt, f.AnsweredAt, f.Answer, f.Km }).ToListAsync(),
                track = o.TripId is null ? [] : await ops.Db.Track.Where(p => p.TripId == o.TripId).OrderBy(p => p.At).Select(p => new { p.Lat, p.Lng, p.At }).Take(3000).ToListAsync(),
                txns = !ops.Me.Is(Role.Accountant, Role.Operations, Role.Support) ? [] : await ops.Db.Txns.Where(t => t.OrderId == id).OrderBy(t => t.Id).Select(t => new { t.Id, t.At, t.Kind, t.Memo, Entries = t.Entries.OrderBy(e => e.Id).Select(e => new { Account = e.Account!.Kind, e.Label, e.Amount }).ToList() }).ToListAsync()
            };
        });
        // Đặt đơn hộ khách gọi tổng đài. Số lạ thì mở tài khoản mới, khách tự đặt mật khẩu qua tổng đài sau.
        api.MapPost("/orders", async (StaffOrderReq r, Ops ops) =>
        {
            AppError.If(r.Order is null, "Thiếu thông tin đơn.");
            var id = r.CustomerId ?? await ops.Run(async () =>
            {
                var phone = r.Phone.Phone();
                if (await ops.Db.Customers.Where(c => c.Phone == phone).Select(c => (int?)c.Id).FirstOrDefaultAsync() is { } old) return old;
                var c = new Customer { Phone = phone, Name = r.Name.Need("tên khách", 100), CreatedAt = Clock.UtcNow };
                Passwords.Set(c, Passwords.Generate());
                ops.Db.Customers.Add(c);
                await ops.Db.SaveChangesAsync();
                ops.OpenAccounts(null, c);
                return c.Id;
            });
            var o = await CustomerApi.Place(ops, id, r.Order!, Source.Staff);
            return new { o.Id, o.Code };
        }).Allow([.. Crew, Role.Support]);
        api.MapPost("/quote", (QuoteReq r, Ops ops) => PublicApi.Ask(ops, r, null));
        api.MapPost("/orders/{id:int}/cancel", async (int id, ReasonReq r, bool? charge, Ops ops) => await ops.Run(await Lane(ops, id), () => { ops.Log("Hủy đơn", $"#{id}: {r.Reason}"); return ops.Cancel(id, r.Reason, charge == true ? By.Customer : By.Staff); })).Allow([.. Crew, Role.Support]);
        api.MapPost("/orders/{id:int}/tolls/{fee:int}", async (int id, int fee, bool yes, Ops ops) => await ops.Run(await Lane(ops, id), () => { ops.Log(yes ? "Duyệt phí phát sinh" : "Từ chối phí phát sinh", $"Đơn #{id}, khoản #{fee}"); return ops.DecideToll(id, fee, yes, null); })).Allow([.. Crew, Role.Support]);
        // Tài xế mất máy hoặc hết pin: điều phối bấm thay từng bước.
        api.MapPost("/orders/{id:int}/step", async (int id, string act, int? stop, StopDone? r, Ops ops) => await ops.Run(await Lane(ops, id), async () =>
        {
            ops.NoPhoto = true;
            ops.Log("Bấm thay tài xế", $"Đơn #{id}: {act}");
            await (act switch { "arrive" when stop is null => ops.ArrivePickup(id, null), "arrive" => ops.ArriveStop(id, stop.Value, null), "pickup" => ops.PickUp(id, null), "deliver" => ops.Deliver(id, stop ?? 0, r ?? new(null, null), null), "fail" => ops.FailStop(id, stop ?? 0, r?.Receiver, null), "return" => ops.ReturnGoods(id, null), _ => throw new AppError("Bước không hợp lệ.") });
        })).Allow(Crew);

        // ---------- Bản đồ ----------
        api.MapGet("/live", async (ShipDb db, Me me, Ops ops, int? region) =>
        {
            var (now, fresh) = (Clock.UtcNow, Clock.UtcNow.AddMinutes(-15));
            var trips = await See(db.Trips.AsNoTracking(), me, t => me.User.RegionIds.Contains(t.RegionId)).Where(t => (region == null || t.RegionId == region) && (t.Status == TripStatus.Searching || t.Status == TripStatus.Active)).OrderBy(t => t.SearchAt).Select(t => new
            {
                t.Id, t.Code, t.Status, t.Service, t.RegionId, t.VehicleTypeId, Vehicle = t.VehicleType!.Name, t.VehicleType.Icon, t.SearchAt, t.OpenAt, t.AlertAt, t.AssignedAt, t.DriverId, t.WeightKg, t.DistanceM, t.Line, Driver = t.Driver!.FullName, t.Driver.Plate,
                Offer = t.Offers.Where(f => f.Answer == null).Select(f => new { f.Driver!.FullName, f.ExpiresAt }).FirstOrDefault(), Asked = t.Offers.Count,
                Orders = t.Orders.Where(o => o.Status != OrderStatus.Cancelled).Select(o => new { o.Id, o.Code, o.Status, o.Goods, Customer = o.Customer!.Name, o.CodTotal }).ToList(),
                Stops = t.Orders.Where(o => o.Status != OrderStatus.Cancelled).SelectMany(o => o.Stops).OrderBy(s => s.TripSeq).Select(s => new { s.Id, s.OrderId, s.Seq, s.TripSeq, s.Address, s.Name, s.Lat, s.Lng, s.Status }).ToList()
            }).Take(500).ToListAsync();
            var drivers = await See(db.Drivers.AsNoTracking(), me, d => me.User.RegionIds.Contains(d.RegionId)).Where(d => d.Status == DriverStatus.Active && d.Lat != null && (region == null || d.RegionId == region) && (d.Online && d.SeenAt > fresh || db.Trips.Any(t => t.DriverId == d.Id && t.Status == TripStatus.Active))).Select(d => new { d.Id, d.FullName, d.Phone, d.Plate, d.VehicleTypeId, d.VehicleType!.Icon, d.Lat, d.Lng, d.Heading, d.SeenAt, d.Online, TripId = db.Trips.Where(t => t.DriverId == d.Id && t.Status == TripStatus.Active).Select(t => (int?)t.Id).FirstOrDefault() }).Take(3000).ToListAsync();
            var day = Clock.Today.Start();
            var today = await See(db.Orders.AsNoTracking(), me, o => me.User.RegionIds.Contains(o.RegionId)).Where(o => (region == null || o.RegionId == region) && (o.CreatedAt >= day || o.DoneAt >= day)).GroupBy(o => o.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
            return new { now, trips, drivers, waiting = await db.Orders.CountAsync(o => o.Status == OrderStatus.Waiting && o.Service == ServiceKind.SameDay && (region == null || o.RegionId == region)), today, tickets = await db.Tickets.CountAsync(t => t.Status == TicketStatus.Open), pendingDrivers = await db.Drivers.CountAsync(d => d.Status == DriverStatus.Pending) };
        });
        api.MapGet("/trips/{id:int}/candidates", async (int id, Ops ops) =>
        {
            await LaneOfTrip(ops, id);
            var t = await ops.Trip(id);
            var need = await ops.NeedOf(t.Orders);
            return new { need, list = (await ops.Nearby(t, 30, false)).Take(30).Select(x => new { x.D.Id, x.D.FullName, x.D.Phone, x.D.Plate, x.D.Rating, km = Math.Round(x.Km, 1), x.Free, short_ = x.Free < need, busy = ops.Db.Trips.Any(b => b.DriverId == x.D.Id && b.Status == TripStatus.Active), refused = t.Offers.Any(f => f.DriverId == x.D.Id && f.Answer is Answer.Declined or Answer.Expired) }) };
        }).Allow(Crew);
        api.MapPost("/trips/{id:int}/assign", async (int id, AssignReq r, Ops ops) => await ops.Run(await LaneOfTrip(ops, id), () => ops.Assign(id, r.DriverId))).Allow(Crew);
        api.MapPost("/trips/{id:int}/leave", async (int id, ReasonReq r, Ops ops) => await ops.Run(await LaneOfTrip(ops, id), () => { ops.Log("Đổi tài xế", $"Chuyến #{id}: {r.Reason}"); return ops.Leave(id, r.Reason, true); })).Allow(Crew);
        api.MapPost("/trips/{id:int}/reopen", async (int id, Ops ops) => await ops.Run(await LaneOfTrip(ops, id), async () =>
        {
            var t = await ops.Trip(id);
            AppError.If(t.Status != TripStatus.Searching, "Chuyến đã có người nhận.");
            t.Offers.RemoveAll(f => f.Answer is Answer.Expired);
            (t.SearchAt, t.OpenAt, t.AlertAt) = (Clock.UtcNow, null, null);
            foreach (var o in t.Orders.Where(o => o.Open)) ops.Say(o, "Điều phối cho tìm lại từ đầu");
        })).Allow(Crew);

        // ---------- Gom chuyến ----------
        api.MapGet("/batches", async (int region, Ops ops) =>
        {
            AppError.If(!ops.Me.Sees(region), "Khu vực này không thuộc phần việc của bạn.");
            var plans = await ops.PlanBatches(region);
            var ids = plans.SelectMany(p => p.OrderIds).ToList();
            var orders = await ops.Db.Orders.AsNoTracking().Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.Code, o.Goods, o.WeightKg, o.CodTotal, o.Fare, o.CreatedAt, Customer = o.Customer!.Name, Stops = o.Stops.OrderBy(s => s.Seq).Select(s => new { s.Id, s.Seq, s.Address, s.Name, s.Lat, s.Lng }).ToList() }).ToListAsync();
            return new { plans, orders, at = (await ops.Set()).BatchAt };
        }).Allow(Crew);
        api.MapPost("/batches", async (MakeReq r, Ops ops) =>
        {
            AppError.If(!ops.Me.Sees(r.RegionId), "Khu vực này không thuộc phần việc của bạn.");
            AppError.If(r.Plans is not { Count: > 0 }, "Chưa chọn chuyến nào.");
            return await ops.Run(r.RegionId, async () => { var codes = new List<string>(); foreach (var p in r.Plans) codes.Add((await ops.MakeTrip(r.RegionId, p)).Code); ops.Log("Gom chuyến", string.Join(", ", codes)); return new { codes }; });
        }).Allow(Crew);
        api.MapPost("/regions/{id:int}/surge", (int id, SurgeReq r, Ops ops) => ops.Run(async () =>
        {
            var x = await ops.Db.Regions.FirstOrDefaultAsync(a => a.Id == id) ?? throw AppError.NotFound("Khu vực");
            AppError.If(!ops.Me.Sees(id), "Khu vực này không thuộc phần việc của bạn.");
            AppError.If(r.Percent is < 0 or > 100 || r.Minutes is < 0 or > 1440, "Tăng giá từ 0 đến 100%, tối đa 24 giờ.");
            (x.SurgePercent, x.SurgeUntil, x.SurgeNote) = (r.Percent, r.Percent == 0 ? null : Clock.UtcNow.AddMinutes(r.Minutes == 0 ? 60 : r.Minutes), r.Note.Cut(60));
            ops.Log("Điều chỉnh giá theo nhu cầu", $"{x.Name}: {r.Percent:0.#}%, {r.Minutes} phút, {r.Note}");
        })).Allow(Role.Operations);
    }
}
