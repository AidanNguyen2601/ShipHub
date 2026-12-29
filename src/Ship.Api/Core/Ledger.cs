using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Sổ ví: mỗi giao dịch có tổng bằng 0, không sửa, không xóa. Số dư chỉ đổi khi giữ khóa dòng của ví.</summary>
public partial class Ops
{
    private static readonly AccountKind[] Personal = [AccountKind.Driver, AccountKind.Wallet, AccountKind.Cod];

    public async Task<Account> DriverAccount(int id) => await Lock(await db.Accounts.FirstAsync(a => a.Kind == AccountKind.Driver && a.DriverId == id));
    public async Task<Account> CustomerAccount(AccountKind kind, int id) => await Lock(await db.Accounts.FirstAsync(a => a.Kind == kind && a.CustomerId == id));
    public async Task<Account> Company(AccountKind kind) => db.Accounts.Local.FirstOrDefault(a => a.Kind == kind && a.DriverId == null && a.CustomerId == null) ?? await db.Accounts.FirstAsync(a => a.Kind == kind && a.DriverId == null && a.CustomerId == null);
    public async Task<Account> Lock(Account a)
    {
        if (!_locked.Add(a.Id)) return a;
        AppError.If(db.Database.CurrentTransaction is null, "Thao tác ví cần chạy trong một giao dịch.");
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM \"Accounts\" WHERE \"Id\" = {a.Id} FOR UPDATE");
        await db.Entry(a).ReloadAsync();
        return a;
    }
    /// <summary>Tạo ví cho tài xế hoặc khách mới. Gọi khi bản ghi đã có số.</summary>
    public void OpenAccounts(Driver? d, Customer? c)
    {
        if (d is not null) db.Accounts.Add(new Account { Kind = AccountKind.Driver, DriverId = d.Id });
        if (c is not null) db.Accounts.AddRange(new Account { Kind = AccountKind.Wallet, CustomerId = c.Id }, new Account { Kind = AccountKind.Cod, CustomerId = c.Id });
    }

    /// <summary>Ghi một giao dịch. Dòng có số tiền 0 được bỏ qua.</summary>
    public async Task<Txn?> Post(TxnKind kind, string memo, Order? order, params (Account A, string Label, decimal Amount)[] rows)
    {
        var real = rows.Where(r => r.Amount != 0).ToList();
        if (real.Count == 0) return null;
        if (real.Sum(r => r.Amount) != 0) throw new InvalidOperationException($"Bút toán lệch: {memo} {real.Sum(r => r.Amount)}");
        var t = new Txn { At = Clock.UtcNow, Kind = kind, Memo = memo.Cut(300), OrderId = order?.Id, OrderCode = order?.Code ?? "", UserId = me.Id };
        foreach (var (a, label, amount) in real)
        {
            if (Personal.Contains(a.Kind)) { await Lock(a); a.Balance += amount; }
            t.Entries.Add(new Entry { AccountId = a.Id, Label = label.Cut(100), Amount = amount, After = Personal.Contains(a.Kind) ? a.Balance : 0 });
        }
        db.Txns.Add(t);
        return t;
    }

    // ---------- Nạp, rút, trả tiền thu hộ ----------
    public async Task<CashRequest> TopUp(Account a, decimal amount)
    {
        AppError.If(amount is < 10_000 or > 100_000_000, "Mỗi lần nạp từ 10.000 đ đến 100.000.000 đ.");
        AppError.If(await db.Cash.CountAsync(c => c.AccountId == a.Id && c.Kind == CashKind.TopUp && c.Status == CashStatus.Waiting) >= 5, "Bạn đang có 5 lệnh nạp chờ xác nhận.");
        return db.Cash.Add(new CashRequest { Code = "NAP" + Code(6), Kind = CashKind.TopUp, AccountId = a.Id, Amount = amount.Whole(), At = Clock.UtcNow }).Entity;
    }
    /// <summary>Rút tiền từ ví: giữ tiền ngay, kế toán chuyển khoản rồi mới trừ sổ.</summary>
    public async Task<CashRequest> Withdraw(Account a, decimal amount, string bin, string account, string holder)
    {
        await Lock(a);
        var s = await Set();
        amount = amount.Whole();
        AppError.If(bin == "" || account == "" || holder == "", "Hãy điền tài khoản ngân hàng nhận tiền trước.");
        AppError.If(amount < s.MinWithdraw && a.Kind != AccountKind.Cod || amount <= 0, $"Rút tối thiểu {s.MinWithdraw.Vnd()}.");
        AppError.If(a.Free < amount, $"Số dư rút được là {Math.Max(0, a.Free).Vnd()}.");
        a.Held += amount;
        return db.Cash.Add(new CashRequest { Code = (a.Kind == AccountKind.Cod ? "COD" : "RUT") + Code(6), Kind = a.Kind == AccountKind.Cod ? CashKind.CodPayout : CashKind.Withdraw, AccountId = a.Id, Amount = amount, BankBin = bin, BankAccount = account, BankHolder = holder, At = Clock.UtcNow }).Entity;
    }
    public async Task DoneCash(int id, string? bankRef)
    {
        var c = await db.Cash.Include(x => x.Account).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Lệnh tiền");
        await Lock(c.Account!);
        await db.Entry(c).ReloadAsync();
        AppError.If(c.Status != CashStatus.Waiting, "Lệnh này đã được xử lý.");
        c.BankRef = bankRef.Need("mã giao dịch ngân hàng", 60);
        (c.Status, c.DoneAt, c.UserId) = (CashStatus.Done, Clock.UtcNow, me.Id);
        var bank = await Company(c.Kind == CashKind.CodPayout ? AccountKind.BankCod : AccountKind.Bank);
        if (c.Kind == CashKind.TopUp) await Post(TxnKind.TopUp, $"Nạp ví {c.Code}", null, (c.Account!, "Nạp tiền", c.Amount), (bank, "Nhận chuyển khoản", -c.Amount));
        else
        {
            c.Account!.Held -= c.Amount;
            await Post(c.Kind == CashKind.CodPayout ? TxnKind.CodPayout : TxnKind.Withdraw, $"{(c.Kind == CashKind.CodPayout ? "Trả tiền thu hộ" : "Rút ví")} {c.Code}", null, (c.Account, c.Kind == CashKind.CodPayout ? "Đã trả về ngân hàng" : "Rút tiền", -c.Amount), (bank, "Chuyển khoản đi", c.Amount));
        }
        await TellOwner(c.Account!, c.Kind switch { CashKind.TopUp => $"Đã nạp {c.Amount.Vnd()} vào ví", CashKind.CodPayout => $"Đã chuyển {c.Amount.Vnd()} tiền thu hộ", _ => $"Đã chuyển {c.Amount.Vnd()} tiền rút ví" }, c.Kind == CashKind.TopUp ? $"Lệnh {c.Code}." : $"Về tài khoản ngân hàng của bạn. Mã giao dịch {c.BankRef}.");
        Log("Xác nhận tiền", $"{c.Code}: {c.Amount.Vnd()}, mã {c.BankRef}");
    }
    public async Task RefuseCash(int id, string? why)
    {
        var c = await db.Cash.Include(x => x.Account).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Lệnh tiền");
        await Lock(c.Account!);
        await db.Entry(c).ReloadAsync();
        AppError.If(c.Status != CashStatus.Waiting, "Lệnh này đã được xử lý.");
        if (c.Kind != CashKind.TopUp) c.Account!.Held -= c.Amount;
        (c.Status, c.DoneAt, c.UserId, c.Note) = (CashStatus.Refused, Clock.UtcNow, me.Id, why.Need("lý do", 200));
        await TellOwner(c.Account!, $"Lệnh {(c.Kind == CashKind.TopUp ? "nạp" : "chuyển")} {c.Amount.Vnd()} bị từ chối", $"{c.Note}. Mã lệnh {c.Code}.");
        Log("Từ chối lệnh tiền", $"{c.Code}: {c.Note}");
    }
    /// <summary>Lập lệnh trả tiền thu hộ cho mọi shop đã có tài khoản ngân hàng.</summary>
    public async Task<(int Made, int NoBank, decimal Total)> CodBatch(decimal min)
    {
        var (made, skipped, total) = (0, 0, 0m);
        foreach (var a in await db.Accounts.Include(x => x.Customer).Where(x => x.Kind == AccountKind.Cod && x.Balance - x.Held > 0).OrderBy(x => x.Id).ToListAsync())
        {
            await Lock(a);
            if (a.Free < Math.Max(1, min)) continue;
            var c = a.Customer!;
            if (c.BankBin == "" || c.BankAccount == "") { skipped++; continue; }
            total += (await Withdraw(a, a.Free, c.BankBin, c.BankAccount, c.BankHolder)).Amount;
            made++;
        }
        Log("Lập đợt trả tiền thu hộ", $"{made} shop, {total.Vnd()}");
        return (made, skipped, total);
    }
    /// <summary>Lập bút toán ngược cho một giao dịch điều chỉnh ghi sai.</summary>
    public async Task Reverse(long id, string? why)
    {
        var t = await db.Txns.Include(x => x.Entries).ThenInclude(e => e.Account).FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Giao dịch");
        AppError.If(t.Kind is not (TxnKind.Adjust or TxnKind.Transfer or TxnKind.TaxPaid), "Chỉ đảo được bút toán điều chỉnh, chuyển quỹ và nộp thuế.");
        AppError.If(await db.Txns.AnyAsync(x => x.ReverseOf == id), "Giao dịch này đã được đảo.");
        var r = await Post(TxnKind.Reverse, $"Đảo #{id}: {why.Need("lý do", 200)}", null, t.Entries.OrderBy(e => e.AccountId).Select(e => (e.Account!, "Đảo: " + e.Label, -e.Amount)).ToArray());
        (r!.ReverseOf, r.OrderId, r.OrderCode) = (id, t.OrderId, t.OrderCode);
        Log("Đảo bút toán", $"#{id}: {why}");
    }
}
