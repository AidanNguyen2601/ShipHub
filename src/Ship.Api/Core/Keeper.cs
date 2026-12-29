using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Nhịp ghép tài xế: mỗi hai giây xem lời mời hết hạn, mời người kế tiếp, mở đơn cho tự chọn.</summary>
public class Matcher(IServiceScopeFactory scopes, ILogger<Matcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stop))
            try
            {
                List<int> busy;
                using (var s = scopes.CreateScope())
                {
                    var (db, soon) = (s.ServiceProvider.GetRequiredService<ShipDb>(), Clock.UtcNow.AddMinutes(20));
                    busy = await db.Trips.Where(t => t.Status == TripStatus.Searching).Select(t => t.RegionId).Union(db.Orders.Where(o => o.Status == OrderStatus.Waiting && o.Service == ServiceKind.Now && o.ScheduledAt <= soon).Select(o => o.RegionId)).ToListAsync(stop);
                }
                foreach (var id in busy)
                {
                    using var s = scopes.CreateScope();
                    var ops = s.ServiceProvider.GetRequiredService<Ops>();
                    await ops.Run(id, () => ops.Tick(id));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Nhịp ghép tài xế gặp lỗi, thử lại sau."); }
    }
}

/// <summary>Việc nền mỗi phút: gom chuyến đúng giờ, tắt máy tài xế mất tín hiệu, gửi webhook, xóa hành trình cũ.</summary>
public class Keeper(IServiceScopeFactory scopes, IHttpClientFactory http, ILogger<Keeper> log) : BackgroundService
{
    private DateTime _last = Clock.Now;
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (await timer.WaitForNextTickAsync(stop))
            foreach (var job in new Func<ShipDb, Ops, CancellationToken, Task>[] { Batch, Quiet, Hooks, Purge, Remind })
                try { using var s = scopes.CreateScope(); await job(s.ServiceProvider.GetRequiredService<ShipDb>(), s.ServiceProvider.GetRequiredService<Ops>(), stop); }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Việc nền gặp lỗi, thử lại sau."); }
    }
    private async Task Batch(ShipDb db, Ops ops, CancellationToken stop)
    {
        var (from, now) = (_last, Clock.Now);
        _last = now;
        var due = (await ops.Set()).BatchAt.Where(b => TimeOnly.TryParse(b, out var t) && now.Date.Add(t.ToTimeSpan()) is var at && at > from && at <= now).ToList();
        if (due.Count == 0) return;
        foreach (var id in await db.Regions.Where(r => r.IsActive).Select(r => r.Id).ToListAsync(stop))
            await ops.Run(id, async () => { foreach (var p in await ops.PlanBatches(id)) await ops.MakeTrip(id, p); });
    }
    private static async Task Quiet(ShipDb db, Ops ops, CancellationToken stop)
    {
        var old = Clock.UtcNow.AddMinutes(-15);
        IQueryable<Driver> Lost() => db.Drivers.Where(d => d.Online && d.SeenAt < old && !db.Trips.Any(t => t.DriverId == d.Id && t.Status == TripStatus.Active));
        foreach (var id in await Lost().Select(d => d.Id).ToListAsync(stop))
            if (await Lost().Where(d => d.Id == id).ExecuteUpdateAsync(u => u.SetProperty(d => d.Online, false), stop) == 1) ops.TellDriver(id, NoticeKind.Account, "Đã tắt nhận đơn", "Máy mất tín hiệu quá 15 phút. Mở app và bật lại khi bạn sẵn sàng.");
        await db.SaveChangesAsync(stop);
    }
    private static async Task Purge(ShipDb db, Ops ops, CancellationToken stop)
    {
        var old = Clock.UtcNow.AddDays(-(await ops.Set()).KeepTrackDays);
        await db.Track.Where(p => p.At < old).ExecuteDeleteAsync(stop);
        var (day, long_) = (Clock.UtcNow.AddDays(-1), Clock.UtcNow.AddDays(-60));
        await db.Notices.Where(n => n.At < day && n.Kind == NoticeKind.Offer || n.At < long_).ExecuteDeleteAsync(stop);
        var idle = Clock.UtcNow.AddDays(-180);
        await db.Devices.Where(d => d.SeenAt < idle).ExecuteDeleteAsync(stop);
    }
    /// <summary>Tám giờ sáng nhắc giấy tờ sắp hết hạn: trước 14, 7, 3 ngày và 1 ngày.</summary>
    public static async Task Remind(ShipDb db, Ops ops, CancellationToken stop)
    {
        if (Clock.Now.Hour != 8) return;
        var (today, start) = (Clock.Today, Clock.Today.Start());
        DateOnly?[] marks = [today.AddDays(14), today.AddDays(7), today.AddDays(3), today.AddDays(1)];
        foreach (var d in await db.Drivers.AsNoTracking().Where(d => d.IsActive && d.Status == DriverStatus.Active && (marks.Contains(d.LicenseExpiry) || marks.Contains(d.InsuranceExpiry) || marks.Contains(d.InspectionExpiry))).ToListAsync(stop))
        {
            const string title = "Giấy tờ sắp hết hạn";
            if (await db.Notices.AnyAsync(n => n.DriverId == d.Id && n.Title == title && n.At >= start, stop)) continue;
            var list = new (string Name, DateOnly? On)[] { ("Giấy phép lái xe", d.LicenseExpiry), ("Bảo hiểm xe", d.InsuranceExpiry), ("Đăng kiểm", d.InspectionExpiry) }.Where(x => marks.Contains(x.On)).Select(x => $"{x.Name} hết hạn {x.On:dd/MM/yyyy}");
            ops.TellDriver(d.Id, NoticeKind.Account, title, string.Join("; ", list) + ". Hết hạn thì app không nhận đơn được.");
        }
        await db.SaveChangesAsync(stop);
    }
    private async Task Hooks(ShipDb db, Ops ops, CancellationToken stop)
    {
        var now = Clock.UtcNow;
        foreach (var h in await db.Hooks.Where(h => h.DoneAt == null && h.NextAt <= now).OrderBy(h => h.Id).Take(40).ToListAsync(stop))
        {
            var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == h.CustomerId, stop);
            if (c.WebhookUrl == "") { h.DoneAt = now; h.Error = "Shop đã tắt nhận tin."; continue; }
            try
            {
                var m = new HttpRequestMessage(HttpMethod.Post, c.WebhookUrl) { Content = new StringContent(h.Body, Encoding.UTF8, "application/json") };
                m.Headers.Add("X-ShipHub-Signature", Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(c.WebhookSecret), Encoding.UTF8.GetBytes(h.Body))));
                using var r = await http.CreateClient("hook").SendAsync(m, stop);
                r.EnsureSuccessStatusCode();
                (h.DoneAt, h.Error) = (Clock.UtcNow, "");
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                h.Error = ex.Message.Cut(500);
                if (++h.Tries >= 8) h.DoneAt = Clock.UtcNow; else h.NextAt = Clock.UtcNow.AddMinutes(Math.Pow(2, h.Tries));
            }
        }
        await db.SaveChangesAsync(stop);
    }
    /// <summary>Chỉ nối tới địa chỉ công cộng: shop không dùng webhook để chạm vào mạng nội bộ của máy chủ được.</summary>
    public static async ValueTask<Stream> ConnectPublic(SocketsHttpConnectionContext ctx, CancellationToken ct)
    {
        var ip = (await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct)).FirstOrDefault(IsPublic) ?? throw new HttpRequestException("Địa chỉ nhận tin không phải địa chỉ công cộng.");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try { await socket.ConnectAsync(ip, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); } catch { socket.Dispose(); throw; }
    }
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal) return false;
        if (ip.AddressFamily != AddressFamily.InterNetwork) return !ip.Equals(IPAddress.IPv6Any);
        var b = ip.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and <= 127 || b[0] == 198 && b[1] is 18 or 19);
    }
}
