using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Ghép tài xế theo ba cách: mời lần lượt, tự chọn, gán tay. Mọi cách đều đi qua Give.</summary>
public partial class Ops
{
    /// <summary>Vì sao tài xế chưa nhận được chuyến; null là nhận được.</summary>
    public async Task<string?> WhyNot(Driver d, Trip t, bool needSeat = true)
    {
        if (d.Status != DriverStatus.Active || !d.IsActive) return "Hồ sơ chưa được duyệt hoặc đang bị khóa.";
        if (Expired(d) is { } doc) return $"{doc} đã hết hạn.";
        if (d.VehicleTypeId != t.VehicleTypeId) return "Không đúng loại xe.";
        if (needSeat && await db.Trips.AnyAsync(x => x.DriverId == d.Id && x.Status == TripStatus.Active)) return "Đang chạy chuyến khác.";
        var (need, have) = (await NeedOf(t.Orders), (await DriverAccount(d.Id)).Free);
        return have < need ? $"Ví cần {need.Vnd()}, đang có {have.Vnd()}." : null;
    }
    public static string? Expired(Driver d) => d.LicenseExpiry < Clock.Today ? "Giấy phép lái xe" : d.InsuranceExpiry < Clock.Today ? "Bảo hiểm xe" : d.InspectionExpiry < Clock.Today ? "Đăng kiểm" : null;

