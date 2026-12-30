using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record ProfileReq(string? Name, string? Email, string? Address, string? TaxCode, string? InvoiceName, string? BankBin, string? BankAccount, string? BankHolder);
public record PlaceReq(string? Label, string? Address, string? Detail, double Lat, double Lng, string? Name, string? Phone);
public record AmountReq(decimal Amount);
public record ReasonReq(string? Reason);
public record BulkReq(List<OrderReq> Orders);
public record TicketReq(TicketKind Kind, string? Text, int? OrderId);
public record TextReq(string? Text, bool Inside = false);
public record HookReq(string? Url);

/// <summary>Phần của khách và shop, trên web và app.</summary>
public static class CustomerApi
{
    private static async Task<Order> Mine(Ops ops, int id)
    {
        if (!await ops.Db.Orders.AnyAsync(o => o.Id == id && o.CustomerId == ops.Me.CustomerId)) throw AppError.NotFound("Đơn");
        return await ops.Order(id);
    }
    /// <summary>Đặt đơn: hỏi đường trước khi giữ khóa khu vực, để một lần gọi bản đồ chậm không chặn người khác.</summary>
    public static async Task<Order> Place(Ops ops, int customer, OrderReq r, Source source)
    {
        AppError.If(r.Stops is not { Count: >= 2 and <= 41 }, "Đơn cần một điểm lấy và ít nhất một điểm giao.");
        var points = r.Stops.Select(s => new Pt(s.Lat, s.Lng)).ToList();
        var region = await ops.RegionOf(points[0]);
        // Nhân viên giới hạn khu vực chỉ đặt hộ đơn lấy hàng trong khu vực của mình.
        ops.Me.Need(region.Id);
        await ops.Map.Route(points);
        return await ops.Run(region.Id, () => ops.Place(customer, r, source));
    }
    public static async Task<object> WalletOf(Ops ops, int customer, int? page)
    {
        var db = ops.Db;
        var list = await db.Accounts.AsNoTracking().Where(a => a.CustomerId == customer).ToListAsync();
        var (w, c) = (list.First(a => a.Kind == AccountKind.Wallet), list.First(a => a.Kind == AccountKind.Cod));
        return new
        {
            wallet = new { w.Id, w.Balance, w.Held, w.Free }, cod = new { c.Id, c.Balance, c.Held, c.Free },
            // Tiền thu hộ của các đơn đang chạy, tài xế chưa giao.
            codComing = await db.Stops.Where(s => s.Cod > 0 && (s.Status == StopStatus.Pending || s.Status == StopStatus.Arrived) && db.Orders.Any(o => o.Id == s.OrderId && o.CustomerId == customer && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.Completed)).SumAsync(s => s.Cod),
            requests = await db.Cash.Where(r => r.Account!.CustomerId == customer).OrderByDescending(r => r.Id).Take(20).Select(r => new { r.Id, r.Code, r.Kind, r.Status, r.Amount, r.At, r.DoneAt, r.Note, r.BankRef }).ToListAsync(),
            entries = await Entries(db, db.Entries.Where(e => e.Account!.CustomerId == customer)).Paged(page ?? 1, 30)
        };
    }
    public static IQueryable<object> Entries(ShipDb db, IQueryable<Entry> q) => q.OrderByDescending(e => e.Id).Select(e => new { e.Id, e.Txn!.At, e.Txn.Kind, e.Txn.Memo, e.Txn.OrderCode, e.Txn.OrderId, e.Label, e.Amount, e.After, Account = e.Account!.Kind });
    public static async Task<object> TopUpInfo(Ops ops, bool payhub, CashRequest c)
    {
        await ops.Db.SaveChangesAsync();
        var s = await ops.Set();
        return new { payhub, c.Id, c.Code, c.Amount, c.At, c.Status, s.BankBin, s.BankAccount, s.BankHolder, qr = s.BankBin == "" || s.BankAccount == "" ? null : VietQr.Payload(s.BankBin, s.BankAccount, c.Amount, c.Code) };
    }

