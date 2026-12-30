using System.Collections;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Ship.Api.Data;

/// <summary>
/// Tự ghi giá trị trước và sau vào dòng nhật ký đang mở, mỗi lần lưu. Pending là dòng do Ops.Log mở;
/// Fallback tạo dòng khi nhân viên thay đổi dữ liệu mà thao tác đó chưa tự ghi nhật ký.
/// </summary>
public partial class ShipDb
{
    public AuditLog? Pending { get; set; }
    public Func<AuditLog>? Fallback { get; set; }
    /// <summary>Dòng đang mở do Fallback tạo: Ops.Log gọi sau đó sẽ đặt tên cho chính dòng này thay vì mở dòng mới.</summary>
    public bool PendingAuto { get; set; }
    public const int MaxChanges = 300;

    /// <summary>Bảng tự sinh liên tục hoặc chính nhật ký: không ghi.</summary>
    private static readonly HashSet<Type> Quiet = [typeof(AuditLog), typeof(TrackPoint), typeof(Hook), typeof(Device), typeof(Notice), typeof(Board)];
    /// <summary>Không ghi giá trị, chỉ ghi là đã đổi.</summary>
    private static readonly HashSet<string> Secret = ["PasswordHash", "ApiKeyHash", "Stamp"];
    /// <summary>Thay đổi theo đăng nhập, không phải thao tác của người dùng.</summary>
    private static readonly HashSet<string> Noise = ["FailedLogins", "LockedUntil"];
    private static readonly string[] Names = ["Code", "Name", "FullName", "UserName", "Title", "Label", "Memo"];

    public override async Task<int> SaveChangesAsync(bool accept, CancellationToken ct = default)
    {
        if (Pending is null && Fallback is null) return await base.SaveChangesAsync(accept, ct);
        ChangeTracker.DetectChanges();
        var rows = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !Quiet.Contains(e.Metadata.ClrType)).ToList();
        if (rows.Count == 0) return await base.SaveChangesAsync(accept, ct);
        if (Pending is null) { (Pending, PendingAuto) = (Fallback!(), true); Audit.Add(Pending); }
        var log = Pending;
        // Sửa và xóa: lấy giá trị cũ trước khi lưu. Thêm mới: đợi lưu xong mới có mã.
        Add(log, rows.Where(e => e.State != EntityState.Added).SelectMany(e => e.State == EntityState.Deleted ? Gone(e) : Edited(e)));
        var added = rows.Where(e => e.State == EntityState.Added).ToList();
        var n = await base.SaveChangesAsync(accept, ct);
        if (added.Count == 0 || log.Changes.Count >= MaxChanges) return n;
        Add(log, added.Select(e => new Change(e.Metadata.ClrType.Name, Key(e), "*", null, Title(e))));
        (Entry(log).Property(x => x.Changes).IsModified, Entry(log).Property(x => x.Edits).IsModified) = (true, true);
        return n + await base.SaveChangesAsync(accept, ct);
    }

    private static void Add(AuditLog log, IEnumerable<Change> changes) { log.Changes.AddRange(changes.Take(MaxChanges - log.Changes.Count)); log.Edits = log.Changes.Count; }

    private static IEnumerable<Change> Edited(EntityEntry e)
    {
        foreach (var p in e.Properties)
        {
            if (!p.IsModified || p.Metadata.IsPrimaryKey() || Noise.Contains(p.Metadata.Name)) continue;
            var (from, to) = (Text(p.Metadata.Name, p.OriginalValue), Text(p.Metadata.Name, p.CurrentValue));
            if (from == to) continue;
            yield return Secret.Contains(p.Metadata.Name) ? new(e.Metadata.ClrType.Name, Key(e), p.Metadata.Name, null, "(đã đổi)") : new(e.Metadata.ClrType.Name, Key(e), p.Metadata.Name, from, to);
        }
    }

    /// <summary>Dữ liệu bị xóa không còn ở đâu khác, nên ghi đủ các trường có giá trị.</summary>
    private static IEnumerable<Change> Gone(EntityEntry e)
    {
        yield return new(e.Metadata.ClrType.Name, Key(e), "*", Title(e), null);
        foreach (var p in e.Properties)
        {
            if (p.Metadata.IsPrimaryKey() || Secret.Contains(p.Metadata.Name) || Noise.Contains(p.Metadata.Name)) continue;
            if (Text(p.Metadata.Name, p.OriginalValue) is { Length: > 0 } v && v != "0" && v != "False") yield return new(e.Metadata.ClrType.Name, Key(e), p.Metadata.Name, v, null);
        }
    }

    private static string Key(EntityEntry e) => string.Join("/", e.Metadata.FindPrimaryKey()!.Properties.Select(p => Text("", e.Property(p.Name).CurrentValue)));
    private static string Title(EntityEntry e) => Names.Select(n => e.Metadata.FindProperty(n) is { } p ? e.Property(p.Name).CurrentValue as string : null).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";

    /// <summary>Số tài khoản ngân hàng chỉ giữ 4 số cuối: người xem nhật ký chưa chắc có quyền xem số tài khoản.</summary>
    private static string? Text(string field, object? v)
    {
        var s = v switch
        {
            null => null,
            string x => x,
            DateTimeOffset t => t.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            IEnumerable list when v is not string => JsonSerializer.Serialize(list, JsonSerializerOptions.Web),
            _ => v.ToString()
        };
        if (s is { Length: > 4 } && field == "BankAccount") s = "•••" + s[^4..];
        return s is { Length: > 300 } ? s[..300] + "…" : s;
    }
}
