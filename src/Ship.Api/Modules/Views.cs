using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public enum Eye { Staff, Customer, Driver, Receiver }

/// <summary>Một đơn nhìn từ từng phía: mỗi người chỉ thấy phần của mình.</summary>
public static class Views
{
    public static async Task<object> Order(Ops ops, Order o, Eye eye, int? stopId = null)
    {
        var db = ops.Db;
        var d = o.Trip is { DriverId: not null } ? o.Trip.Driver ?? await db.Drivers.FirstAsync(x => x.Id == o.Trip.DriverId) : null;
        var (running, money, staff) = (o.Status is OrderStatus.Assigned or OrderStatus.AtPickup or OrderStatus.Delivering or OrderStatus.Returning, eye != Eye.Receiver, eye == Eye.Staff);
        string Tel(string p) => staff || o.Open ? p : p.Hide();
        var tax = await ops.Tax(Clock.Today);
        var stops = o.Stops.OrderBy(s => s.Seq).Where(s => stopId is null || s.Id == stopId || s.Seq == 0).ToList();
        var next = o.Status switch { OrderStatus.Assigned or OrderStatus.AtPickup => o.Pickup, OrderStatus.Delivering => stopId is { } sid && o.Stops.First(s => s.Id == sid) is { Status: StopStatus.Pending or StopStatus.Arrived } mine ? mine : o.Stops.Where(s => s.Seq > 0 && s.Status is StopStatus.Pending or StopStatus.Arrived).OrderBy(s => s.TripSeq).FirstOrDefault(), _ => null };
        int? eta = d is { Lat: { } la, Lng: { } ln } && next is not null ? (int)Math.Ceiling(Geo.Km(new(la, ln), new(next.Lat, next.Lng)) * Geo.Bend / Math.Max(8, o.VehicleType!.SpeedKmh) * 60) : null;
        var seen = d is not null && running && d.SeenAt > Clock.UtcNow.AddMinutes(-15);
        return new
        {
            o.Id, o.Code, o.Status, o.Service, o.RegionId, o.Goods, o.WeightKg, o.Note, o.NeedPin, o.Source, o.TripId, TripCode = o.Trip?.Code, TripStatus = o.Trip?.Status, Alert = staff ? o.Trip?.AlertAt : null, OpenAt = staff ? o.Trip?.OpenAt : null, How = staff ? o.Trip?.How : null,
            Vehicle = new { o.VehicleType!.Id, o.VehicleType.Name, o.VehicleType.Icon },
            o.DistanceM, o.DurationS, o.Estimated, o.Line, o.CreatedAt, o.ScheduledAt, o.SearchAt, o.AssignedAt, o.ArrivedAt, o.PickedAt, o.DoneAt, o.CancelBy, o.CancelReason, o.Stars, Review = money ? o.Review : "",
            PayBy = money || o.PayBy == PayBy.ReceiverCash ? o.PayBy : (PayBy?)null, Due = money || o.PayBy == PayBy.ReceiverCash ? o.Due : (decimal?)null,
            Fare = money ? new { o.FareRoad, o.FareStops, o.FareExtras, o.FarePeak, o.PeakPercent, o.ReturnFee, o.Discount, o.Tolls, o.CancelFee, Total = o.Fare, Extras = o.Extras.Select(e => new { e.Name, e.Amount }) } : null,
            CodTotal = money ? o.CodTotal : (decimal?)null,
            TollFees = money ? o.TollFees.OrderBy(f => f.Id).Select(f => new { f.Id, f.Name, f.Amount, f.Status, f.At }) : null,
            Net = eye is Eye.Driver or Eye.Staff ? o.Status == OrderStatus.Completed || o.Status == OrderStatus.Cancelled ? o.DriverNet : await ops.NetOf([o]) : (decimal?)null,
            Split = staff ? new { o.Commission, o.Vat, o.Pit, o.CommissionPercent, VatPercent = tax.Vat, PitPercent = tax.Pit } : null,
            CancelCost = eye == Eye.Customer && o.Open ? await ops.CancelCost(o) : (decimal?)null,
            Customer = eye is Eye.Staff or Eye.Driver ? new { Id = staff ? o.CustomerId : 0, o.Customer!.Name, Phone = Tel(o.Customer.Phone), o.Customer.Kind } : null,
            Driver = d is null ? null : new { Id = staff ? d.Id : 0, d.FullName, Phone = Tel(d.Phone), d.Plate, d.VehicleName, d.Rating, d.RatingCount, Lat = seen || staff && running ? d.Lat : null, Lng = seen || staff && running ? d.Lng : null, d.Heading, SeenAt = running ? d.SeenAt : null },
            Eta = running ? eta : null, NextStop = next?.Id,
            Secret = eye is Eye.Staff or Eye.Customer ? o.Secret.ToString("N") : null,
            Stops = stops.Select(s => new
            {
                s.Id, s.Seq, s.TripSeq, s.Address, Detail = eye == Eye.Receiver && s.Seq == 0 ? "" : s.Detail, s.Lat, s.Lng, s.Name, Phone = eye == Eye.Receiver && s.Seq == 0 ? s.Phone.Hide() : Tel(s.Phone), s.Note, s.Ref, s.Cod, s.Status, s.ArrivedAt, s.DoneAt, s.Receiver, s.FailReason, OffM = staff ? s.OffM : null,
                Pin = eye is Eye.Driver ? null : s.Pin, Key = eye is Eye.Staff or Eye.Customer ? s.Key : null
            })
        };
    }
    public static async Task<object> Photos(ShipDb db, Order o, int? stopId = null)
    {
        var owners = o.Stops.Where(s => stopId is null || s.Id == stopId).Select(s => "stop:" + s.Id).ToList();
        if (stopId is null) owners.AddRange(o.TollFees.Select(f => "toll:" + f.Id).Append("goods:" + o.Id).Append("return:" + o.Id));
        return await db.Files.Where(f => owners.Contains(f.Owner)).OrderBy(f => f.At).Select(f => new { f.Id, f.Owner, f.Name, f.At }).ToListAsync();
    }
    public static async Task<object> Events(ShipDb db, int orderId) => await db.Events.Where(e => e.OrderId == orderId).OrderBy(e => e.Id).Select(e => new { e.Id, e.At, e.Text, e.Who }).ToListAsync();
    /// <summary>Danh sách đơn gọn cho bảng.</summary>
    public static IQueryable<object> Rows(ShipDb db, IQueryable<Order> q) => q.Select(o => new
    {
        o.Id, o.Code, o.Status, o.Service, o.RegionId, o.Goods, o.WeightKg, o.PayBy, o.CreatedAt, o.ScheduledAt, o.SearchAt, o.DoneAt, o.CodTotal, o.Stars, o.DistanceM, o.TripId, Vehicle = o.VehicleType!.Name, o.VehicleType.Icon, Customer = o.Customer!.Name, CustomerPhone = o.Customer.Phone,
        Due = o.Status == OrderStatus.Cancelled ? o.CancelFee : o.Fare + o.ReturnFee - o.Discount + o.Tolls, Driver = o.Trip!.Driver!.FullName, o.Trip.Driver.Plate, Alert = o.Trip.AlertAt, o.CancelReason,
        From = o.Stops.Where(s => s.Seq == 0).Select(s => s.Address).First(), To = o.Stops.Where(s => s.Seq > 0).OrderBy(s => s.Seq).Select(s => s.Address).First(), Drops = o.Stops.Count(s => s.Seq > 0), Left = o.Stops.Count(s => s.Seq > 0 && (s.Status == StopStatus.Pending || s.Status == StopStatus.Arrived))
    });
    public static IQueryable<Order> Filter(IQueryable<Order> q, string? tab, string? text)
    {
        q = tab switch
        {
            "open" => q.Where(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled),
            "searching" => q.Where(o => o.Status == OrderStatus.Searching), "waiting" => q.Where(o => o.Status == OrderStatus.Waiting),
            "running" => q.Where(o => o.Status == OrderStatus.Assigned || o.Status == OrderStatus.AtPickup || o.Status == OrderStatus.Delivering || o.Status == OrderStatus.Returning),
            "done" => q.Where(o => o.Status == OrderStatus.Completed), "cancelled" => q.Where(o => o.Status == OrderStatus.Cancelled),
            _ => q
        };
        text = text.Cut(60);
        if (text == "") return q;
        var like = "%" + text.Replace("%", "").Replace("_", "") + "%";
        return q.Where(o => EF.Functions.ILike(o.Code, like) || EF.Functions.ILike(o.Customer!.Name, like) || o.Customer.Phone.Contains(text) || o.Stops.Any(s => s.Phone.Contains(text) || EF.Functions.ILike(s.Ref, like) || EF.Functions.ILike(s.Name, like) || EF.Functions.ILike(s.Address, like)));
    }
    /// <summary>Một chuyến trước khi nhận: đủ để quyết định, chưa có số điện thoại.</summary>
    public static async Task<object> Brief(Ops ops, Trip t, double? km = null)
    {
        var open = t.Orders.Where(o => o.Open).ToList();
        var stops = open.SelectMany(o => o.Stops).OrderBy(s => s.TripSeq).ToList();
        return new
        {
            t.Id, t.Code, t.Service, Vehicle = t.VehicleType!.Name, t.VehicleType.Icon, t.WeightKg, t.DistanceM, t.Line, Orders = open.Count, Net = await ops.NetOf(open), Need = await ops.NeedOf(open), Cod = open.Sum(o => o.CodTotal), Cash = open.Where(o => o.PayBy != PayBy.Wallet).Sum(o => o.Due),
            Goods = string.Join(", ", open.Select(o => o.Goods).Distinct().Take(3)), Extras = open.SelectMany(o => o.Extras).Select(e => e.Name).Distinct(), Km = km is { } k ? Math.Round(k, 1) : (double?)null, t.SearchAt, t.AlertAt, t.OpenAt,
            Stops = stops.Select(s => new { s.Id, s.Seq, s.Address, s.Lat, s.Lng, s.Cod })
        };
    }
}
