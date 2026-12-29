using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record DeviceReq(string? Token, string? Platform);
public record ReadReq(long? Id);
public record QuietReq(bool Quiet);
/// <summary>DriverId: nhắn một người. Để trống thì nhắn theo khu vực và loại xe.</summary>
public record DriverMessage(string? Title, string? Body, int? DriverId, int? RegionId, int? VehicleTypeId, bool OnlineOnly);

/// <summary>Hộp thông báo của khách và tài xế, thiết bị nhận đẩy, tin nhắn từ điều hành.</summary>
public static class Notices
{
    /// <summary>Lời mời nhận đơn chỉ gửi đẩy, không nằm trong hộp thông báo.</summary>
    public static IQueryable<Notice> Inbox(ShipDb db, int? driver, int? customer) => db.Notices.Where(n => n.Kind != NoticeKind.Offer && (driver != null ? n.DriverId == driver : customer != null && n.CustomerId == customer));
    private static IQueryable<object> Shape(IQueryable<Notice> q) => q.Select(n => new { n.Id, n.Kind, n.Title, n.Body, n.OrderId, n.TripId, n.TicketId, n.At, read = n.ReadAt != null });
    public static Task<int> Unread(ShipDb db, int? driver, int? customer) => Inbox(db, driver, customer).CountAsync(n => n.ReadAt == null);
    public static Task<object?> Newest(ShipDb db, int driver) => Shape(Inbox(db, driver, null).Where(n => n.ReadAt == null).OrderByDescending(n => n.Id)).FirstOrDefaultAsync();

    public static void MapSelf(RouteGroupBuilder g)
    {
        g.MapGet("/notices", async (ShipDb db, Me me, int? page) => new { unread = await Unread(db, me.DriverId, me.CustomerId), list = await Shape(Inbox(db, me.DriverId, me.CustomerId).OrderByDescending(n => n.Id)).Paged(page ?? 1, 30) });
        g.MapPost("/notices/read", async (ReadReq r, ShipDb db, Me me) =>
        {
            var now = Clock.UtcNow;
            await Inbox(db, me.DriverId, me.CustomerId).Where(n => n.ReadAt == null && (r.Id == null || n.Id == r.Id)).ExecuteUpdateAsync(u => u.SetProperty(n => n.ReadAt, now));
            return new { unread = await Unread(db, me.DriverId, me.CustomerId) };
        });
        // Một máy chỉ thuộc về người đăng nhập sau cùng.
        g.MapPost("/device", async (DeviceReq r, ShipDb db, Me me) =>
        {
            var (token, platform, now) = (r.Token.Need("mã thiết bị", 300), r.Platform.Cut(20), Clock.UtcNow);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "Devices" ("Token", "DriverId", "CustomerId", "Platform", "SeenAt") VALUES ({token}, {me.DriverId}, {me.CustomerId}, {platform}, {now})
                ON CONFLICT ("Token") DO UPDATE SET "DriverId" = EXCLUDED."DriverId", "CustomerId" = EXCLUDED."CustomerId", "Platform" = EXCLUDED."Platform", "SeenAt" = EXCLUDED."SeenAt"
                """);
            // Giữ mười máy dùng gần nhất.
            await db.Devices.Where(d => d.DriverId == me.DriverId && d.CustomerId == me.CustomerId && db.Devices.Count(x => x.DriverId == me.DriverId && x.CustomerId == me.CustomerId && x.SeenAt > d.SeenAt) >= 10).ExecuteDeleteAsync();
        });
        g.MapPost("/device/forget", async (DeviceReq r, ShipDb db, Me me) => { await db.Devices.Where(d => d.Token == r.Token && d.DriverId == me.DriverId && d.CustomerId == me.CustomerId).ExecuteDeleteAsync(); });
    }
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/push", async (PushGate gate, ShipDb db) =>
        {
            var from = Clock.UtcNow.AddDays(-1);
            return new
            {
                gate.Ready, gate.Project, error = gate.LastError, drivers = await db.Devices.CountAsync(d => d.DriverId != null), customers = await db.Devices.CountAsync(d => d.CustomerId != null),
                made = await db.Notices.CountAsync(n => n.At > from), reached = await db.Notices.CountAsync(n => n.At > from && n.Reached), failed = await db.Notices.CountAsync(n => n.At > from && n.PushedAt != null && !n.Reached && n.Error != "")
            };
        }).Allow(Role.Operations);
        api.MapPost("/drivers/message", (DriverMessage r, Ops ops) => ops.Run(async () =>
        {
            var (title, body, me) = (r.Title.Need("tiêu đề", 100), r.Body.Need("nội dung", 300), ops.Me);
            var q = ops.Db.Drivers.Where(d => d.IsActive && d.Status == DriverStatus.Active);
            if (me.User.RegionIds.Count > 0) { var mine = me.User.RegionIds; q = q.Where(d => mine.Contains(d.RegionId)); }
            if (r.DriverId is { } one) q = q.Where(d => d.Id == one);
            else q = q.Where(d => (r.RegionId == null || d.RegionId == r.RegionId) && (r.VehicleTypeId == null || d.VehicleTypeId == r.VehicleTypeId) && (!r.OnlineOnly || d.Online));
            var ids = await q.Select(d => d.Id).ToListAsync();
            AppError.If(ids.Count == 0, "Không có tài xế nào khớp.");
            foreach (var id in ids) ops.TellDriver(id, NoticeKind.Message, title, body);
            ops.Log("Nhắn tài xế", $"{ids.Count} người: {title}");
            return new { count = ids.Count };
        })).Allow(Role.Operations, Role.DriverCare, Role.Dispatcher);
    }
}
