using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

public record StopReq(double Lat, double Lng, string? Address, string? Name, string? Phone, string? Detail = null, string? Note = null, decimal Cod = 0, string? Ref = null);
public record OrderReq(int VehicleTypeId, ServiceKind Service, List<StopReq> Stops, string? Goods, decimal WeightKg = 0, string? Note = null, List<int>? ExtraIds = null, PayBy PayBy = PayBy.SenderCash, string? Voucher = null, DateTimeOffset? At = null, bool NeedPin = false, decimal? ExpectTotal = null);
public record StopDone(string? Receiver, string? Pin, double? Lat = null, double? Lng = null);

/// <summary>Vòng đời một đơn: đặt, tìm tài xế, lấy hàng, giao từng điểm, trả hàng, chia tiền.</summary>
public partial class Ops
{
    public async Task<Order> Order(int id) => await db.Orders.Include(o => o.Stops).Include(o => o.Extras).Include(o => o.TollFees).Include(o => o.Customer).Include(o => o.VehicleType).Include(o => o.Trip).ThenInclude(t => t!.Driver).FirstOrDefaultAsync(o => o.Id == id) ?? throw AppError.NotFound("Đơn");
    public async Task<Trip> Trip(int id) => await db.Trips.Include(t => t.Driver).Include(t => t.Offers).Include(t => t.VehicleType).Include(t => t.Orders).ThenInclude(o => o.Stops).Include(t => t.Orders).ThenInclude(o => o.Customer).Include(t => t.Orders).ThenInclude(o => o.TollFees).Include(t => t.Orders).ThenInclude(o => o.Extras).FirstOrDefaultAsync(t => t.Id == id) ?? throw AppError.NotFound("Chuyến");

    private static readonly Dictionary<OrderStatus, string> HookName = new() { [OrderStatus.Waiting] = "created", [OrderStatus.Searching] = "searching", [OrderStatus.Assigned] = "assigned", [OrderStatus.AtPickup] = "at_pickup", [OrderStatus.Delivering] = "delivering", [OrderStatus.Returning] = "returning", [OrderStatus.Completed] = "completed", [OrderStatus.Cancelled] = "cancelled" };
    public void Say(Order o, string text) => db.Events.Add(new OrderEvent { OrderId = o.Id, At = Clock.UtcNow, Text = text.Cut(300), Who = me.Name });
    private void Move(Order o, OrderStatus s, string text)
    {
        o.Status = s;
        Say(o, text);
        if (o.Customer is { WebhookUrl: not "" }) db.Hooks.Add(new Hook { CustomerId = o.CustomerId, NextAt = Clock.UtcNow, Body = JsonSerializer.Serialize(new { @event = "order." + HookName[s], code = o.Code, status = HookName[s], at = Clock.UtcNow, refs = o.Stops.Where(x => x.Ref != "").Select(x => new { x.Ref, status = x.Status.ToString() }) }, JsonSerializerOptions.Web) });
    }

