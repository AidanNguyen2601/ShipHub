using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record CashDone(string? BankRef);
public record CashDoneMany(List<int> Ids, string? BankRef);
public record WalletAdjust(int? DriverId, int? CustomerId, decimal Amount, string? Reason);
public record MoveReq(decimal Amount, string? Note);
public record TaxPaid(decimal Vat, decimal Pit, string? Note);

/// <summary>Kế toán: xác nhận nạp rút, trả tiền thu hộ, thuế khấu trừ, đối soát sổ.</summary>
public static class Money
{
    private static async Task<Dictionary<AccountKind, decimal>> Sums(ShipDb db, DateTimeOffset? until = null) => await db.Entries.Where(e => until == null || e.Txn!.At < until).GroupBy(e => e.Account!.Kind).Select(g => new { g.Key, S = g.Sum(e => e.Amount) }).ToDictionaryAsync(x => x.Key, x => x.S);
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/money").Need("money.view").WholeCompany();
        g.MapGet("/overview", async (ShipDb db) =>
        {
            var s = await Sums(db);
            decimal S(AccountKind k) => s.GetValueOrDefault(k);
            var wrong = await db.Accounts.Where(a => a.DriverId != null || a.CustomerId != null).Where(a => a.Balance != (db.Entries.Where(e => e.AccountId == a.Id).Sum(e => (decimal?)e.Amount) ?? 0)).CountAsync();
            var waiting = await db.Cash.Where(c => c.Status == CashStatus.Waiting).GroupBy(c => c.Kind).Select(x => new { x.Key, N = x.Count(), Total = x.Sum(c => c.Amount) }).ToListAsync();
            return new
            {
                bank = -S(AccountKind.Bank), bankCod = -S(AccountKind.BankCod), drivers = S(AccountKind.Driver), wallets = S(AccountKind.Wallet), cod = S(AccountKind.Cod), taxVat = S(AccountKind.TaxVat), taxPit = S(AccountKind.TaxPit), commission = S(AccountKind.Commission), promo = -S(AccountKind.Promo), adjust = -S(AccountKind.Adjust),
                // Tiền thu hộ phải trả shop so với tiền đang nằm ở tài khoản riêng.
                codGap = S(AccountKind.Cod) + S(AccountKind.BankCod), balance = s.Values.Sum(), wrong, waiting,
                debts = await db.Accounts.Where(a => a.Balance < 0 && (a.Kind == AccountKind.Wallet || a.Kind == AccountKind.Driver)).GroupBy(a => a.Kind).Select(x => new { x.Key, N = x.Count(), Total = -x.Sum(a => a.Balance) }).ToListAsync(),
                noBank = await db.Accounts.CountAsync(a => a.Kind == AccountKind.Cod && a.Balance > 0 && a.Customer!.BankAccount == "")
            };
        });
        g.MapGet("/requests", async (ShipDb db, CashKind? kind, CashStatus? status, string? q, int? page, int? size) =>
        {
            var text = q.Cut(60).ToUpperInvariant();
            return await db.Cash.Where(c => (kind == null || c.Kind == kind) && (status == null || c.Status == status) && (text == "" || c.Code.Contains(text) || c.BankRef.Contains(text) || c.Account!.Driver!.Phone.Contains(text) || c.Account.Customer!.Phone.Contains(text))).OrderByDescending(c => c.Id).Select(c => new { c.Id, c.Code, c.Kind, c.Status, c.Amount, c.BankBin, c.BankAccount, c.BankHolder, c.BankRef, c.Note, c.At, c.DoneAt, Who = c.Account!.DriverId != null ? c.Account.Driver!.FullName : c.Account.Customer!.Name, Phone = c.Account.DriverId != null ? c.Account.Driver!.Phone : c.Account.Customer!.Phone, IsDriver = c.Account.DriverId != null }).Paged(page ?? 1, size);
        });
        g.MapPost("/requests/{id:int}/done", (int id, CashDone r, Ops ops) => ops.Run(() => ops.DoneCash(id, r.BankRef))).Need("money.cash");
        // Chuyển khoản theo lô: một mã giao dịch chung, đánh số từng dòng.
        g.MapPost("/requests/done", (CashDoneMany r, Ops ops) => ops.Run(async () => { AppError.If(r.Ids is not { Count: > 0 and <= 500 }, "Chọn từ 1 đến 500 lệnh."); var code = r.BankRef.Need("mã lô chuyển khoản", 50); foreach (var (id, i) in r.Ids.Distinct().Order().Select((x, i) => (x, i))) await ops.DoneCash(id, r.Ids.Count == 1 ? code : $"{code}/{i + 1}"); })).Need("money.cash");
        g.MapPost("/requests/{id:int}/refuse", (int id, ReasonReq r, Ops ops) => ops.Run(() => ops.RefuseCash(id, r.Reason))).Need("money.cash");
        g.MapPost("/cod-batch", (AmountReq r, Ops ops) => ops.Run(async () => { var (made, noBank, total) = await ops.CodBatch(r.Amount); return new { made, noBank, total }; })).Need("money.cash");
        g.MapGet("/cod", async (ShipDb db, int? page, int? size) => await db.Accounts.Where(a => a.Kind == AccountKind.Cod && a.Balance > 0).OrderByDescending(a => a.Balance).Select(a => new { a.Id, a.CustomerId, a.Customer!.Name, a.Customer.Phone, a.Balance, a.Held, HasBank = a.Customer.BankAccount != "", Oldest = db.Entries.Where(e => e.AccountId == a.Id && e.Amount > 0 && (db.Cash.Where(c => c.AccountId == a.Id && c.Status == CashStatus.Done).Max(c => c.DoneAt) == null || e.Txn!.At > db.Cash.Where(c => c.AccountId == a.Id && c.Status == CashStatus.Done).Max(c => c.DoneAt))).Min(e => (DateTimeOffset?)e.Txn!.At) }).Paged(page ?? 1, size));
        g.MapPost("/adjust", (WalletAdjust r, Ops ops) => ops.Run(async () =>
        {
            AppError.If((r.DriverId is null) == (r.CustomerId is null), "Chọn một tài xế hoặc một khách.");
            AppError.If(r.Amount == 0 || Math.Abs(r.Amount) > 100_000_000, "Số tiền không hợp lệ.");
            var why = r.Reason.Need("lý do", 200);
            var a = r.DriverId is { } d ? await ops.DriverAccount(d) : await ops.CustomerAccount(AccountKind.Wallet, r.CustomerId!.Value);
            await ops.Post(TxnKind.Adjust, why, null, (a, r.Amount > 0 ? "Cộng: " + why : "Trừ: " + why, r.Amount.Whole()), (await ops.Company(AccountKind.Adjust), why, -r.Amount.Whole()));
            ops.Log("Điều chỉnh ví", $"{(r.DriverId is null ? "khách" : "tài xế")} #{r.DriverId ?? r.CustomerId}: {r.Amount.Vnd()}. {why}");
        })).Need("money.adjust");
        g.MapPost("/cod-fund", (MoveReq r, Ops ops) => ops.Run(async () =>
        {
            var v = r.Amount.Whole();
            AppError.If(v == 0 || Math.Abs(v) > 100_000_000_000, "Số tiền không hợp lệ.");
            await ops.Post(TxnKind.Transfer, $"Chuyển quỹ thu hộ. {r.Note}".Trim(), null, (await ops.Company(AccountKind.Bank), v > 0 ? "Chuyển sang tài khoản thu hộ" : "Nhận lại từ tài khoản thu hộ", v), (await ops.Company(AccountKind.BankCod), "Tài khoản thu hộ", -v));
            ops.Log("Chuyển quỹ thu hộ", v.Vnd());
        })).Need("money.cash");
        g.MapPost("/reverse/{id:long}", (long id, ReasonReq r, Ops ops) => ops.Run(() => ops.Reverse(id, r.Reason))).Need("money.adjust");
        g.MapGet("/ledger", async (ShipDb db, AccountKind? kind, DateOnly? from, DateOnly? to, string? q, int? page, int? size) =>
        {
            var x = db.Txns.AsNoTracking().AsQueryable();
            if (kind is { } k) x = x.Where(t => t.Entries.Any(e => e.Account!.Kind == k));
            if (from is { } f) { var a = f.Start(); x = x.Where(t => t.At >= a); }
            if (to is { } u) { var b = u.AddDays(1).Start(); x = x.Where(t => t.At < b); }
            if (q.Cut(60) is { Length: > 0 } text) x = x.Where(t => EF.Functions.ILike(t.Memo, "%" + text + "%") || t.OrderCode == text.ToUpper());
            return await x.OrderByDescending(t => t.Id).Select(t => new { t.Id, t.At, t.Kind, t.Memo, t.OrderId, t.OrderCode, t.ReverseOf, Reversed = db.Txns.Any(r => r.ReverseOf == t.Id), Staff = db.Users.Where(s => s.Id == t.UserId).Select(s => s.FullName).FirstOrDefault(), Entries = t.Entries.OrderBy(e => e.Id).Select(e => new { e.Id, Account = e.Account!.Kind, Who = e.Account.DriverId != null ? e.Account.Driver!.FullName : e.Account.Customer!.Name, e.Label, e.Amount, e.After }).ToList() }).Paged(page ?? 1, size);
        });
        // Bảng kê thuế khấu trừ theo tài xế, tính trên bút toán đã ghi trong tháng.
        g.MapGet("/tax", async (ShipDb db, DateOnly month) =>
        {
            var m = new DateOnly(month.Year, month.Month, 1);
            var (a, b) = (m.Start(), m.AddMonths(1).Start());
            var rows = await db.Orders.Where(o => o.DoneAt >= a && o.DoneAt < b && (o.Status == OrderStatus.Completed || o.CancelFee > 0) && o.Trip!.DriverId != null).GroupBy(o => o.Trip!.DriverId).Select(x => new { Id = x.Key!.Value, Orders = x.Count(), Gross = x.Sum(o => o.Status == OrderStatus.Completed ? o.Fare + o.ReturnFee : o.CancelFee), Vat = x.Sum(o => o.Vat), Pit = x.Sum(o => o.Pit) }).ToListAsync();
            var ids = rows.Select(r => r.Id).ToList();
            var names = await db.Drivers.Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.FullName, d.Phone, d.CitizenId, d.TaxCode }).ToDictionaryAsync(d => d.Id);
            var paid = await db.Entries.Where(e => e.Txn!.Kind == TxnKind.TaxPaid && e.Txn.At >= a && e.Txn.At < b.AddMonths(1) && (e.Account!.Kind == AccountKind.TaxVat || e.Account.Kind == AccountKind.TaxPit)).SumAsync(e => -e.Amount);
            var posted = await db.Entries.Where(e => e.Txn!.At >= a && e.Txn.At < b && e.Amount > 0 && (e.Account!.Kind == AccountKind.TaxVat || e.Account.Kind == AccountKind.TaxPit)).SumAsync(e => e.Amount);
            var s = await Sums(db);
            return new { rows = rows.Select(r => new { r.Id, names[r.Id].FullName, names[r.Id].Phone, names[r.Id].CitizenId, names[r.Id].TaxCode, r.Orders, r.Gross, r.Vat, r.Pit, Total = r.Vat + r.Pit }).OrderByDescending(r => r.Gross), posted, paid, owedVat = s.GetValueOrDefault(AccountKind.TaxVat), owedPit = s.GetValueOrDefault(AccountKind.TaxPit) };
        });
        g.MapPost("/tax/paid", (TaxPaid r, Ops ops) => ops.Run(async () =>
        {
            AppError.If(r.Vat < 0 || r.Pit < 0 || r.Vat + r.Pit <= 0, "Số tiền không hợp lệ.");
            var s = await Sums(ops.Db);
            AppError.If(r.Vat > s.GetValueOrDefault(AccountKind.TaxVat) || r.Pit > s.GetValueOrDefault(AccountKind.TaxPit), "Số nộp lớn hơn số đang giữ.");
            await ops.Post(TxnKind.TaxPaid, $"Nộp thuế thay tài xế. {r.Note}".Trim(), null, (await ops.Company(AccountKind.TaxVat), "Nộp thuế GTGT", -r.Vat), (await ops.Company(AccountKind.TaxPit), "Nộp thuế TNCN", -r.Pit), (await ops.Company(AccountKind.Bank), "Chuyển khoản nộp thuế", r.Vat + r.Pit));
            ops.Log("Nộp thuế thay tài xế", (r.Vat + r.Pit).Vnd());
        })).Need("money.tax");
        // Bảng kê cước theo khách để lập hóa đơn ở phần mềm hóa đơn điện tử.
        g.MapGet("/invoices", async (ShipDb db, Ops ops, DateOnly from, DateOnly to) =>
        {
            var (a, b) = (from.Start(), to.AddDays(1).Start());
            return await db.Orders.Where(o => o.Status == OrderStatus.Completed && o.DoneAt >= a && o.DoneAt < b).OrderBy(o => o.DoneAt).Select(o => new { o.Id, o.Code, At = o.DoneAt, Customer = o.Customer!.InvoiceName != "" ? o.Customer.InvoiceName : o.Customer.Name, o.Customer.TaxCode, o.Customer.Email, o.Customer.Address, Vehicle = o.VehicleType!.Name, Km = o.DistanceM / 1000m, Fare = o.Fare + o.ReturnFee, o.Discount, o.Tolls, Total = o.Fare + o.ReturnFee - o.Discount + o.Tolls, o.Commission, o.PayBy }).Take(20000).ToListAsync();
        });
    }
}
