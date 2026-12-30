using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Một quyền: mã, tính năng, việc được làm, và các vai trò cũ có sẵn quyền này trong nhóm hệ thống.</summary>
public record Perm(string Key, string Feature, string Action, Role[] Default);

/// <summary>
/// Quyền của nhân viên = quyền của các nhóm + quyền cấp riêng - quyền thu hồi riêng. Quản trị luôn có mọi quyền.
/// Nhóm hệ thống được tạo sẵn theo vai trò, với đúng các quyền trước khi có nhóm quyền.
/// </summary>
public static class Perms
{
    private const Role Op = Role.Operations, Di = Role.Dispatcher, Dc = Role.DriverCare, Ac = Role.Accountant, Su = Role.Support;
    public static readonly Perm[] All =
    [
        new("orders.view", "Đơn hàng", "Xem đơn", [Op, Di, Dc, Ac, Su]),
        new("orders.create", "Đơn hàng", "Đặt hộ khách", [Op, Di, Su]),
        new("orders.cancel", "Đơn hàng", "Hủy đơn, duyệt phí phát sinh", [Op, Di, Su]),
        new("orders.step", "Đơn hàng", "Bấm thay tài xế", [Op, Di]),
        new("orders.money", "Đơn hàng", "Xem bút toán của đơn", [Op, Ac, Su]),
        new("dispatch.view", "Điều phối", "Xem bản đồ trực tiếp", [Op, Di, Su]),
        new("dispatch.assign", "Điều phối", "Gán, đổi tài xế, cho tìm lại", [Op, Di]),
        new("batches.manage", "Điều phối", "Gom chuyến trong ngày", [Op, Di]),
        new("drivers.view", "Tài xế", "Xem tài xế", [Op, Di, Dc, Ac, Su]),
        new("drivers.private", "Tài xế", "Xem giấy tờ, số căn cước, giấy phép", [Op, Dc]),
        new("drivers.bank", "Tài xế", "Xem tài khoản ngân hàng", [Op, Dc, Ac]),
        new("drivers.earnings", "Tài xế", "Xem thu nhập", [Op, Dc, Ac]),
        new("drivers.edit", "Tài xế", "Thêm, sửa hồ sơ, cấp lại mật khẩu", [Op, Dc]),
        new("drivers.approve", "Tài xế", "Duyệt, khóa tài xế", [Op, Dc]),
        new("drivers.message", "Tài xế", "Nhắn tài xế", [Op, Di, Dc]),
        new("customers.view", "Khách hàng", "Xem khách", [Op, Di, Ac, Su]),
        new("customers.edit", "Khách hàng", "Thêm, sửa khách", [Op, Ac, Su]),
        new("customers.bank", "Khách hàng", "Xem, sửa tài khoản ngân hàng", [Op, Ac]),
        new("customers.credit", "Khách hàng", "Đặt hạn mức trả sau", [Ac]),
        new("customers.password", "Khách hàng", "Cấp lại mật khẩu", [Op, Su]),
        new("customers.statement", "Khách hàng", "Xem sao kê ví", [Op, Ac, Su]),
        new("tickets.view", "Khiếu nại", "Xem khiếu nại", [Op, Di, Dc, Su]),
        new("tickets.handle", "Khiếu nại", "Tạo, trả lời, đóng khiếu nại", [Op, Di, Dc, Su]),
        new("tickets.refund", "Khiếu nại", "Hoàn tiền trong hạn mức", [Su]),
        new("tickets.refundAny", "Khiếu nại", "Hoàn tiền vượt hạn mức", [Op]),
        new("files.delete", "Khiếu nại", "Xóa ảnh của đơn", [Op]),
        new("money.view", "Tiền", "Xem đối soát, sổ, thu hộ, thuế, bảng kê", [Ac]),
        new("money.cash", "Tiền", "Xác nhận nạp rút, trả tiền thu hộ", [Ac]),
        new("money.adjust", "Tiền", "Điều chỉnh ví, đảo bút toán", [Ac]),
        new("money.tax", "Tiền", "Ghi nộp thuế, sửa tỷ lệ thuế", [Ac]),
        new("reports.view", "Báo cáo", "Xem báo cáo và doanh thu", [Op, Ac]),
        new("reports.sql", "Báo cáo", "Viết báo cáo động bằng SQL", []),
        new("pricing.edit", "Cấu hình", "Sửa bảng giá, loại xe, dịch vụ thêm, giờ cao điểm", [Op]),
        new("pricing.surge", "Cấu hình", "Tăng giá theo nhu cầu", [Op]),
        new("vouchers.edit", "Cấu hình", "Sửa mã giảm giá", [Op]),
        new("regions.edit", "Cấu hình", "Sửa khu vực", [Op]),
        new("notify.view", "Cấu hình", "Xem trạng thái thông báo đẩy", [Op]),
        new("settings.edit", "Cấu hình", "Sửa quy tắc vận hành", []),
        new("audit.view", "Quản trị", "Xem nhật ký thao tác", [Op, Ac]),
        new("users.manage", "Quản trị", "Quản lý tài khoản và nhóm quyền", []),
    ];
    public static readonly HashSet<string> Keys = All.Select(p => p.Key).ToHashSet();

