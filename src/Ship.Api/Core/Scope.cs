using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>
/// Vùng dữ liệu của nhân viên. Người có danh sách khu vực chỉ thấy đơn, chuyến, tài xế, khách, khiếu nại và ảnh thuộc các khu vực đó.
/// Danh sách rỗng là mọi khu vực. Sổ tiền và nhật ký là số liệu toàn công ty nên cần người không bị giới hạn.
/// </summary>
public static class Scope
{
    public const string Outside = "Khu vực này không thuộc phần việc của bạn.";
    public static bool Limited(this Me me) => me.User.RegionIds.Count > 0;

    public static IQueryable<Order> Mine(this IQueryable<Order> q, Me me) { if (!me.Limited()) return q; var r = me.User.RegionIds; return q.Where(o => r.Contains(o.RegionId)); }
    public static IQueryable<Trip> Mine(this IQueryable<Trip> q, Me me) { if (!me.Limited()) return q; var r = me.User.RegionIds; return q.Where(t => r.Contains(t.RegionId)); }
    public static IQueryable<Driver> Mine(this IQueryable<Driver> q, Me me) { if (!me.Limited()) return q; var r = me.User.RegionIds; return q.Where(d => r.Contains(d.RegionId)); }
    /// <summary>Khiếu nại theo khu vực của đơn; không gắn đơn thì theo khu vực của tài xế; không có cả hai thì chỉ người không bị giới hạn thấy.</summary>
    public static IQueryable<Ticket> Mine(this IQueryable<Ticket> q, Me me) { if (!me.Limited()) return q; var r = me.User.RegionIds; return q.Where(t => t.OrderId != null ? r.Contains(t.Order!.RegionId) : t.DriverId != null && r.Contains(t.Driver!.RegionId)); }
    /// <summary>Khách không thuộc khu vực nào; người bị giới hạn thấy khách đã từng đặt đơn trong khu vực của mình.</summary>
    public static IQueryable<Customer> Mine(this IQueryable<Customer> q, Me me, ShipDb db) { if (!me.Limited()) return q; var r = me.User.RegionIds; return q.Where(c => db.Orders.Any(o => o.CustomerId == c.Id && r.Contains(o.RegionId))); }

    /// <summary>Khu vực gửi lên phải nằm trong vùng của người gọi.</summary>
    public static int? Region(this Me me, int? region) => region is { } x && !me.Sees(x) ? throw new AppError(Outside, 403) : region;
    public static void Need(this Me me, int region) { if (!me.Sees(region)) throw new AppError(Outside, 403); }
    /// <summary>Số liệu toàn công ty: chặn người bị giới hạn khu vực.</summary>
    public static void Whole(this Me me) { if (me.Limited()) throw new AppError("Phần này là số liệu toàn công ty, tài khoản giới hạn khu vực không xem được.", 403); }

    public static async Task Driver(this Me me, ShipDb db, int id) { if (me.Limited() && !await db.Drivers.Mine(me).AnyAsync(d => d.Id == id)) throw AppError.NotFound("Tài xế"); }
    public static async Task Customer(this Me me, ShipDb db, int id) { if (me.Limited() && !await db.Customers.Mine(me, db).AnyAsync(c => c.Id == id)) throw AppError.NotFound("Khách hàng"); }
    public static async Task Ticket(this Me me, ShipDb db, int id) { if (!await db.Tickets.Mine(me).AnyAsync(t => t.Id == id)) throw AppError.NotFound("Khiếu nại"); }
    public static async Task Order(this Me me, ShipDb db, int id) { if (me.Limited() && !await db.Orders.Mine(me).AnyAsync(o => o.Id == id)) throw AppError.NotFound("Đơn"); }

    /// <summary>Chặn cả nhóm đường dẫn với người bị giới hạn khu vực.</summary>
    public static TBuilder WholeCompany<TBuilder>(this TBuilder b) where TBuilder : IEndpointConventionBuilder =>
        b.AddEndpointFilter(async (ctx, next) => { ctx.HttpContext.RequestServices.GetRequiredService<Me>().Whole(); return await next(ctx); });
}
