using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public static class Reports
{
    private static (DateTimeOffset A, DateTimeOffset B) Range(DateOnly from, DateOnly to) { AppError.If(to < from || to.DayNumber - from.DayNumber > 400, "Khoảng ngày không hợp lệ."); return (from.Start(), to.AddDays(1).Start()); }
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/dashboard", async (ShipDb db, Me me, int? region) =>
        {
            var (day, now) = (Clock.Today.Start(), Clock.UtcNow);
            var from = Clock.Today.AddDays(-13).Start();
            region = me.Region(region);
            var q = db.Orders.AsNoTracking().Mine(me).Where(o => region == null || o.RegionId == region);
            var rows = await q.Where(o => o.CreatedAt >= from).Select(o => new { o.CreatedAt, o.DoneAt, o.Status, Gross = o.Fare + o.ReturnFee, o.Commission, o.Discount, o.SearchAt, o.AssignedAt, o.Service }).ToListAsync();
            var today = rows.Where(r => r.CreatedAt >= day).ToList();
            var found = today.Where(r => r.Service == ServiceKind.Now && r.AssignedAt is not null && r.SearchAt is not null).Select(r => (r.AssignedAt!.Value - r.SearchAt!.Value).TotalSeconds).Order().ToList();
            return new
            {
                today = new { orders = today.Count, done = today.Count(r => r.Status == OrderStatus.Completed), cancelled = today.Count(r => r.Status == OrderStatus.Cancelled), running = await q.CountAsync(o => o.Status == OrderStatus.Assigned || o.Status == OrderStatus.AtPickup || o.Status == OrderStatus.Delivering || o.Status == OrderStatus.Returning), searching = await q.CountAsync(o => o.Status == OrderStatus.Searching), waiting = await q.CountAsync(o => o.Status == OrderStatus.Waiting), batch = await q.CountAsync(o => o.Status == OrderStatus.Waiting && o.Service == ServiceKind.SameDay), findSeconds = found.Count == 0 ? (int?)null : (int)found[found.Count / 2] },
                money = me.Is(Role.Accountant, Role.Operations) ? new { gross = today.Where(r => r.Status == OrderStatus.Completed).Sum(r => r.Gross), commission = today.Where(r => r.Status == OrderStatus.Completed).Sum(r => r.Commission) } : null,
                alerts = await db.Trips.Mine(me).CountAsync(t => t.Status == TripStatus.Searching && t.AlertAt != null && (region == null || t.RegionId == region)),
                online = await db.Drivers.Mine(me).CountAsync(d => d.Online && (region == null || d.RegionId == region)), busy = await db.Trips.Mine(me).CountAsync(t => t.Status == TripStatus.Active && (region == null || t.RegionId == region)),
                pendingDrivers = await db.Drivers.Mine(me).CountAsync(d => d.Status == DriverStatus.Pending), tickets = await db.Tickets.Mine(me).CountAsync(t => t.Status != TicketStatus.Closed), cash = me.Limited() ? 0 : await db.Cash.CountAsync(c => c.Status == CashStatus.Waiting),
                tolls = await q.CountAsync(o => o.TollFees.Any(f => f.Status == FeeStatus.Pending) && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled),
                days = Enumerable.Range(0, 14).Select(i => Clock.Today.AddDays(i - 13)).Select(d => { var x = rows.Where(r => DateOnly.FromDateTime(r.CreatedAt.Local()) == d).ToList(); return new { date = d, orders = x.Count, done = x.Count(r => r.Status == OrderStatus.Completed) }; }),
                hours = Enumerable.Range(0, 24).Select(h => new { hour = h, orders = today.Count(r => r.CreatedAt.Local().Hour == h) })
            };
        });
        var g = api.MapGroup("/reports").Allow(Role.Operations, Role.Accountant);
        g.MapGet("/revenue", async (ShipDb db, Ops ops, Me me, DateOnly from, DateOnly to, int? region) =>
        {
            var (a, b) = Range(from, to);
            region = me.Region(region);
            // Xem theo khu vực thì phí thu hộ và bồi hoàn chỉ tính bút toán gắn với đơn của khu vực đó.
            var whole = !me.Limited() && region == null;
            var mine = db.Orders.Mine(me).Where(o => region == null || o.RegionId == region).Select(o => (int?)o.Id);
            var rows = await db.Orders.AsNoTracking().Mine(me).Where(o => o.Status == OrderStatus.Completed && o.DoneAt >= a && o.DoneAt < b && (region == null || o.RegionId == region)).Select(o => new { At = o.DoneAt!.Value, Vehicle = o.VehicleType!.Name, o.Service, Gross = o.Fare + o.ReturnFee, o.Commission, o.Discount, o.DriverNet, o.Vat, o.Pit, o.CodTotal, o.DistanceM }).ToListAsync();
            var codFee = await db.Entries.Where(e => e.Account!.Kind == AccountKind.Commission && e.Txn!.Kind == TxnKind.Cod && e.Txn.At >= a && e.Txn.At < b && (whole || mine.Contains(e.Txn.OrderId))).SumAsync(e => e.Amount);
            var adjust = -await db.Entries.Where(e => e.Account!.Kind == AccountKind.Adjust && e.Txn!.At >= a && e.Txn.At < b && (whole || mine.Contains(e.Txn.OrderId))).SumAsync(e => e.Amount);
            // Chiết khấu là tiền đã gồm thuế GTGT của công ty.
            var vatOut = 0m;
            foreach (var x in rows.GroupBy(r => DateOnly.FromDateTime(r.At.Local()))) { var p = (await ops.Tax(x.Key)).CompanyVat; vatOut += (x.Sum(r => r.Commission) * p / (100 + p)).Whole(); }
            return new
            {
                total = new { orders = rows.Count, gross = rows.Sum(r => r.Gross), commission = rows.Sum(r => r.Commission), codFee, discount = rows.Sum(r => r.Discount), adjust, vatOut, driver = rows.Sum(r => r.DriverNet), tax = rows.Sum(r => r.Vat + r.Pit), cod = rows.Sum(r => r.CodTotal), left = rows.Sum(r => r.Commission - r.Discount) + codFee - adjust - vatOut },
                days = from.DayNumber == to.DayNumber ? [] : Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => from.AddDays(i)).Select(d => { var x = rows.Where(r => DateOnly.FromDateTime(r.At.Local()) == d).ToList(); return new { date = d, orders = x.Count, gross = x.Sum(r => r.Gross), commission = x.Sum(r => r.Commission) }; }).ToList(),
                vehicles = rows.GroupBy(r => new { r.Vehicle, r.Service }).Select(x => new { x.Key.Vehicle, x.Key.Service, orders = x.Count(), gross = x.Sum(r => r.Gross), commission = x.Sum(r => r.Commission), average = Math.Round(x.Average(r => r.Gross)), km = Math.Round(x.Average(r => r.DistanceM) / 1000.0, 1) }).OrderByDescending(x => x.gross)
            };
        });
        g.MapGet("/service", async (ShipDb db, Me me, DateOnly from, DateOnly to, int? region) =>
        {
            var (a, b) = Range(from, to);
            region = me.Region(region);
            var rows = await db.Orders.AsNoTracking().Mine(me).Where(o => o.CreatedAt >= a && o.CreatedAt < b && (region == null || o.RegionId == region)).Select(o => new { o.Status, o.Service, o.CreatedAt, o.SearchAt, o.AssignedAt, o.ArrivedAt, o.PickedAt, o.DoneAt, o.CancelBy, o.CancelReason, o.Stars, o.Trip!.How, Failed = o.Stops.Count(s => s.FailReason != ""), Drops = o.Stops.Count(s => s.Seq > 0), Off = o.Stops.Count(s => s.OffM > 500) }).ToListAsync();
            static double? Mid(IEnumerable<double> x) { var l = x.Order().ToList(); return l.Count == 0 ? null : Math.Round(l[l.Count / 2], 1); }
            var closed = rows.Where(r => r.Status is OrderStatus.Completed or OrderStatus.Cancelled).ToList();
            var now = rows.Where(r => r.Service == ServiceKind.Now).ToList();
            return new
            {
                orders = rows.Count, donePercent = closed.Count == 0 ? (double?)null : Math.Round(100.0 * closed.Count(r => r.Status == OrderStatus.Completed) / closed.Count, 1),
                findMinutes = Mid(now.Where(r => r.AssignedAt != null && r.SearchAt != null).Select(r => (r.AssignedAt!.Value - r.SearchAt!.Value).TotalMinutes)), reachMinutes = Mid(now.Where(r => r.ArrivedAt != null && r.AssignedAt != null).Select(r => (r.ArrivedAt!.Value - r.AssignedAt!.Value).TotalMinutes)), totalMinutes = Mid(now.Where(r => r.Status == OrderStatus.Completed && r.SearchAt != null).Select(r => (r.DoneAt!.Value - r.SearchAt!.Value).TotalMinutes)),
                stars = rows.Any(r => r.Stars != null) ? Math.Round(rows.Where(r => r.Stars != null).Average(r => r.Stars!.Value), 2) : (double?)null, failedStops = rows.Sum(r => r.Failed), stops = rows.Sum(r => r.Drops), offStops = rows.Sum(r => r.Off),
                how = rows.Where(r => r.How != null).GroupBy(r => r.How).Select(x => new { key = x.Key, n = x.Count() }), cancels = rows.Where(r => r.Status == OrderStatus.Cancelled).GroupBy(r => new { r.CancelBy, r.CancelReason }).Select(x => new { by = x.Key.CancelBy, reason = x.Key.CancelReason, n = x.Count() }).OrderByDescending(x => x.n).Take(20),
                hours = Enumerable.Range(0, 24).Select(h => new { hour = h, orders = rows.Count(r => r.CreatedAt.Local().Hour == h), lost = rows.Count(r => r.CreatedAt.Local().Hour == h && r.CancelBy == By.System) })
            };
        });
        g.MapGet("/drivers", async (ShipDb db, Me me, DateOnly from, DateOnly to, int? region) =>
        {
            var (a, b) = Range(from, to);
            region = me.Region(region);
            var rows = await db.Orders.Mine(me).Where(o => o.Status == OrderStatus.Completed && o.DoneAt >= a && o.DoneAt < b && (region == null || o.RegionId == region)).GroupBy(o => o.Trip!.DriverId!.Value).Select(x => new { Id = x.Key, Orders = x.Count(), Gross = x.Sum(o => o.Fare + o.ReturnFee), Net = x.Sum(o => o.DriverNet), Commission = x.Sum(o => o.Commission), Km = x.Sum(o => o.DistanceM) / 1000, Stars = x.Average(o => (double?)o.Stars) }).ToListAsync();
            var offers = await db.Offers.Where(o => o.SentAt >= a && o.SentAt < b && o.Answer != null && o.Answer != Answer.Revoked).GroupBy(o => o.DriverId).Select(x => new { Id = x.Key, All = x.Count(), Yes = x.Count(o => o.Answer == Answer.Accepted) }).ToDictionaryAsync(x => x.Id);
            var names = await db.Drivers.Select(d => new { d.Id, d.FullName, d.Plate, Vehicle = d.VehicleType!.Name }).ToDictionaryAsync(d => d.Id);
            return rows.OrderByDescending(r => r.Net).Select(r => new { r.Id, names[r.Id].FullName, names[r.Id].Plate, names[r.Id].Vehicle, r.Orders, r.Gross, r.Net, r.Commission, r.Km, Stars = r.Stars is { } s ? Math.Round(s, 2) : (double?)null, AcceptPercent = offers.TryGetValue(r.Id, out var o) && o.All > 0 ? Math.Round(100.0 * o.Yes / o.All) : (double?)null });
        });
        g.MapGet("/customers", async (ShipDb db, Me me, DateOnly from, DateOnly to, int? region) =>
        {
            var (a, b) = Range(from, to);
            region = me.Region(region);
            var rows = await db.Orders.Mine(me).Where(o => o.CreatedAt >= a && o.CreatedAt < b && (region == null || o.RegionId == region)).GroupBy(o => o.CustomerId).Select(x => new { Id = x.Key, Orders = x.Count(), Done = x.Count(o => o.Status == OrderStatus.Completed), Total = x.Where(o => o.Status == OrderStatus.Completed).Sum(o => o.Fare + o.ReturnFee), Discount = x.Where(o => o.Status == OrderStatus.Completed).Sum(o => o.Discount), Cod = x.Where(o => o.Status == OrderStatus.Completed).Sum(o => o.CodTotal) }).OrderByDescending(x => x.Total).Take(200).ToListAsync();
            var ids = rows.Select(r => r.Id).ToList();
            var names = await db.Customers.Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Name, c.Phone, c.Kind }).ToDictionaryAsync(c => c.Id);
            return rows.Select(r => new { r.Id, names[r.Id].Name, names[r.Id].Phone, names[r.Id].Kind, r.Orders, r.Done, r.Total, r.Discount, r.Cod });
        });
        g.MapGet("/heat", async (ShipDb db, Me me, DateOnly from, DateOnly to, int? region) => { var (a, b) = Range(from, to); region = me.Region(region); return await db.Orders.Mine(me).Where(o => o.CreatedAt >= a && o.CreatedAt < b && (region == null || o.RegionId == region)).SelectMany(o => o.Stops.Where(s => s.Seq == 0).Select(s => new { s.Lat, s.Lng, Lost = o.CancelBy == By.System })).Take(20000).ToListAsync(); });
    }
}
