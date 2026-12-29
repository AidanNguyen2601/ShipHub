using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>
/// Chỉ chạy khi có dữ liệu mẫu và Seed:DemoLive bật: lái các tài xế ảo để một người thử được trọn vòng một đơn.
/// Tài xế nào có người đăng nhập app thì thôi là ảo. Tốc độ nhanh hơn thật khoảng sáu lần.
/// </summary>
public class Simulator(IServiceScopeFactory scopes, ILogger<Simulator> log) : BackgroundService
{
    private const double Speed = 6, Beat = 3;
    private readonly Random _r = new();
    private readonly Dictionary<int, DateTimeOffset> _wait = [];
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Beat));
        while (await timer.WaitForNextTickAsync(stop))
            try
            {
                using var s = scopes.CreateScope();
                var db = s.ServiceProvider.GetRequiredService<ShipDb>();
                foreach (var d in await db.Drivers.AsNoTracking().Include(d => d.VehicleType).Where(d => d.Bot && d.Online && d.Status == DriverStatus.Active).ToListAsync(stop))
                    try { await Drive(d); }
                    catch (Exception ex) when (ex is AppError or DbUpdateException) { log.LogDebug("Tài xế ảo {Id}: {Message}", d.Id, ex.Message); _wait[d.Id] = Clock.UtcNow.AddSeconds(20); }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Tài xế ảo gặp lỗi, thử lại sau."); }
    }
    private async Task Drive(Driver d)
    {
        using var s = scopes.CreateScope();
        var (db, ops, now) = (s.ServiceProvider.GetRequiredService<ShipDb>(), s.ServiceProvider.GetRequiredService<Ops>(), Clock.UtcNow);
        (ops.Me.DriverId, ops.Me.Shown, ops.NoPhoto) = (d.Id, d.FullName, true);
        var (at, wait) = (new Pt(d.Lat ?? 10.77, d.Lng ?? 106.7), _wait.TryGetValue(d.Id, out var w) && w > now);
        var trip = await db.Trips.AsNoTracking().Include(t => t.Orders).ThenInclude(o => o.Stops).FirstOrDefaultAsync(t => t.DriverId == d.Id && t.Status == TripStatus.Active);
        if (trip is null)
        {
            if (await db.Offers.AsNoTracking().FirstOrDefaultAsync(f => f.DriverId == d.Id && f.Answer == null) is { } f && f.SentAt < now.AddSeconds(-4))
                await ops.Run(d.RegionId, () => _r.NextDouble() < 0.88 ? ops.AcceptOffer(f.Id, d.Id) : ops.DeclineOffer(f.Id, d.Id));
            else if (!wait && _r.NextDouble() < 0.05 && await db.Trips.Where(t => t.RegionId == d.RegionId && t.VehicleTypeId == d.VehicleTypeId && t.Status == TripStatus.Searching && t.OpenAt < now.AddSeconds(-15)).Select(t => (int?)t.Id).FirstOrDefaultAsync() is { } open)
                await ops.Run(d.RegionId, () => ops.TakeOpen(open, d.Id));
            else await Go(db, d, new(at.Lat + (_r.NextDouble() - 0.5) * 0.0004, at.Lng + (_r.NextDouble() - 0.5) * 0.0004), null);
            return;
        }
        if (wait) { await Go(db, d, at, trip.Id); return; }
        var back = trip.Orders.FirstOrDefault(o => o.Status == OrderStatus.Returning);
        var next = back?.Pickup ?? trip.Orders.Where(o => o.Open).SelectMany(o => o.Stops).Where(x => x.Status is StopStatus.Pending or StopStatus.Arrived).OrderBy(x => x.TripSeq).FirstOrDefault();
        if (next is null) return;
        var goal = new Pt(next.Lat, next.Lng);
        var (km, step) = (Geo.Km(at, goal), d.VehicleType!.SpeedKmh * Speed / 3600 * Beat / Geo.Bend);
        if (km > step) { await Go(db, d, new(at.Lat + (goal.Lat - at.Lat) * step / km, at.Lng + (goal.Lng - at.Lng) * step / km), trip.Id); return; }
        await Go(db, d, goal, trip.Id);
        var o = trip.Orders.First(x => x.Id == next.OrderId);
        _wait[d.Id] = now.AddSeconds(_r.Next(8, 18));
        await ops.Run(d.RegionId, () => back is not null ? ops.ReturnGoods(o.Id, d.Id) : next.Seq == 0 ? next.Status == StopStatus.Pending ? ops.ArrivePickup(o.Id, d.Id) : ops.PickUp(o.Id, d.Id) : next.Status == StopStatus.Pending ? ops.ArriveStop(o.Id, next.Id, d.Id) : ops.Deliver(o.Id, next.Id, new(null, next.Pin, goal.Lat, goal.Lng), d.Id));
    }
    private static async Task Go(ShipDb db, Driver d, Pt to, int? trip)
    {
        var (now, turn) = (Clock.UtcNow, Math.Atan2(to.Lng - (d.Lng ?? to.Lng), to.Lat - (d.Lat ?? to.Lat)) * 180 / Math.PI);
        await db.Drivers.Where(x => x.Id == d.Id && x.Bot).ExecuteUpdateAsync(u => u.SetProperty(x => x.Lat, to.Lat).SetProperty(x => x.Lng, to.Lng).SetProperty(x => x.Heading, turn).SetProperty(x => x.SeenAt, now));
        if (trip is not null && Geo.Km(new(d.Lat ?? 0, d.Lng ?? 0), to) > 0.03) { db.Track.Add(new TrackPoint { DriverId = d.Id, TripId = trip, At = now, Lat = to.Lat, Lng = to.Lng }); await db.SaveChangesAsync(); }
    }
}