    public static void Map(RouteGroupBuilder g)
    {
        Auth.MapSelf(g);
        g.MapGet("/profile", async (ShipDb db, Me me, Ops ops) =>
        {
            var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == me.CustomerId);
            var w = await db.Accounts.AsNoTracking().Where(a => a.CustomerId == c.Id).ToListAsync();
            return new { profile = c, wallet = w.First(a => a.Kind == AccountKind.Wallet).Free, cod = w.First(a => a.Kind == AccountKind.Cod).Free, open = await db.Orders.CountAsync(o => o.CustomerId == c.Id && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled), unread = await Notices.Unread(db, null, c.Id) };
        });
        g.MapPut("/quiet", async (QuietReq r, ShipDb db, Me me) => { await db.Customers.Where(c => c.Id == me.CustomerId).ExecuteUpdateAsync(u => u.SetProperty(c => c.QuietPush, r.Quiet)); });
        g.MapPut("/profile", (ProfileReq r, Ops ops) => ops.Run(async () =>
        {
            var c = await ops.Db.Customers.FirstAsync(x => x.Id == ops.Me.CustomerId);
            (c.Name, c.Email, c.Address, c.TaxCode, c.InvoiceName) = (r.Name.Need("tên", 100), r.Email.Mail(), r.Address.Cut(300), r.TaxCode.Cut(20), r.InvoiceName.Cut(200));
            (c.BankBin, c.BankAccount, c.BankHolder) = (r.BankBin.Bin(), r.BankAccount.Cut(30), r.BankHolder.Cut(100).ToUpperInvariant());
        }));
        g.MapGet("/vouchers", async (ShipDb db) => await db.Vouchers.Where(v => v.IsActive && v.IsPublic && v.From <= Clock.Today && v.To >= Clock.Today && (v.MaxUses == 0 || v.Used < v.MaxUses)).OrderBy(v => v.To).Select(v => new { v.Id, v.Code, v.Name, v.To, v.MinFare, v.Service }).ToListAsync());

        // ---------- Sổ địa chỉ ----------
        g.MapGet("/places", async (ShipDb db, Me me) => await db.Places.Where(p => p.CustomerId == me.CustomerId).OrderBy(p => p.Label).ToListAsync());
        g.MapPost("/places", (PlaceReq r, Ops ops) => ops.Run(async () =>
        {
            AppError.If(!Geo.InVietnam(r.Lat, r.Lng), "Chọn vị trí trên bản đồ.");
            AppError.If(await ops.Db.Places.CountAsync(p => p.CustomerId == ops.Me.CustomerId) >= 200, "Sổ địa chỉ tối đa 200 dòng.");
            ops.Db.Places.Add(new Place { CustomerId = ops.Me.CustomerId!.Value, Label = r.Label.Need("tên gợi nhớ", 60), Address = r.Address.Need("địa chỉ", 300), Detail = r.Detail.Cut(200), Lat = r.Lat, Lng = r.Lng, Name = r.Name.Cut(100), Phone = r.Phone.Phone(false) });
        }));
        g.MapDelete("/places/{id:int}", async (int id, ShipDb db, Me me) => { await db.Places.Where(p => p.Id == id && p.CustomerId == me.CustomerId).ExecuteDeleteAsync(); });

        // ---------- Đơn ----------
        g.MapPost("/quote", (QuoteReq r, Ops ops) => PublicApi.Ask(ops, r, ops.Me.CustomerId));
        g.MapGet("/orders", async (ShipDb db, Me me, string? tab, string? q, int? page, int? size) => await Views.Rows(db, Views.Filter(db.Orders.AsNoTracking().Where(o => o.CustomerId == me.CustomerId), tab, q).OrderByDescending(o => o.Id)).Paged(page ?? 1, size));
        g.MapPost("/orders", async (OrderReq r, Ops ops, HttpContext http) => { var o = await Place(ops, ops.Me.CustomerId!.Value, r, http.Request.Headers["X-App"].Count > 0 ? Source.App : Source.Web); return new { o.Id, o.Code }; });
        // Nhập nhiều đơn: dòng nào lỗi báo dòng đó, các dòng khác vẫn vào.
        g.MapPost("/orders/bulk", async (BulkReq r, Ops ops, IServiceScopeFactory scopes) =>
        {
            AppError.If(r.Orders is not { Count: >= 1 and <= 200 }, "Mỗi lần nhập từ 1 đến 200 đơn.");
            var result = new List<object>();
            foreach (var (o, i) in r.Orders.Select((x, i) => (x, i)))
            {
                using var s = scopes.CreateScope();
                s.ServiceProvider.GetRequiredService<Me>().CustomerId = ops.Me.CustomerId;
                s.ServiceProvider.GetRequiredService<Me>().Shown = ops.Me.Shown;
                try { var made = await Place(s.ServiceProvider.GetRequiredService<Ops>(), ops.Me.CustomerId!.Value, o, Source.Web); result.Add(new { row = i, code = made.Code, id = made.Id, total = made.Due, error = (string?)null }); }
                catch (AppError e) { result.Add(new { row = i, code = (string?)null, id = 0, total = 0m, error = e.Message }); }
            }
            return result;
        });
        g.MapGet("/orders/{id:int}", async (int id, Ops ops) => { var o = await Mine(ops, id); return new { order = await Views.Order(ops, o, Eye.Customer), photos = await Views.Photos(ops.Db, o), events = await Views.Events(ops.Db, id) }; });
        g.MapPost("/orders/{id:int}/cancel", async (int id, ReasonReq r, Ops ops) => { var o = await Mine(ops, id); await ops.Run(o.RegionId, () => ops.Cancel(id, r.Reason, By.Customer)); });
        g.MapPost("/orders/{id:int}/rate", async (int id, RateReq r, Ops ops) => { var o = await Mine(ops, id); await ops.Run(o.RegionId, () => ops.Rate(o, r.Stars, r.Review)); });
        g.MapPost("/orders/{id:int}/tolls/{fee:int}", async (int id, int fee, bool yes, Ops ops) => { var o = await Mine(ops, id); await ops.Run(o.RegionId, () => ops.DecideToll(id, fee, yes, ops.Me.CustomerId)); });

