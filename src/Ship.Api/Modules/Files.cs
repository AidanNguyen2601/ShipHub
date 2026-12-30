using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

/// <summary>
/// Ảnh lấy hàng, giao hàng, phí phát sinh, giấy tờ tài xế. Tên chủ sở hữu có dạng loại:số.
/// stop, toll, return, goods thuộc đơn; ticket thuộc khiếu nại; doc-… thuộc hồ sơ tài xế.
/// </summary>
public static class Files
{
    public static readonly string[] Docs = ["portrait", "citizen1", "citizen2", "license", "vehicle", "insurance", "plate"];
    private static readonly Dictionary<string, string> Types = new() { [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp" };
    private static string Folder(IConfiguration cfg) => cfg["Storage:Path"] is { Length: > 0 } p ? p : Path.Combine(AppContext.BaseDirectory, "files");
    private static string PathOf(IConfiguration cfg, Guid id) => Path.Combine(Folder(cfg), id.ToString("N"));

    private static async Task Reach(ShipDb db, Me me, string owner, bool write)
    {
        var parts = (owner ?? "").Split(':');
        AppError.If(parts.Length != 2 || !int.TryParse(parts[1], out _), "Đối tượng đính kèm không hợp lệ.");
        var (kind, id) = (parts[0], int.Parse(parts[1]));
        if (kind.StartsWith("doc-"))
        {
            if (!Docs.Contains(kind[4..])) throw AppError.NotFound("Giấy tờ");
            if (me.DriverId == id) { AppError.If(write && await db.Drivers.AnyAsync(d => d.Id == id && d.Status == DriverStatus.Active), "Hồ sơ đã duyệt. Hãy nhờ bộ phận tài xế mở lại để cập nhật giấy tờ."); return; }
            if (!me.Is(Role.DriverCare, Role.Operations) || !await db.Drivers.Mine(me).AnyAsync(d => d.Id == id)) throw AppError.NotFound("Giấy tờ");
            return;
        }
        if (kind == "ticket")
        {
            if (me.Id is not null) { await me.Ticket(db, id); return; }
            if (!await db.Tickets.AnyAsync(t => t.Id == id && (t.CustomerId == me.CustomerId && me.CustomerId != null || t.DriverId == me.DriverId && me.DriverId != null))) throw AppError.NotFound("Khiếu nại");
            return;
        }
        var order = kind switch
        {
            "stop" => await db.Stops.Where(s => s.Id == id).Select(s => (int?)s.OrderId).FirstOrDefaultAsync(),
            "toll" => await db.TollFees.Where(s => s.Id == id).Select(s => (int?)s.OrderId).FirstOrDefaultAsync(),
            "return" or "goods" => id, _ => null
        };
        var o = await db.Orders.AsNoTracking().Where(x => x.Id == order).Select(x => new { x.CustomerId, x.Trip!.DriverId, x.Status, x.RegionId }).FirstOrDefaultAsync();
        var mine = o is not null && (me.Id is not null && me.Sees(o.RegionId) || o.CustomerId == me.CustomerId && me.CustomerId is not null && (!write || kind == "goods") || o.DriverId == me.DriverId && me.DriverId is not null);
        if (!mine) throw AppError.NotFound("Đơn");
        // Bằng chứng giao hàng không thêm bớt sau khi đơn đóng.
        AppError.If(write && me.Id is null && o!.Status is OrderStatus.Completed or OrderStatus.Cancelled, "Đơn đã đóng, không thêm ảnh được.");
    }
    public static IResult Send(IConfiguration cfg, StoredFile f) => Results.File(PathOf(cfg, f.Id), f.ContentType);
    public static async Task<object> Store(ShipDb db, IConfiguration cfg, string owner, IFormFile file)
    {
        AppError.If(file.Length is 0 or > 10 * 1024 * 1024, "Ảnh tối đa 10 MB.");
        if (!Types.TryGetValue(Path.GetExtension(file.FileName).ToLowerInvariant(), out var type)) throw new AppError("Chỉ nhận ảnh JPG, PNG hoặc WebP.");
        AppError.If(await db.Files.CountAsync(f => f.Owner == owner) >= 10, "Mỗi mục tối đa 10 ảnh.");
        var f = new StoredFile { Id = Guid.NewGuid(), Owner = owner, Name = Path.GetFileName(file.FileName).Cut(200), ContentType = type, Size = file.Length, At = Clock.UtcNow };
        Directory.CreateDirectory(Folder(cfg));
        await using (var s = File.Create(PathOf(cfg, f.Id))) await file.CopyToAsync(s);
        db.Files.Add(f);
        await db.SaveChangesAsync();
        return new { f.Id, f.Name, f.Owner, f.At };
    }
    /// <summary>Dùng chung cho nhân viên, tài xế và khách; quyền xét theo người gọi.</summary>
    public static void Map(RouteGroupBuilder g)
    {
        g.MapGet("/files", async (string owner, ShipDb db, Me me) => { await Reach(db, me, owner, false); return await db.Files.Where(f => f.Owner == owner).OrderBy(f => f.At).Select(f => new { f.Id, f.Name, f.Owner, f.At }).ToListAsync(); });
        g.MapGet("/files/{id:guid}", async (Guid id, ShipDb db, Me me, IConfiguration cfg) =>
        {
            var f = await db.Files.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Ảnh");
            await Reach(db, me, f.Owner, false);
            return Send(cfg, f);
        });
        g.MapPost("/files", async (string owner, IFormFile file, ShipDb db, Me me, IConfiguration cfg) => { await Reach(db, me, owner, true); return await Store(db, cfg, owner, file); }).DisableAntiforgery();
        g.MapDelete("/files/{id:guid}", async (Guid id, ShipDb db, Me me, IConfiguration cfg) =>
        {
            var f = await db.Files.FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound("Ảnh");
            await Reach(db, me, f.Owner, true);
            if (me.Id is not null && !f.Owner.StartsWith("doc-") && !me.Is(Role.Operations)) throw AppError.Forbidden();
            db.Files.Remove(f);
            await db.SaveChangesAsync();
            File.Delete(PathOf(cfg, id));
        });
    }
}
