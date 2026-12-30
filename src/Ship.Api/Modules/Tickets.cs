using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record StaffTicketReq(TicketKind Kind, string? Text, int OrderId);
/// <summary>FromDriver: tài xế chịu; còn lại công ty chịu.</summary>
public record RefundReq(decimal Amount, bool FromDriver, string? Reason);

/// <summary>Khiếu nại và bồi hoàn.</summary>
public static class Tickets
{
    private static Ticket New(TicketKind kind, Order? o, string text, By by, string who) => new() { Code = "KN" + Ops.Code(6), Kind = kind, OrderId = o?.Id, CustomerId = o?.CustomerId, DriverId = o?.Trip?.DriverId, At = Clock.UtcNow, Notes = [new() { At = Clock.UtcNow, By = by, Who = who, Text = text }] };
    private static async Task<object> One(ShipDb db, int id, bool staff)
    {
        var t = await db.Tickets.AsNoTracking().Include(x => x.Notes).Include(x => x.Order).Include(x => x.Customer).Include(x => x.Driver).Include(x => x.User).FirstAsync(x => x.Id == id);
        return new
        {
            t.Id, t.Code, t.Kind, t.Status, t.At, t.ClosedAt, t.OrderId, OrderCode = t.Order?.Code, t.Refund, Staff = t.User?.FullName, Customer = staff ? t.Customer?.Name : null, CustomerPhone = staff ? t.Customer?.Phone : null, CustomerId = staff ? t.CustomerId : null, Driver = staff ? t.Driver?.FullName : null, DriverPhone = staff ? t.Driver?.Phone : null, DriverId = staff ? t.DriverId : null,
            Notes = t.Notes.Where(n => staff || !n.Inside).OrderBy(n => n.Id).Select(n => new { n.Id, n.At, n.By, Who = staff || n.By != By.Staff ? n.Who : "Chăm sóc khách hàng", n.Text, n.Inside }), Files = await db.Files.Where(f => f.Owner == "ticket:" + id).Select(f => new { f.Id, f.Name }).ToListAsync()
        };
    }
    /// <summary>Báo cho người đã gửi khiếu nại.</summary>
    private static async Task Answer(Ops ops, Ticket t, string title, string text)
    {
        var who = await ops.Db.Set<TicketNote>().Where(n => n.TicketId == t.Id && n.By != By.Staff).OrderBy(n => n.Id).Select(n => (By?)n.By).FirstOrDefaultAsync();
        if (who == By.Driver && t.DriverId is { } d) ops.TellDriver(d, NoticeKind.Ticket, title, text, ticket: t.Id);
        else if (who == By.Customer && t.CustomerId is { } c) ops.TellCustomer(await ops.Db.Customers.FirstAsync(x => x.Id == c), NoticeKind.Ticket, title, text, true, ticket: t.Id);
    }
    /// <summary>Phần của khách và tài xế.</summary>
    public static void MapSelf(RouteGroupBuilder g)
    {
        static IQueryable<Ticket> Mine(ShipDb db, Me me) => me.DriverId is { } d ? db.Tickets.Where(t => t.DriverId == d && t.Notes.Any(n => n.By == By.Driver)) : db.Tickets.Where(t => t.CustomerId == me.CustomerId && t.Notes.Any(n => n.By == By.Customer));
        g.MapGet("/tickets", async (ShipDb db, Me me) => await Mine(db, me).OrderByDescending(t => t.Id).Take(50).Select(t => new { t.Id, t.Code, t.Kind, t.Status, t.At, t.Refund, OrderCode = t.Order!.Code, Last = t.Notes.Where(n => !n.Inside).OrderByDescending(n => n.Id).Select(n => n.Text).First() }).ToListAsync());
        g.MapGet("/tickets/{id:int}", async (int id, ShipDb db, Me me) => { if (!await Mine(db, me).AnyAsync(t => t.Id == id)) throw AppError.NotFound("Khiếu nại"); return await One(db, id, false); });
        g.MapPost("/tickets", (TicketReq r, Ops ops) => ops.Run(async () =>
        {
            var (db, me) = (ops.Db, ops.Me);
            Order? o = null;
            if (r.OrderId is { } oid) { o = await ops.Order(oid); if (me.DriverId is { } d ? o.Trip?.DriverId != d : o.CustomerId != me.CustomerId) throw AppError.NotFound("Đơn"); }
            AppError.If(await Mine(db, me).CountAsync(x => x.Status != TicketStatus.Closed) >= 10, "Bạn đang có 10 khiếu nại chưa xong. Hãy bổ sung vào khiếu nại cũ.");
            var t = New(r.Kind, o, r.Text.Need("nội dung", 2000), me.By, me.Name);
            if (me.DriverId is { } did) t.DriverId = did; else t.CustomerId = me.CustomerId;
            db.Tickets.Add(t);
            await db.SaveChangesAsync();
            return new { t.Id, t.Code };
        }));
        g.MapPost("/tickets/{id:int}/notes", (int id, TextReq r, Ops ops) => ops.Run(async () =>
        {
            var t = await Mine(ops.Db, ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khiếu nại");
            AppError.If(t.Status == TicketStatus.Closed && t.ClosedAt < Clock.UtcNow.AddDays(-7), "Khiếu nại đã đóng quá 7 ngày. Hãy tạo khiếu nại mới.");
            if (t.Status == TicketStatus.Closed) (t.Status, t.ClosedAt) = (TicketStatus.Open, null);
            ops.Db.Set<TicketNote>().Add(new() { TicketId = id, At = Clock.UtcNow, By = ops.Me.By, Who = ops.Me.Name, Text = r.Text.Need("nội dung", 2000) });
        }));
    }
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/tickets").Need("tickets.view");
        g.MapGet("/", async (ShipDb db, Me me, string? tab, string? q, int? page, int? size) =>
        {
            var text = q.Cut(60);
            return await db.Tickets.Mine(me).Where(t => tab == "closed" ? t.Status == TicketStatus.Closed : tab == "all" || t.Status != TicketStatus.Closed).Where(t => text == "" || t.Code.Contains(text.ToUpper()) || t.Order!.Code.Contains(text.ToUpper()) || t.Customer!.Phone.Contains(text) || EF.Functions.ILike(t.Customer.Name, "%" + text + "%")).OrderByDescending(t => t.Id)
                .Select(t => new { t.Id, t.Code, t.Kind, t.Status, t.At, t.Refund, OrderCode = t.Order!.Code, Customer = t.Customer!.Name, Driver = t.Driver!.FullName, Staff = t.User!.FullName, First = t.Notes.OrderBy(n => n.Id).Select(n => n.Text).First(), LastBy = t.Notes.OrderByDescending(n => n.Id).Select(n => n.By).First() }).Paged(page ?? 1, size);
        });
        g.MapGet("/{id:int}", async (int id, ShipDb db, Me me) => { await me.Ticket(db, id); return await One(db, id, true); });
        g.MapPost("/", (StaffTicketReq r, Ops ops) => ops.Run(async () => { await ops.Me.Order(ops.Db, r.OrderId); var t = New(r.Kind, await ops.Order(r.OrderId), r.Text.Need("nội dung", 2000), By.Staff, ops.Me.Name); (t.UserId, t.Status) = (ops.Me.Id, TicketStatus.Working); ops.Db.Tickets.Add(t); await ops.Db.SaveChangesAsync(); return new { t.Id }; })).Need("tickets.handle");
        g.MapPost("/{id:int}/notes", (int id, TextReq r, Ops ops) => ops.Run(async () =>
        {
            var t = await ops.Db.Tickets.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khiếu nại");
            if (t.Status == TicketStatus.Open) t.Status = TicketStatus.Working;
            t.UserId ??= ops.Me.Id;
            ops.Db.Set<TicketNote>().Add(new() { TicketId = id, At = Clock.UtcNow, By = By.Staff, Who = ops.Me.Name, Text = r.Text.Need("nội dung", 2000), Inside = r.Inside });
            if (!r.Inside) await Answer(ops, t, $"Trả lời khiếu nại {t.Code}", r.Text!);
        })).Need("tickets.handle");
        g.MapPost("/{id:int}/close", (int id, TextReq r, Ops ops) => ops.Run(async () =>
        {
            var t = await ops.Db.Tickets.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khiếu nại");
            AppError.If(t.Status == TicketStatus.Closed, "Khiếu nại đã đóng.");
            (t.Status, t.ClosedAt) = (TicketStatus.Closed, Clock.UtcNow);
            t.UserId ??= ops.Me.Id;
            ops.Db.Set<TicketNote>().Add(new() { TicketId = id, At = Clock.UtcNow, By = By.Staff, Who = ops.Me.Name, Text = r.Text.Need("kết quả xử lý", 2000) });
            await Answer(ops, t, $"Đã xử lý khiếu nại {t.Code}", r.Text!);
        })).Need("tickets.handle");
        // Nhân viên chăm sóc hoàn trong hạn mức; vượt mức cần quản lý vận hành.
        g.MapPost("/{id:int}/refund", (int id, RefundReq r, Ops ops) => ops.Run(async () =>
        {
            var t = await ops.Db.Tickets.Mine(ops.Me).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Khiếu nại");
            var limit = (await ops.Set()).SupportLimit;
            var amount = r.Amount.Whole();
            AppError.If(amount <= 0 || t.CustomerId is null, "Số tiền không hợp lệ.");
            if (!ops.Me.Can("tickets.refundAny")) AppError.If(!ops.Me.Can("tickets.refund") || t.Refund + amount > limit, $"Hạn mức hoàn của bạn là {limit.Vnd()} mỗi khiếu nại. Hãy nhờ quản lý vận hành.");
            AppError.If(amount > 50_000_000, "Mỗi lần hoàn tối đa 50.000.000 đ.");
            AppError.If(r.FromDriver && t.DriverId is null, "Khiếu nại này không gắn với tài xế nào.");
            var order = t.OrderId is { } oid ? await ops.Db.Orders.FirstAsync(o => o.Id == oid) : null;
            var why = r.Reason.Need("lý do", 200);
            var wallet = await ops.CustomerAccount(AccountKind.Wallet, t.CustomerId.Value);
            var from = r.FromDriver ? await ops.DriverAccount(t.DriverId!.Value) : await ops.Company(AccountKind.Adjust);
            await ops.Post(TxnKind.Adjust, $"{t.Code}: {why}", order, (wallet, "Bồi hoàn " + t.Code, amount), (from, r.FromDriver ? "Bồi thường " + t.Code : "Công ty bồi hoàn", -amount));
            t.Refund += amount;
            ops.TellCustomer(await ops.Db.Customers.FirstAsync(x => x.Id == t.CustomerId), NoticeKind.Money, $"Đã hoàn {amount.Vnd()} vào ví", $"{why}. Khiếu nại {t.Code}.", true, t.OrderId);
            if (r.FromDriver) ops.TellDriver(t.DriverId!.Value, NoticeKind.Money, $"Ví bị trừ {amount.Vnd()} để bồi thường", $"{why}. Khiếu nại {t.Code}.");
            ops.Db.Set<TicketNote>().Add(new() { TicketId = id, At = Clock.UtcNow, By = By.Staff, Who = ops.Me.Name, Text = $"Hoàn {amount.Vnd()} vào ví khách. Lý do: {why}" });
            ops.Log("Bồi hoàn", $"{t.Code}: {amount.Vnd()}, {(r.FromDriver ? "tài xế" : "công ty")} chịu");
        })).Need("tickets.refund", "tickets.refundAny");
    }
}
