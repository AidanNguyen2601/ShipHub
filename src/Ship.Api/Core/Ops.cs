using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>
/// Cửa duy nhất ghi nghiệp vụ. Mọi thao tác trên đơn của một khu vực chạy lần lượt dưới một khóa, trong một giao dịch:
/// lỗi giữa chừng thì không ghi gì. Khu vực 0 dành cho cài đặt và sổ tiền.
/// </summary>
public partial class Ops(ShipDb db, Me me, IMap map)
{
    public ShipDb Db => db;
    public Me Me => me;
    public IMap Map => map;
    /// <summary>Bỏ yêu cầu ảnh; chỉ dùng khi tạo dữ liệu mẫu.</summary>
    public bool NoPhoto { get; set; }
    private Setting? _set;
    private List<TaxRate>? _tax;
    private readonly HashSet<int> _locked = [];

    public async Task<T> Run<T>(int region, Func<Task<T>> action)
    {
        if (db.Database.CurrentTransaction is not null) { var inner = await action(); await db.SaveChangesAsync(); return inner; }
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(92, {region})");
        (_set, _tax) = (null, null);
        _locked.Clear();
        try
        {
            var result = await action();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return result;
        }
        finally { _locked.Clear(); (db.Pending, db.PendingAuto) = (null, false); }
    }
    public Task Run(int region, Func<Task> action) => Run(region, async () => { await action(); return 0; });
    public Task<T> Run<T>(Func<Task<T>> action) => Run(0, action);
    public Task Run(Func<Task> action) => Run(0, action);

    public async Task<Setting> Set() => _set ??= await db.Settings.OrderBy(s => s.Id).FirstAsync();
    public async Task<TaxRate> Tax(DateOnly on)
    {
        _tax ??= await db.TaxRates.AsNoTracking().ToListAsync();
        return _tax.Where(t => t.From <= on).OrderByDescending(t => t.From).FirstOrDefault() ?? new TaxRate();
    }
    /// <summary>Mở một dòng nhật ký; mọi thay đổi lưu sau đó trong thao tác này được ghi kèm giá trị trước và sau.</summary>
    public void Log(string action, string detail)
    {
        // Thao tác đã lưu một phần trước khi gọi Log: dùng luôn dòng tự tạo, giữ các thay đổi đã ghi.
        if (db.Pending is { } auto && db.PendingAuto) { (auto.Action, auto.Detail, db.PendingAuto) = (action, detail.Cut(500), false); return; }
        db.Audit.Add(db.Pending = new AuditLog { UserId = me.Id, Who = me.Name.Cut(100), Ip = me.Ip, At = Clock.UtcNow, Action = action, Detail = detail.Cut(500) });
    }
    /// <summary>Mã đọc được qua điện thoại, không có ký tự dễ nhầm, không lộ số lượng đơn.</summary>
    public static string Code(int length = 7) => RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", length);
}
