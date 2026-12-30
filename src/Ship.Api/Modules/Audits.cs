using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

/// <summary>Nhật ký thao tác: ai làm gì, lúc nào, từ đâu, đổi giá trị nào. Chỉ người xem được toàn công ty mới đọc.</summary>
public static class Audits
{
    public const string SignedIn = "Đăng nhập", Failed = "Đăng nhập sai", WhileLocked = "Đăng nhập khi đang tạm khóa";
    private static readonly string[] Logins = [SignedIn, Failed, WhileLocked];

    public static string Ip(HttpContext c) => (c.Connection.RemoteIpAddress?.ToString() ?? "").Cut(64);

    /// <summary>Ghi lần đăng nhập, cả lần sai; người chưa đăng nhập được thì giữ tên đã gõ.</summary>
    public static void Login(ShipDb db, HttpContext http, string action, Login? l, string typed, string kind, string detail = "") => db.Audit.Add(new AuditLog
    {
        At = Clock.UtcNow, Action = action, Ip = Ip(http), UserId = l is User u ? u.Id : null,
        Who = (l switch { User x => x.FullName, Driver d => $"{d.FullName} {d.Phone}", Customer c => $"{c.Name} {c.Phone}", _ => typed }).Cut(100),
        Detail = $"{kind switch { "driver" => "Ứng dụng tài xế", "customer" => "Ứng dụng khách", _ => "Trang quản trị" }}{(detail == "" ? "" : ". " + detail)}".Cut(500)
    });

    /// <summary>Tên việc cho các thao tác không tự ghi nhật ký; đường dẫn lạ thì giữ nguyên đường dẫn.</summary>
    private static readonly Dictionary<string, string> Named = new()
    {
        ["POST /auth/change-password"] = "Đổi mật khẩu",
        ["POST /orders"] = "Đặt hộ khách",
        ["POST /trips/{id:int}/assign"] = "Giao chuyến cho tài xế",
        ["POST /trips/{id:int}/reopen"] = "Mở lại chuyến",
        ["POST /money/requests/{id:int}/done"] = "Duyệt lệnh nạp, rút",
        ["POST /money/requests/done"] = "Duyệt lệnh nạp, rút theo lô",
        ["POST /money/requests/{id:int}/refuse"] = "Từ chối lệnh nạp, rút",
        ["POST /money/cod-batch"] = "Lập lệnh trả tiền thu hộ",
        ["POST /money/reverse/{id:long}"] = "Đảo bút toán",
        ["POST /tickets"] = "Mở khiếu nại",
        ["POST /tickets/{id:int}/notes"] = "Trả lời khiếu nại",
        ["POST /tickets/{id:int}/close"] = "Đóng khiếu nại",
        ["POST /files"] = "Tải ảnh lên",
        ["DELETE /files/{id:guid}"] = "Xóa ảnh",
    };
    /// <summary>Dòng nhật ký dựng sẵn cho thao tác của nhân viên; chỉ được ghi khi thao tác có thay đổi dữ liệu.</summary>
    public static AuditLog Default(HttpContext http, Me me)
    {
        var raw = ((http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? http.Request.Path.Value ?? "").TrimEnd('/');
        var path = raw.StartsWith("/api/") ? raw[4..] : raw;
        var key = $"{http.Request.Method} {path}";
        return new AuditLog { UserId = me.Id, Who = me.Name.Cut(100), Ip = me.Ip, At = Clock.UtcNow, Action = Named.GetValueOrDefault(key, key).Cut(300), Detail = $"{http.Request.Path}{http.Request.QueryString}".Cut(500) };
    }

    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/audit").Need("audit.view").WholeCompany();
        // kind: login là chỉ đăng nhập, work là bỏ đăng nhập, changed là chỉ thao tác có đổi dữ liệu.
        g.MapGet("/", async (ShipDb db, string? q, int? user, string? action, string? kind, DateOnly? from, DateOnly? to, int? page, int? size) =>
        {
            var x = db.Audit.AsNoTracking().AsQueryable();
            if (user is { } u) x = x.Where(a => a.UserId == u);
            if (action.Cut(300) is { Length: > 0 } act) x = x.Where(a => a.Action == act);
            x = kind switch { "login" => x.Where(a => Logins.Contains(a.Action)), "work" => x.Where(a => !Logins.Contains(a.Action)), "changed" => x.Where(a => a.Edits > 0), _ => x };
            if (from is { } f) { var start = f.Start(); x = x.Where(a => a.At >= start); }
            if (to is { } t) { var end = t.AddDays(1).Start(); x = x.Where(a => a.At < end); }
            if (q.Cut(100) is { Length: > 0 } text) x = x.Where(a => EF.Functions.ILike(a.Detail, "%" + text + "%") || EF.Functions.ILike(a.Action, "%" + text + "%") || EF.Functions.ILike(a.Who, "%" + text + "%") || a.Ip == text);
            return await x.OrderByDescending(a => a.Id).Select(a => new { a.Id, a.At, a.UserId, User = a.User != null ? a.User.FullName : a.Who, a.Action, a.Detail, a.Ip, a.Edits }).Paged(page ?? 1, size);
        });
        g.MapGet("/{id:long}", async (long id, ShipDb db) => await db.Audit.AsNoTracking().Where(a => a.Id == id).Select(a => new { a.Id, a.At, a.UserId, User = a.User != null ? a.User.FullName : a.Who, a.Action, a.Detail, a.Ip, a.Edits, a.Changes }).FirstOrDefaultAsync() ?? throw AppError.NotFound("Dòng nhật ký"));
        g.MapGet("/actions", async (ShipDb db) => await db.Audit.Select(a => a.Action).Distinct().OrderBy(a => a).Take(500).ToListAsync());
        g.MapGet("/people", async (ShipDb db) => await db.Users.OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.UserName }).ToListAsync());
    }
}