    // ---------- Đặt đơn ----------
    public async Task<Order> Place(int customerId, OrderReq r, Source source)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId && x.IsActive) ?? throw AppError.NotFound("Khách hàng");
        var s = await Set();
        AppError.If(r.Stops is not { Count: >= 2 and <= 41 }, "Đơn cần một điểm lấy và ít nhất một điểm giao.");
        AppError.If(r.At is { } at && (at < Clock.UtcNow.AddMinutes(-5) || at > Clock.UtcNow.AddDays(7)), "Giờ hẹn lấy trong vòng 7 ngày tới.");
        var (region, road, list) = await Quotes(new(r.Stops.Select(x => new Pt(x.Lat, x.Lng)).ToList(), r.Service, r.VehicleTypeId, r.ExtraIds, r.Voucher, r.At), customerId);
        var q = list.Single();
        if (q.Blocked is not null) throw new AppError(q.Blocked);
        if (q.VoucherNote is not null) throw new AppError(q.VoucherNote);
        AppError.If(r.ExpectTotal is { } want && want != q.Total, $"Giá vừa đổi thành {q.Total.Vnd()}. Xem lại rồi đặt.");
        var type = await db.VehicleTypes.FirstAsync(v => v.Id == r.VehicleTypeId);
        AppError.If(r.WeightKg < 0 || r.WeightKg > type.MaxKg, $"{type.Name} chở tối đa {type.MaxKg:0} kg.");
        AppError.If(r.PayBy == PayBy.ReceiverCash && r.Stops.Count > 2, "Người nhận trả cước chỉ dùng cho đơn một điểm giao.");
        var stops = r.Stops.Select((x, i) => new Stop
        {
            Seq = i, Lat = x.Lat, Lng = x.Lng, Address = x.Address.Need(i == 0 ? "địa chỉ lấy hàng" : $"địa chỉ giao thứ {i}", 300), Detail = x.Detail.Cut(200), Name = x.Name.Need(i == 0 ? "tên người gửi" : "tên người nhận", 100), Phone = x.Phone.Phone(),
            Note = x.Note.Cut(300), Ref = x.Ref.Cut(60), Cod = i == 0 ? 0 : x.Cod.Whole(), TripSeq = i, Key = RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyz23456789", 16), Pin = r.NeedPin && i > 0 ? RandomNumberGenerator.GetString("0123456789", 4) : ""
        }).ToList();
        AppError.If(stops.Any(x => x.Cod < 0), "Tiền thu hộ không được âm.");
        AppError.If(stops.Sum(x => x.Cod) > s.MaxCod, $"Tiền thu hộ tối đa {s.MaxCod.Vnd()} mỗi đơn.");

        var wallet = await CustomerAccount(AccountKind.Wallet, c.Id);
        AppError.If(wallet.Balance < -c.CreditLimit, $"Bạn còn nợ {(-wallet.Balance).Vnd()}. Hãy nạp ví để đặt đơn tiếp.");
        if (r.PayBy == PayBy.Wallet)
        {
            AppError.If(wallet.Free + c.CreditLimit < q.Total, $"Ví còn {Math.Max(0, wallet.Free + c.CreditLimit).Vnd()}, chưa đủ {q.Total.Vnd()}.");
            wallet.Held += q.Total;
        }
        Voucher? v = null;
        if (q.Discount > 0)
        {
            var code = r.Voucher.Cut(30).ToUpperInvariant();
            // Khóa dòng mã giảm giá: nhiều người dùng cùng lúc vẫn không vượt lượt.
            v = await db.Vouchers.FromSql($"SELECT * FROM \"Vouchers\" WHERE \"Code\" = {code} FOR UPDATE").FirstAsync();
            await db.Entry(v).ReloadAsync();
            AppError.If(v.MaxUses > 0 && v.Used >= v.MaxUses, "Mã giảm giá đã hết lượt.");
            v.Used++;
        }
        var o = new Order
        {
            Code = region.Code + Code(7), RegionId = region.Id, CustomerId = c.Id, Customer = c, VehicleTypeId = type.Id, VehicleType = type, Service = r.Service, Source = source, Goods = r.Goods.Need("loại hàng", 200), WeightKg = r.WeightKg, Note = r.Note.Cut(1000), NeedPin = r.NeedPin, PayBy = r.PayBy,
            DistanceM = road.Meters, DurationS = road.Seconds, Estimated = road.Estimated, Line = road.Line,
            FareRoad = q.Road, FareStops = q.Stops, FareExtras = q.Extras.Sum(x => x.Amount), PeakPercent = q.PeakPercent, FarePeak = q.Peak, Fare = q.Fare, Discount = q.Discount, VoucherId = v?.Id, FreeOfCommission = q.FreeOfCommission, CommissionPercent = type.CommissionPercent,
            CodTotal = stops.Sum(x => x.Cod), Held = r.PayBy == PayBy.Wallet ? q.Total : 0, CreatedAt = Clock.UtcNow, ScheduledAt = r.At, Stops = stops, Extras = q.Extras.Select(x => new OrderExtra { ExtraId = x.ExtraId, Name = x.Name, Amount = x.Amount }).ToList()
        };
        db.Orders.Add(o);
        await db.SaveChangesAsync();
        Move(o, OrderStatus.Waiting, $"Đặt đơn, cước {o.Due.Vnd()}");
        if (o.Service == ServiceKind.Now && (o.ScheduledAt is null || o.ScheduledAt < Clock.UtcNow.AddMinutes(20))) await Search(o);
        return o;
    }
    /// <summary>Đơn giao ngay bắt đầu tìm tài xế: tạo chuyến chỉ có một đơn.</summary>
    public async Task<Trip> Search(Order o)
    {
        var t = new Trip { Code = "C" + Code(7), RegionId = o.RegionId, VehicleTypeId = o.VehicleTypeId, Service = o.Service, Status = TripStatus.Searching, WeightKg = o.WeightKg, DistanceM = o.DistanceM, Line = o.Line, CreatedAt = Clock.UtcNow, SearchAt = Clock.UtcNow, Orders = [o] };
        db.Trips.Add(t);
        o.SearchAt = Clock.UtcNow;
        Move(o, OrderStatus.Searching, "Đang tìm tài xế");
        await db.SaveChangesAsync();
        return t;
    }

    // ---------- Tiền giữ của tài xế ----------
    /// <summary>Tài xế phải có sẵn: tiền thu hộ chưa giao, cộng phần chiết khấu và thuế nếu khách trả tiền mặt.</summary>
    public async Task<decimal> NeedOf(IEnumerable<Order> orders)
    {
        var (tax, s, need) = (await Tax(Clock.Today), await Set(), 0m);
        foreach (var o in orders.Where(o => o.Open))
        {
            need += o.Stops.Where(x => x.Status is StopStatus.Pending or StopStatus.Arrived).Sum(x => x.Cod);
            if (o.PayBy == PayBy.Wallet) continue;
            var most = o.Fare * (1 + s.ReturnPercent / 100);
            need += Math.Ceiling((most - o.FreeOfCommission) * o.CommissionPercent / 100 + most * (tax.Vat + tax.Pit) / 100);
        }
        return need;
    }
    private async Task Rehold(Trip t)
    {
        if (t.DriverId is not { } id) return;
        var a = await DriverAccount(id);
        var need = t.Status == TripStatus.Active ? await NeedOf(t.Orders) : 0;
        a.Held += need - t.Held;
        t.Held = need;
    }
    /// <summary>Tài xế nhận được bao nhiêu nếu chạy hết các đơn này.</summary>
    public async Task<decimal> NetOf(IEnumerable<Order> orders)
    {
        var tax = await Tax(Clock.Today);
        return orders.Sum(o => o.Status == OrderStatus.Completed ? o.DriverNet : o.Fare - ((o.Fare - o.FreeOfCommission) * o.CommissionPercent / 100).Whole() - (o.Fare * tax.Vat / 100).Whole() - (o.Fare * tax.Pit / 100).Whole());
    }

    // ---------- Lấy và giao ----------
    private static void Mine(Order o, int? driverId) => AppError.If(driverId is { } d && o.Trip?.DriverId != d, "Đơn này không thuộc chuyến của bạn.");
    public async Task ArrivePickup(int id, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        AppError.If(o.Status != OrderStatus.Assigned, "Đơn không ở bước tới lấy hàng.");
        (o.ArrivedAt, o.Pickup.ArrivedAt, o.Pickup.Status) = (Clock.UtcNow, Clock.UtcNow, StopStatus.Arrived);
        Move(o, OrderStatus.AtPickup, "Tài xế đã tới điểm lấy hàng");
        TellOrder(o, "Tài xế đã tới lấy hàng", $"{o.Trip!.Driver!.FullName} đang chờ ở {Spot(o.Pickup.Address)}. Đơn {o.Code}.", true);
    }
    public async Task PickUp(int id, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        AppError.If(o.Status is not (OrderStatus.Assigned or OrderStatus.AtPickup), "Đơn không ở bước lấy hàng.");
        await Photo($"stop:{o.Pickup.Id}", "Chụp ảnh hàng trước khi nhận.");
        (o.PickedAt, o.Pickup.Status, o.Pickup.DoneAt) = (Clock.UtcNow, StopStatus.Done, Clock.UtcNow);
        o.ArrivedAt ??= Clock.UtcNow;
        Move(o, OrderStatus.Delivering, "Đã lấy hàng, đang giao");
        TellOrder(o, "Đang giao hàng", $"Tài xế đã lấy hàng của đơn {o.Code}.");
    }
    private async Task Photo(string owner, string message) => AppError.If(!NoPhoto && (await Set()).NeedPhoto && !await db.Files.AnyAsync(f => f.Owner == owner), message);
    private static Stop Drop(Order o, int stopId)
    {
        AppError.If(o.Status != OrderStatus.Delivering, "Đơn không ở bước giao hàng.");
        var x = o.Drops.FirstOrDefault(s => s.Id == stopId) ?? throw AppError.NotFound("Điểm giao");
        AppError.If(x.Status is not (StopStatus.Pending or StopStatus.Arrived), "Điểm này đã xong.");
        return x;
    }
    public async Task ArriveStop(int id, int stopId, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        var x = Drop(o, stopId);
        AppError.If(x.Status == StopStatus.Arrived, "Đã bấm tới nơi.");
        (x.Status, x.ArrivedAt) = (StopStatus.Arrived, Clock.UtcNow);
        Say(o, $"Tài xế đã tới điểm giao {x.Seq}: {x.Name}");
    }
    public async Task Deliver(int id, int stopId, StopDone r, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        var x = Drop(o, stopId);
        if (o.NeedPin)
        {
            Attempts.Check("pin:" + x.Id);
            if ((r.Pin ?? "").Trim() != x.Pin) { Attempts.Fail("pin:" + x.Id); throw new AppError("Mã nhận hàng không đúng. Mã nằm trong liên kết theo dõi của người nhận."); }
        }
        await Photo($"stop:{x.Id}", "Chụp ảnh lúc giao hàng.");
        (x.Status, x.DoneAt, x.Receiver) = (StopStatus.Done, Clock.UtcNow, r.Receiver.Cut(100) is { Length: > 0 } who ? who : x.Name);
        x.ArrivedAt ??= Clock.UtcNow;
        if (r.Lat is { } la && r.Lng is { } ln && Geo.InVietnam(la, ln)) x.OffM = (int)Math.Min(999_000, Geo.Km(new(la, ln), new(x.Lat, x.Lng)) * 1000);
        var trip = await Trip(o.TripId!.Value);
        if (x.Cod > 0)
        {
            var fee = (x.Cod * (await Set()).CodFeePercent / 100).Whole();
            await Post(TxnKind.Cod, $"Thu hộ đơn {o.Code}, điểm {x.Seq}", o, (await DriverAccount(trip.DriverId!.Value), "Đã thu tiền hộ khách", -x.Cod), (await CustomerAccount(AccountKind.Cod, o.CustomerId), $"Thu hộ {(x.Ref == "" ? o.Code : x.Ref)}", x.Cod - fee), (await Company(AccountKind.Commission), "Phí thu hộ", fee));
        }
        Say(o, $"Đã giao điểm {x.Seq} cho {x.Receiver}{(x.Cod > 0 ? $", thu hộ {x.Cod.Vnd()}" : "")}");
        await Next(o, trip);
        if (o.Status == OrderStatus.Delivering) TellOrder(o, $"Đã giao {o.Drops.Count(s => s.Status == StopStatus.Done)} trên {o.Drops.Count()} điểm", $"{x.Receiver} đã nhận hàng. Đơn {o.Code}.");
    }
    public async Task FailStop(int id, int stopId, string? why, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        var x = Drop(o, stopId);
        (x.Status, x.DoneAt, x.FailReason) = (StopStatus.Failed, Clock.UtcNow, why.Need("lý do chưa giao được", 200));
        x.ArrivedAt ??= Clock.UtcNow;
        Say(o, $"Điểm {x.Seq} chưa giao được: {x.FailReason}");
        await Next(o, await Trip(o.TripId!.Value));
        if (o.Status == OrderStatus.Delivering) TellOrder(o, $"Chưa giao được cho {x.Name}", $"{x.FailReason}. Tài xế đi tiếp các điểm khác. Đơn {o.Code}.", true);
    }
    private async Task Next(Order o, Trip t)
    {
        if (o.Drops.Any(s => s.Status is StopStatus.Pending or StopStatus.Arrived)) { await Rehold(t); return; }
        var failed = o.Drops.Count(s => s.Status == StopStatus.Failed);
        if (failed > 0)
        {
            var fee = (o.Fare * (await Set()).ReturnPercent / 100 * failed / o.Drops.Count()).Thousand();
            o.ReturnFee = fee;
            Move(o, OrderStatus.Returning, $"Trả {failed} kiện về người gửi, phí hoàn {fee.Vnd()}");
            TellOrder(o, $"Đang trả {failed} kiện về cho bạn", $"{o.Drops.First(s => s.Status == StopStatus.Failed).FailReason}. Phí hoàn {fee.Vnd()}. Đơn {o.Code}.", true);
            await Rehold(t);
        }
        else await Settle(o, t);
    }
    public async Task ReturnGoods(int id, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        AppError.If(o.Status != OrderStatus.Returning, "Đơn không ở bước trả hàng.");
        await Photo($"return:{o.Id}", "Chụp ảnh lúc trả hàng cho người gửi.");
        foreach (var x in o.Drops.Where(s => s.Status == StopStatus.Failed)) x.Status = StopStatus.Returned;
        Say(o, "Đã trả hàng cho người gửi");
        await Settle(o, await Trip(o.TripId!.Value));
    }

    /// <summary>Chia tiền một lần: cước, chiết khấu, thuế khấu trừ, tiền mặt đã thu, mã giảm giá.</summary>
    private async Task Settle(Order o, Trip t)
    {
        foreach (var f in o.TollFees.Where(f => f.Status == FeeStatus.Pending)) f.Status = FeeStatus.Rejected;
        var tax = await Tax(Clock.Today);
        var gross = o.Fare + o.ReturnFee;
        o.Commission = ((gross - o.FreeOfCommission) * o.CommissionPercent / 100).Whole();
        (o.Vat, o.Pit) = ((gross * tax.Vat / 100).Whole(), (gross * tax.Pit / 100).Whole());
        o.DriverNet = gross + o.Tolls - o.Commission - o.Vat - o.Pit;
        o.DoneAt = Clock.UtcNow;
        Move(o, OrderStatus.Completed, "Hoàn tất");
        var driver = await DriverAccount(t.DriverId!.Value);
        var due = o.Due;
        var rows = new List<(Account, string, decimal)>
        {
            (driver, "Cước", gross), (driver, "Cầu đường, phí chờ", o.Tolls), (driver, "Chiết khấu", -o.Commission), (driver, "Thuế GTGT khấu trừ", -o.Vat), (driver, "Thuế TNCN khấu trừ", -o.Pit),
            (await Company(AccountKind.Commission), "Chiết khấu", o.Commission), (await Company(AccountKind.TaxVat), "Thuế GTGT", o.Vat), (await Company(AccountKind.TaxPit), "Thuế TNCN", o.Pit), (await Company(AccountKind.Promo), "Mã giảm giá", -o.Discount)
        };
        if (o.PayBy == PayBy.Wallet)
        {
            var w = await CustomerAccount(AccountKind.Wallet, o.CustomerId);
            w.Held -= o.Held; o.Held = 0;
            rows.Add((w, $"Cước đơn {o.Code}", -due));
        }
        else rows.Add((driver, "Đã thu tiền mặt", -due));
        await Post(TxnKind.Delivery, $"Cước đơn {o.Code}", o, [.. rows]);
        var back = o.Drops.Count(s => s.Status == StopStatus.Returned);
        TellOrder(o, back > 0 ? $"Đã trả {back} kiện về cho bạn" : "Đã giao xong", $"Đơn {o.Code}, cước {due.Vnd()}{(o.Drops.Where(s => s.Status == StopStatus.Done).Sum(s => s.Cod) is > 0 and var cod ? $", thu hộ {cod.Vnd()}" : "")}.");
        await Close(t);
    }
    /// <summary>Hết đơn mở thì đóng chuyến, tài xế rảnh.</summary>
    private async Task Close(Trip t)
    {
        if (t.Orders.All(o => !o.Open))
        {
            t.Status = t.Orders.Any(o => o.Status == OrderStatus.Completed) ? TripStatus.Done : TripStatus.Cancelled;
            t.DoneAt = Clock.UtcNow;
            foreach (var x in t.Offers.Where(x => x.Answer is null)) (x.Answer, x.AnsweredAt) = (Data.Answer.Revoked, Clock.UtcNow);
        }
        await Rehold(t);
    }

    // ---------- Phí phát sinh ----------
    public async Task AddToll(int id, string? name, decimal amount, int? driver)
    {
        var o = await Order(id); Mine(o, driver);
        AppError.If(o.Status is not (OrderStatus.AtPickup or OrderStatus.Delivering or OrderStatus.Returning), "Chỉ khai phí khi đang chạy đơn.");
        AppError.If(amount is <= 0 or > 5_000_000 || o.TollFees.Count >= 20, "Số tiền không hợp lệ.");
        o.TollFees.Add(new TollFee { Name = name.Need("tên khoản phí", 100), Amount = amount.Whole(), At = Clock.UtcNow });
        Say(o, $"Tài xế khai {name}: {amount.Vnd()}, chờ duyệt");
        TellOrder(o, $"Duyệt khoản {name.Cut(60)} {amount.Whole().Vnd()}", $"Tài xế vừa khai cho đơn {o.Code}. Mở đơn để đồng ý hoặc từ chối.", true);
    }
    public async Task DecideToll(int id, int feeId, bool yes, int? customer)
    {
        var o = await Order(id);
        if (customer is { } c && o.CustomerId != c) throw AppError.NotFound("Đơn");
        var f = o.TollFees.FirstOrDefault(x => x.Id == feeId) ?? throw AppError.NotFound("Khoản phí");
        AppError.If(f.Status != FeeStatus.Pending || !o.Open, "Khoản này đã được xử lý.");
        if (yes && o.PayBy == PayBy.Wallet)
        {
            var w = await CustomerAccount(AccountKind.Wallet, o.CustomerId);
            AppError.If(w.Free + o.Customer!.CreditLimit < f.Amount, "Ví không đủ tiền cho khoản này.");
            w.Held += f.Amount; o.Held += f.Amount;
        }
        f.Status = yes ? FeeStatus.Approved : FeeStatus.Rejected;
        if (yes) o.Tolls += f.Amount;
        Say(o, $"{(yes ? "Đồng ý" : "Từ chối")} {f.Name} {f.Amount.Vnd()}");
        if (o.Trip?.DriverId is { } d) TellDriver(d, NoticeKind.Trip, $"{(yes ? "Đã duyệt" : "Không duyệt")} {f.Name}", $"{f.Amount.Vnd()}, đơn {o.Code}.", o.TripId, o.Id);
    }

    // ---------- Hủy, đổi tài xế ----------
    /// <summary>Phí hủy nếu khách hủy lúc này.</summary>
    public async Task<decimal> CancelCost(Order o)
    {
        var s = await Set();
        return o.Status == OrderStatus.AtPickup || o.Status == OrderStatus.Assigned && o.AssignedAt < Clock.UtcNow.AddMinutes(-s.CancelFreeMinutes) ? Math.Min(s.CancelFee, o.Fare) : 0;
    }
    public async Task Cancel(int id, string? why, By by, bool charge = true)
    {
        var o = await Order(id);
        AppError.If(!o.Open, "Đơn đã đóng.");
        AppError.If(by == By.Customer && o.Status is OrderStatus.Delivering or OrderStatus.Returning, "Hàng đã được lấy. Hãy liên hệ tổng đài để dừng đơn.");
        AppError.If(o.Drops.Any(x => x.Status == StopStatus.Done), "Đơn đã giao một phần, không hủy được.");
        var cost = by == By.Customer && charge ? await CancelCost(o) : 0;
        (o.CancelFee, o.CancelBy, o.CancelReason, o.DoneAt) = (cost, by, why.Need("lý do hủy", 200), Clock.UtcNow);
        if (o.Held > 0) { (await CustomerAccount(AccountKind.Wallet, o.CustomerId)).Held -= o.Held; o.Held = 0; }
        if (o.VoucherId is { } vid) await db.Database.ExecuteSqlAsync($"UPDATE \"Vouchers\" SET \"Used\" = GREATEST(0, \"Used\" - 1) WHERE \"Id\" = {vid}");
        Move(o, OrderStatus.Cancelled, $"Hủy đơn: {o.CancelReason}{(cost > 0 ? $". Phí hủy {cost.Vnd()}" : "")}");
        if (by != By.Customer) TellOrder(o, $"Đơn {o.Code} đã hủy", o.CancelReason + ".", true);
        if (o.TripId is not { } tid) return;
        var t = await Trip(tid);
        if (t.DriverId is { } rider && t.Status == TripStatus.Active && by != By.Driver) TellDriver(rider, NoticeKind.Trip, $"Đơn {o.Code} đã hủy", $"{o.CancelReason}.{(cost > 0 ? " Bạn được bù phí hủy vào ví." : "")}", t.Id, o.Id);
        if (cost > 0 && t.DriverId is { } d)
        {
            var tax = await Tax(Clock.Today);
            (o.Vat, o.Pit) = ((cost * tax.Vat / 100).Whole(), (cost * tax.Pit / 100).Whole());
            o.DriverNet = cost - o.Vat - o.Pit;
            await Post(TxnKind.CancelFee, $"Phí hủy đơn {o.Code}", o, (await CustomerAccount(AccountKind.Wallet, o.CustomerId), $"Phí hủy đơn {o.Code}", -cost), (await DriverAccount(d), "Bù chuyến bị hủy", cost), (await DriverAccount(d), "Thuế khấu trừ", -o.Vat - o.Pit), (await Company(AccountKind.TaxVat), "Thuế GTGT", o.Vat), (await Company(AccountKind.TaxPit), "Thuế TNCN", o.Pit));
        }
        t.WeightKg = t.Orders.Where(x => x.Open).Sum(x => x.WeightKg);
        await Close(t);
    }
    /// <summary>Tài xế rời chuyến. Chưa lấy hàng thì tìm người khác ngay; đã lấy hàng thì chỉ điều phối viên đổi được người.</summary>
    public async Task Leave(int tripId, string? why, bool staff)
    {
        var t = await Trip(tripId);
        AppError.If(t.Status != TripStatus.Active || t.DriverId is null, "Chuyến không đang chạy.");
        AppError.If(!staff && t.Orders.Any(o => o.Status is OrderStatus.Delivering or OrderStatus.Returning || o.Status == OrderStatus.Completed), "Đã lấy hàng, không trả chuyến được. Hãy gọi điều phối.");
        why = why.Need("lý do", 200);
        var name = t.Driver!.FullName;
        if (staff) TellDriver(t.DriverId.Value, NoticeKind.Trip, $"Điều phối rút chuyến {t.Code}", why + ".", t.Id);
        var last = t.Offers.Where(x => x.DriverId == t.DriverId).MaxBy(x => x.Id);
        if (last is null) t.Offers.Add(new Offer { DriverId = t.DriverId!.Value, SentAt = Clock.UtcNow, ExpiresAt = Clock.UtcNow, AnsweredAt = Clock.UtcNow, Answer = Data.Answer.Declined });
        else last.Answer = Data.Answer.Declined;
        t.Status = TripStatus.Searching; // tiền giữ được trả lại khi chuyến không còn chạy
        await Rehold(t);
        (t.DriverId, t.Driver, t.How, t.AssignedAt, t.SearchAt, t.OpenAt, t.AlertAt) = (null, null, null, null, Clock.UtcNow, null, null);
        foreach (var o in t.Orders.Where(o => o.Open))
        {
            if (o.Status is OrderStatus.Assigned or OrderStatus.AtPickup)
            {
                (o.AssignedAt, o.ArrivedAt, o.Pickup.ArrivedAt, o.Pickup.Status) = (null, null, null, StopStatus.Pending);
                Move(o, OrderStatus.Searching, $"{name} trả chuyến: {why}. Đang tìm tài xế khác");
                TellOrder(o, "Đang tìm tài xế khác", $"Tài xế trước không chạy được đơn {o.Code}. Bạn không phải làm gì thêm.");
            }
            else Say(o, $"Đổi tài xế: {name} rời chuyến ({why})");
        }
        // Hàng đang trên xe thì không mời tự động.
        if (t.Orders.Any(o => o.Status is OrderStatus.Delivering or OrderStatus.Returning)) t.AlertAt = Clock.UtcNow;
    }
    public async Task Rate(Order o, int stars, string? review)
    {
        AppError.If(o.Status != OrderStatus.Completed || o.Stars is not null, "Đơn đã đánh giá hoặc chưa hoàn tất.");
        AppError.If(stars is < 1 or > 5, "Chọn từ 1 đến 5 sao.");
        (o.Stars, o.Review) = (stars, review.Cut(1000));
        var d = await db.Drivers.FirstAsync(x => x.Id == o.Trip!.DriverId);
        d.RatingSum += stars; d.RatingCount++;
    }
}