    /// <summary>Tên nhóm hệ thống theo vai trò. Chủ có mọi quyền, kể cả quyền thêm sau này.</summary>
    private static readonly (Role Role, string Name, string Note)[] Systems =
    [
        (Role.Owner, "Chủ", "Mọi quyền, kể cả quyền thêm sau này"), (Op, "Quản lý vận hành", ""), (Di, "Điều phối", ""),
        (Dc, "Quản lý tài xế", ""), (Ac, "Kế toán", ""), (Su, "Chăm sóc khách", "")
    ];

    /// <summary>Tạo nhóm hệ thống còn thiếu và xếp nhóm cho người chưa có nhóm nào. Chạy lại không đổi gì.</summary>
    public static async Task Ensure(ShipDb db)
    {
        var have = await db.PermGroups.Where(g => g.System != null).Select(g => g.System!.Value).ToListAsync();
        foreach (var (role, name, note) in Systems.Where(s => !have.Contains(s.Role)))
            db.PermGroups.Add(new PermGroup { Name = name, Note = note, System = role, Everything = role == Role.Owner, Perms = All.Where(p => p.Default.Contains(role)).Select(p => p.Key).ToList() });
        await db.SaveChangesAsync();
        var ids = await db.PermGroups.Where(g => g.System != null).ToDictionaryAsync(g => g.System!.Value, g => g.Id);
        foreach (var u in await db.Users.Where(u => u.Role != Role.Admin && u.GroupIds.Count == 0).ToListAsync())
            if (ids.TryGetValue(u.Role, out var g)) u.GroupIds = [g];
        await db.SaveChangesAsync();
    }
    /// <summary>Nhóm hệ thống của một vai trò, cho tài khoản mới chưa chọn nhóm.</summary>
    public static int? GroupOf(ShipDb db, Role role) => db.PermGroups.Where(g => g.System == role).Select(g => (int?)g.Id).FirstOrDefault();

    /// <summary>Quyền thực có của một người.</summary>
    public static async Task<HashSet<string>> Of(ShipDb db, User u)
    {
        if (u.Role == Role.Admin) return [.. Keys];
        var groups = await db.PermGroups.AsNoTracking().Where(g => u.GroupIds.Contains(g.Id)).Select(g => new { g.Everything, g.Perms }).ToListAsync();
        return Resolve(groups.Any(g => g.Everything), groups.SelectMany(g => g.Perms), u.Grants, u.Denies);
    }
    public static HashSet<string> Resolve(bool everything, IEnumerable<string> fromGroups, IEnumerable<string> grants, IEnumerable<string> denies)
    {
        var set = everything ? Keys.ToHashSet() : fromGroups.Concat(grants).Where(Keys.Contains).ToHashSet();
        set.ExceptWith(denies);
        return set;
    }
    /// <summary>Danh sách quyền gửi lên: bỏ trùng, báo lỗi nếu có mã lạ.</summary>
    public static List<string> Clean(IEnumerable<string>? keys)
    {
        var list = (keys ?? []).Select(k => k.Trim()).Where(k => k != "").Distinct().ToList();
        if (list.FirstOrDefault(k => !Keys.Contains(k)) is { } bad) throw new AppError($"Quyền {bad} không có trong hệ thống.");
        return list;
    }

    /// <summary>Chặn đường dẫn với người không có ít nhất một trong các quyền.</summary>
    public static TBuilder Need<TBuilder>(this TBuilder b, params string[] keys) where TBuilder : IEndpointConventionBuilder
    {
        if (keys.FirstOrDefault(k => !Keys.Contains(k)) is { } bad) throw new InvalidOperationException($"Quyền {bad} chưa khai báo trong Perms.All.");
        return b.AddEndpointFilter(async (ctx, next) => { if (!ctx.HttpContext.RequestServices.GetRequiredService<Me>().Can(keys)) throw AppError.Forbidden(); return await next(ctx); });
    }
}