    private async Task Give(Trip t, Driver d, MatchBy how)
    {
        AppError.If(t.Status != TripStatus.Searching, "Chuyến vừa có người nhận.");
        if (await WhyNot(d, t) is { } why) throw new AppError(why);
        foreach (var x in t.Offers.Where(x => x.Answer is null)) (x.Answer, x.AnsweredAt) = (x.DriverId == d.Id ? Answer.Accepted : Answer.Revoked, Clock.UtcNow);
        foreach (var x in await db.Offers.Where(x => x.DriverId == d.Id && x.Answer == null && x.TripId != t.Id).ToListAsync()) (x.Answer, x.AnsweredAt) = (Answer.Revoked, Clock.UtcNow);
        (t.DriverId, t.Driver, t.Status, t.How, t.AssignedAt, t.AlertAt) = (d.Id, d, TripStatus.Active, how, Clock.UtcNow, null);
        await Rehold(t);
        foreach (var o in t.Orders.Where(o => o.Open))
        {
            if (o.Status != OrderStatus.Searching) { Say(o, $"{d.FullName} ({d.Plate}) tiếp nhận hàng"); continue; }
            o.AssignedAt = Clock.UtcNow;
            Move(o, OrderStatus.Assigned, $"{d.FullName} ({d.Plate}) nhận đơn");
            TellOrder(o, "Đã có tài xế", $"{d.FullName}, xe {d.Plate}, đang tới lấy đơn {o.Code}.");
        }
        if (how == MatchBy.Manual) TellDriver(d.Id, NoticeKind.Trip, "Bạn được gán một chuyến", $"Chuyến {t.Code}, lấy hàng ở {Spot(t.Orders.Where(o => o.Open).SelectMany(o => o.Stops).OrderBy(x => x.TripSeq).First().Address)}.", t.Id);
        await db.SaveChangesAsync();
    }
    public async Task AcceptOffer(int offerId, int driverId)
    {
        var f = await db.Offers.FirstOrDefaultAsync(x => x.Id == offerId && x.DriverId == driverId) ?? throw AppError.NotFound("Lời mời");
        var t = await Trip(f.TripId);
        AppError.If(f.Answer is not null || f.ExpiresAt.AddSeconds(3) < Clock.UtcNow, "Lời mời đã hết hạn.");
        await Give(t, await db.Drivers.FirstAsync(d => d.Id == driverId), MatchBy.Invite);
    }
    public async Task DeclineOffer(int offerId, int driverId)
    {
        var f = await db.Offers.FirstOrDefaultAsync(x => x.Id == offerId && x.DriverId == driverId) ?? throw AppError.NotFound("Lời mời");
        if (f.Answer is null) (f.Answer, f.AnsweredAt) = (Answer.Declined, Clock.UtcNow);
    }
    public async Task TakeOpen(int tripId, int driverId)
    {
        var t = await Trip(tripId);
        AppError.If(t.Status != TripStatus.Searching, "Chuyến vừa có người nhận.");
        AppError.If(t.OpenAt is null, "Chuyến chưa mở cho tài xế tự chọn.");
        await Give(t, await db.Drivers.FirstAsync(d => d.Id == driverId), MatchBy.Open);
    }
    public async Task Assign(int tripId, int driverId)
    {
        var t = await Trip(tripId);
        await Give(t, await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId) ?? throw AppError.NotFound("Tài xế"), MatchBy.Manual);
        Log("Gán tài xế", $"{t.Code} cho {t.Driver!.FullName}");
    }

    /// <summary>Tài xế đang bật máy, đúng loại xe, đang rảnh, xếp theo khoảng cách tới điểm lấy đầu tiên.</summary>
    public async Task<List<(Driver D, double Km, decimal Free)>> Nearby(Trip t, double radiusKm, bool onlyFree = true)
    {
        var from = First(t);
        var span = radiusKm / 100;
        var fresh = Clock.UtcNow.AddMinutes(-3);
        var rows = await db.Drivers.Where(d => d.Online && d.IsActive && d.Status == DriverStatus.Active && d.VehicleTypeId == t.VehicleTypeId && d.SeenAt > fresh && d.Lat > from.Lat - span && d.Lat < from.Lat + span && d.Lng > from.Lng - span && d.Lng < from.Lng + span)
            .Where(d => !onlyFree || !db.Trips.Any(x => x.DriverId == d.Id && x.Status == TripStatus.Active) && !db.Offers.Any(x => x.DriverId == d.Id && x.Answer == null))
            .Select(d => new { D = d, Free = db.Accounts.Where(a => a.Kind == AccountKind.Driver && a.DriverId == d.Id).Select(a => a.Balance - a.Held).First() }).ToListAsync();
        // Chênh nhau chưa tới nửa cây số thì ưu tiên người được đánh giá cao hơn.
        return rows.Select(x => (x.D, Km: Geo.Km(from, new(x.D.Lat!.Value, x.D.Lng!.Value)), x.Free)).Where(x => x.Km <= radiusKm).OrderBy(x => Math.Floor(x.Km * 2)).ThenByDescending(x => x.D.Rating).ThenBy(x => x.Km).ToList();
    }
    public static Pt First(Trip t) { var s = t.Orders.Where(o => o.Open).SelectMany(o => o.Stops).OrderBy(s => s.TripSeq).First(); return new(s.Lat, s.Lng); }

    /// <summary>Một nhịp ghép tài xế của một khu vực. Trả về số chuyến có thay đổi.</summary>
    public async Task<int> Tick(int regionId)
    {
        var (s, now, n) = (await Set(), Clock.UtcNow, 0);
        foreach (var o in await db.Orders.Where(o => o.RegionId == regionId && o.Status == OrderStatus.Waiting && o.Service == ServiceKind.Now && o.ScheduledAt <= now.AddMinutes(20)).Select(o => o.Id).ToListAsync()) { await Search(await Order(o)); n++; }
        foreach (var x in await db.Offers.Where(x => x.Answer == null && x.ExpiresAt < now && db.Trips.Any(t => t.Id == x.TripId && t.RegionId == regionId)).ToListAsync()) { (x.Answer, x.AnsweredAt) = (Answer.Expired, now); n++; }
        await db.SaveChangesAsync();
        foreach (var id in await db.Trips.Where(t => t.RegionId == regionId && t.Status == TripStatus.Searching && !t.Offers.Any(x => x.Answer == null)).OrderBy(t => t.SearchAt).Select(t => t.Id).ToListAsync())
        {
            var t = await Trip(id);
            var age = now - t.SearchAt!.Value;
            if (t.Orders.Any(o => o.Status is OrderStatus.Delivering or OrderStatus.Returning)) continue; // hàng đang trên xe: chờ điều phối
            if (t.AlertAt is null && age.TotalMinutes >= s.AlertMinutes) { t.AlertAt = now; n++; }
            if (t.Service == ServiceKind.Now && age.TotalMinutes >= s.GiveUpMinutes)
            {
                foreach (var o in t.Orders.Where(o => o.Open).ToList()) await Cancel(o.Id, "Chưa tìm được tài xế, tiền giữ đã trả lại", By.System);
                n++; continue;
            }
            var tried = t.Offers.Where(x => x.SentAt >= t.SearchAt).ToList();
            var refused = t.Offers.Select(x => x.DriverId).ToHashSet();
            if (s.AutoInvite && t.OpenAt is null && tried.Count < s.InviteTries)
            {
                var need = await NeedOf(t.Orders);
                var next = (await Nearby(t, s.RadiusKm)).FirstOrDefault(x => !refused.Contains(x.D.Id) && x.Free >= need && Expired(x.D) is null);
                if (next.D is not null)
                {
                    db.Offers.Add(new Offer { TripId = t.Id, DriverId = next.D.Id, SentAt = now, ExpiresAt = now.AddSeconds(s.InviteSeconds), Km = Math.Round(next.Km, 2) });
                    var way = t.Orders.Where(o => o.Open).SelectMany(o => o.Stops).OrderBy(x => x.TripSeq).ToList();
                    TellDriver(next.D.Id, NoticeKind.Offer, $"Đơn mới, bạn nhận {(await NetOf(t.Orders.Where(o => o.Open))).Vnd()}", $"Cách bạn {next.Km:0.#} km. {Spot(way[0].Address)} đến {Spot(way[^1].Address)}.", t.Id, until: now.AddSeconds(s.InviteSeconds));
                    await db.SaveChangesAsync();
                    n++; continue;
                }
            }
            // Không còn ai để mời, hết lượt mời hoặc quá lâu: mở cho tài xế quanh đó tự chọn.
            if (t.OpenAt is null && (!s.AutoInvite || tried.Count >= s.InviteTries || age.TotalSeconds >= s.OpenAfterSeconds || tried.Count == 0 && age.TotalSeconds >= 5)) { t.OpenAt = now; n++; }
        }
        return n;
    }

    // ---------- Gom chuyến trong ngày ----------
    public record Plan(int VehicleTypeId, List<int> OrderIds, List<int> StopIds, double Km, double AloneKm, decimal WeightKg);
    /// <summary>
    /// Chia các đơn trong ngày thành chuyến: bắt đầu từ đơn xa tâm nhất, thêm dần đơn làm đường đi dài ra ít nhất,
    /// luôn lấy trước giao sau, không quá tải trọng và số điểm.
    /// </summary>
    public async Task<List<Plan>> PlanBatches(int regionId, int? vehicleTypeId = null)
    {
        var s = await Set();
        var region = await db.Regions.FirstAsync(r => r.Id == regionId);
        var left = await db.Orders.AsNoTracking().Include(o => o.Stops).Include(o => o.VehicleType).Where(o => o.RegionId == regionId && o.Service == ServiceKind.SameDay && o.Status == OrderStatus.Waiting && o.TripId == null && (vehicleTypeId == null || o.VehicleTypeId == vehicleTypeId) && (o.ScheduledAt == null || o.ScheduledAt < Clock.Today.AddDays(1).Start())).OrderBy(o => o.CreatedAt).Take(300).ToListAsync();
        var plans = new List<Plan>();
        static Pt P(Stop x) => new(x.Lat, x.Lng);
        foreach (var group in left.GroupBy(o => o.VehicleTypeId))
        {
            var (pool, type) = (group.ToList(), group.First().VehicleType!);
            while (pool.Count > 0)
            {
                var seed = pool.MaxBy(o => Geo.Km(new(region.Lat, region.Lng), P(o.Drops.Last())))!;
                pool.Remove(seed);
                var (orders, route, kg, cod) = (new List<Order> { seed }, seed.Stops.OrderBy(x => x.Seq).ToList(), seed.WeightKg, seed.CodTotal);
                while (true)
                {
                    (Order O, List<Stop> Route, double Add)? best = null;
                    foreach (var o in pool)
                    {
                        if (kg + o.WeightKg > type.MaxKg || cod + o.CodTotal > s.MaxCod || route.Count(x => x.Seq > 0) + o.Stops.Count - 1 > s.BatchStops) continue;
                        var trial = Insert(route, o);
                        var add = Long(trial) - Long(route);
                        // Chỉ ghép khi chạy chung rẻ hơn hẳn chạy riêng.
                        if (add <= Math.Max(1.5, Long([.. o.Stops.OrderBy(x => x.Seq)]) * 0.85) && (best is null || add < best.Value.Add)) best = (o, trial, add);
                    }
                    if (best is not { } b) break;
                    pool.Remove(b.O); orders.Add(b.O); route = b.Route; kg += b.O.WeightKg; cod += b.O.CodTotal;
                }
                plans.Add(new(type.Id, orders.Select(o => o.Id).ToList(), route.Select(x => x.Id).ToList(), Math.Round(Long(route) * Geo.Bend, 1), Math.Round(orders.Sum(o => o.DistanceM) / 1000.0, 1), kg));
            }
        }
        return plans;

        static double Long(List<Stop> r) { var k = 0.0; for (var i = 1; i < r.Count; i++) k += Geo.Km(P(r[i - 1]), P(r[i])); return k; }
        static List<Stop> Insert(List<Stop> route, Order o)
        {
            var (at, now) = (0, new List<Stop>(route));
            foreach (var x in o.Stops.OrderBy(x => x.Seq))
            {
                var (best, cost) = (now.Count, double.MaxValue);
                for (var i = at; i <= now.Count; i++)
                {
                    var add = (i > 0 ? Geo.Km(P(now[i - 1]), P(x)) : 0) + (i < now.Count ? Geo.Km(P(x), P(now[i])) : 0) - (i > 0 && i < now.Count ? Geo.Km(P(now[i - 1]), P(now[i])) : 0);
                    if (add < cost) (best, cost) = (i, add);
                }
                now.Insert(best, x);
                at = best + 1;
            }
            return now;
        }
    }
    /// <summary>Tạo chuyến từ kế hoạch gom và bắt đầu tìm tài xế.</summary>
    public async Task<Trip> MakeTrip(int regionId, Plan p)
    {
        var orders = await db.Orders.Include(o => o.Stops).Include(o => o.Customer).Where(o => p.OrderIds.Contains(o.Id)).ToListAsync();
        AppError.If(orders.Count == 0 || orders.Count != p.OrderIds.Distinct().Count() || orders.Any(o => o.Status != OrderStatus.Waiting || o.TripId is not null || o.RegionId != regionId || o.Service != ServiceKind.SameDay || o.VehicleTypeId != p.VehicleTypeId), "Danh sách đơn vừa thay đổi. Hãy xem lại kế hoạch gom.");
        var stops = orders.SelectMany(o => o.Stops).ToDictionary(x => x.Id);
        AppError.If(p.StopIds.Count != stops.Count || p.StopIds.Any(i => !stops.ContainsKey(i)), "Thứ tự điểm dừng không khớp với đơn.");
        foreach (var o in orders) AppError.If(p.StopIds.IndexOf(o.Pickup.Id) > o.Drops.Min(x => p.StopIds.IndexOf(x.Id)), $"Đơn {o.Code}: phải lấy hàng trước khi giao.");
        var type = await db.VehicleTypes.FirstAsync(v => v.Id == p.VehicleTypeId);
        AppError.If(orders.Sum(o => o.WeightKg) > type.MaxKg, $"Quá tải: {type.Name} chở tối đa {type.MaxKg:0} kg.");
        for (var i = 0; i < p.StopIds.Count; i++) stops[p.StopIds[i]].TripSeq = i;
        // Gộp các điểm trùng chỗ trước khi hỏi đường.
        var points = p.StopIds.Select(i => new Pt(stops[i].Lat, stops[i].Lng)).ToList();
        var road = points.Count <= 25 ? await map.Route(points) : Geo.Guess(points);
        var t = new Trip { Code = "C" + Code(7), RegionId = regionId, VehicleTypeId = type.Id, Service = ServiceKind.SameDay, Status = TripStatus.Searching, WeightKg = orders.Sum(o => o.WeightKg), DistanceM = road.Meters, Line = road.Line, CreatedAt = Clock.UtcNow, SearchAt = Clock.UtcNow, Orders = orders };
        db.Trips.Add(t);
        foreach (var o in orders) { o.SearchAt = Clock.UtcNow; Move(o, OrderStatus.Searching, $"Vào chuyến gom {t.Code} cùng {orders.Count - 1} đơn khác"); }
        await db.SaveChangesAsync();
        return t;
    }
}