        // ---------- Ví ----------
        g.MapGet("/wallet", (Ops ops, int? page) => WalletOf(ops, ops.Me.CustomerId!.Value, page));
        g.MapPost("/wallet/topup", (AmountReq r, Ops ops, PayHubGate gate) => ops.Run(async () => await TopUpInfo(ops, gate.On, await ops.TopUp(await ops.CustomerAccount(AccountKind.Wallet, ops.Me.CustomerId!.Value), r.Amount))));
        g.MapPost("/wallet/topup/{id:int}/payhub", (int id, Ops ops, PayHubGate gate) => PayHubLink.Start(ops, gate, id, "/vi"));
        g.MapPost("/wallet/withdraw", (AmountReq r, Ops ops, bool? cod) => ops.Run(async () =>
        {
            var c = await ops.Db.Customers.FirstAsync(x => x.Id == ops.Me.CustomerId);
            await ops.Withdraw(await ops.CustomerAccount(cod == true ? AccountKind.Cod : AccountKind.Wallet, c.Id), r.Amount, c.BankBin, c.BankAccount, c.BankHolder);
        }));

        // ---------- Kết nối phần mềm bán hàng ----------
        g.MapPost("/api-key", (Ops ops) => ops.Run(async () =>
        {
            var c = await ops.Db.Customers.FirstAsync(x => x.Id == ops.Me.CustomerId);
            AppError.If(c.Kind == CustomerKind.Person, "Khóa kết nối dành cho shop và doanh nghiệp.");
            var key = "ship_" + RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 40);
            (c.ApiKeyHash, c.ApiKeyHint) = (Passwords.Hash(key), key[..9] + "…" + key[^4..]);
            return new { key };
        }));
        g.MapPut("/webhook", (HookReq r, Ops ops) => ops.Run(async () =>
        {
            var c = await ops.Db.Customers.FirstAsync(x => x.Id == ops.Me.CustomerId);
            var url = r.Url.Cut(300);
            AppError.If(url != "" && !(Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https"), "Địa chỉ nhận tin cần bắt đầu bằng https://");
            c.WebhookUrl = url;
            if (url != "") c.WebhookSecret = RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyz23456789", 32);
            return new { secret = url == "" ? null : c.WebhookSecret };
        }));
        Tickets.MapSelf(g);
        Notices.MapSelf(g);
        Files.Map(g);
    }

    /// <summary>API cho phần mềm bán hàng, xác thực bằng khóa của shop.</summary>
    public static void MapOpen(RouteGroupBuilder g)
    {
        g.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var ip = "api:" + http.Connection.RemoteIpAddress;
            Attempts.Check(ip);
            var key = http.Request.Headers["X-Api-Key"].ToString();
            var hash = Passwords.Hash(key);
            var c = key.Length < 20 ? null : await http.RequestServices.GetRequiredService<ShipDb>().Customers.AsNoTracking().FirstOrDefaultAsync(x => x.ApiKeyHash == hash && x.IsActive);
            if (c is null) { Attempts.Fail(ip); throw new AppError("Khóa kết nối không đúng.", 401); }
            (var me, _) = (http.RequestServices.GetRequiredService<Me>(), 0);
            (me.CustomerId, me.Shown) = (c.Id, c.Name);
            return await next(ctx);
        });
        g.MapPost("/quote", (QuoteReq r, Ops ops) => PublicApi.Ask(ops, r, ops.Me.CustomerId));
        g.MapPost("/orders", async (OrderReq r, Ops ops) => { var o = await Place(ops, ops.Me.CustomerId!.Value, r, Source.Api); return new { o.Code, total = o.Due, track = $"/t/{o.Code}?k={o.Secret:N}", stops = o.Drops.Select(s => new { s.Seq, s.Ref, track = $"/t/{o.Code}?k={s.Key}" }) }; });
        g.MapGet("/orders/{code}", async (string code, Ops ops) =>
        {
            var id = await ops.Db.Orders.Where(o => o.Code == code && o.CustomerId == ops.Me.CustomerId).Select(o => (int?)o.Id).FirstOrDefaultAsync() ?? throw AppError.NotFound("Đơn");
            return await Views.Order(ops, await ops.Order(id), Eye.Customer);
        });
        g.MapPost("/orders/{code}/cancel", async (string code, ReasonReq r, Ops ops) =>
        {
            var o = await ops.Db.Orders.Where(o => o.Code == code && o.CustomerId == ops.Me.CustomerId).Select(o => new { o.Id, o.RegionId }).FirstOrDefaultAsync() ?? throw AppError.NotFound("Đơn");
            await ops.Run(o.RegionId, () => ops.Cancel(o.Id, r.Reason, By.Customer));
        });
    }
}
