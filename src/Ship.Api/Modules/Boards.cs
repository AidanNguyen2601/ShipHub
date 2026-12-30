using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record ReportReq(string? Name, string? Group, string? Note, string? Sql, string? Chart, string? X, string? Y);
public record TryReq(string? Sql, DateOnly From, DateOnly To, int? Region);
public record BoardReq(List<Widget>? Widgets);

/// <summary>Danh sách báo cáo (chuẩn và động) và bảng điều khiển gắn widget.</summary>
public static class Boards
{
    private static readonly HashSet<string> Charts = ["table", "columns", "bars", "number"];
    private static readonly HashSet<string> Kinds = ["stats", "todo", "days", "hours", "report"];
    private static readonly HashSet<string> Periods = ["today", "7d", "30d", "month", "lastmonth"];
    private static readonly HashSet<int> Widths = [3, 4, 6, 8, 12];

    /// <summary>Bảng có sẵn khi chưa ai đặt: số liệu hôm nay, việc cần làm, hai biểu đồ đơn, hai báo cáo chuẩn.</summary>
    public static readonly List<Widget> First =
    [
        new("a", "stats", 12), new("b", "todo", 12), new("c", "days", 6), new("d", "hours", 6),
        new("e", "report", 8, "s-revenue-day", "columns", "month"), new("f", "report", 4, "s-orders-status", "bars", "7d"),
    ];

    /// <summary>Khu vực đưa vào @regions: khu vực đã chọn, hoặc vùng dữ liệu của người xem.</summary>
    private static int[] Regions(Me me, int? region) => me.Region(region) is { } r ? [r] : [.. me.User.RegionIds];
    private static void Range(DateOnly from, DateOnly to) => AppError.If(to < from || to.DayNumber - from.DayNumber > 400, "Khoảng ngày không hợp lệ.");
    private static bool Sees(Me me, StandardReport r) => me.Can(r.Perm) && (!r.Whole || !me.Limited());
    private static bool Writer(Me me) => me.Can("reports.sql") && !me.Limited();
    private static object Show(StandardReport r, bool sql) => new { r.Id, r.Group, r.Name, r.Note, r.Chart, r.X, r.Y, Sql = sql ? r.Sql : null, standard = true };
    private static object Show(ReportDef r, bool sql) => new { Id = r.Id.ToString(), Group = r.Group == "" ? "Báo cáo tự tạo" : r.Group, r.Name, r.Note, r.Chart, r.X, r.Y, Sql = sql ? r.Sql : null, standard = false, r.At };

    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/reports").Need("reports.view");
        g.MapGet("/list", async (ShipDb db, Me me, ReportDb rdb) =>
        {
            var w = Writer(me);
            // Báo cáo động đọc thẳng mọi khu vực nên người bị giới hạn khu vực không xem được.
            var saved = me.Limited() ? new List<ReportDef>() : await db.ReportDefs.AsNoTracking().OrderBy(r => r.Group).ThenBy(r => r.Name).ToListAsync();
            return new { standard = StandardReports.All.Where(r => Sees(me, r)).Select(r => Show(r, w)), saved = saved.Select(r => Show(r, w)), canSql = w, canSaved = !me.Limited(), problem = rdb.Problem };
        });
        g.MapGet("/run/{id}", async (string id, DateOnly from, DateOnly to, int? region, ShipDb db, Me me, ReportDb rdb, HttpContext http) =>
        {
            Range(from, to);
            var regions = Regions(me, region);
            if (StandardReports.Find(id) is { } s)
            {
                if (!Sees(me, s)) throw AppError.Forbidden();
                return new { report = Show(s, Writer(me)), result = await rdb.Run(s.Sql, from, to, s.Whole ? [] : regions, http.RequestAborted) };
            }
            if (!int.TryParse(id, out var n)) throw AppError.NotFound("Báo cáo");
            me.Whole();
            var r = await db.ReportDefs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == n) ?? throw AppError.NotFound("Báo cáo");
            return new { report = Show(r, Writer(me)), result = await rdb.Run(r.Sql, from, to, regions, http.RequestAborted) };
        });

        var sq = g.MapGroup("").Need("reports.sql").WholeCompany();
        sq.MapGet("/schema", (ReportDb rdb, HttpContext http) => rdb.Schema(http.RequestAborted));
        sq.MapPost("/try", async (TryReq r, Me me, ReportDb rdb, HttpContext http) => { Range(r.From, r.To); return await rdb.Run(r.Sql ?? "", r.From, r.To, Regions(me, r.Region), http.RequestAborted); });
        async Task<object> Save(int id, ReportReq r, Ops ops) => await ops.Run(async () =>
        {
            var x = id == 0 ? new ReportDef { UserId = ops.Me.Id } : await ops.Db.ReportDefs.FirstOrDefaultAsync(a => a.Id == id) ?? throw AppError.NotFound("Báo cáo");
            var name = r.Name.Need("tên báo cáo", 120);
            AppError.If(await ops.Db.ReportDefs.AnyAsync(a => a.Name == name && a.Id != id) || StandardReports.All.Any(s => s.Name == name), "Tên báo cáo đã có.");
            ReportDb.Check(r.Sql ?? "");
            AppError.If(!Charts.Contains(r.Chart ?? ""), "Cách hiển thị không hợp lệ.");
            (x.Name, x.Group, x.Note, x.Sql, x.Chart, x.X, x.Y, x.At) = (name, r.Group.Cut(60), r.Note.Cut(1000), r.Sql!.Trim(), r.Chart!, r.X.Cut(100), r.Y.Cut(100), Clock.UtcNow);
            if (id == 0) ops.Db.ReportDefs.Add(x);
            await ops.Db.SaveChangesAsync();
            ops.Log(id == 0 ? "Thêm báo cáo động" : "Sửa báo cáo động", x.Name);
            return new { Id = x.Id.ToString() };
        });
        sq.MapPost("/saved", (ReportReq r, Ops ops) => Save(0, r, ops));
        sq.MapPut("/saved/{id:int}", (int id, ReportReq r, Ops ops) => Save(id, r, ops));
        sq.MapDelete("/saved/{id:int}", (int id, Ops ops) => ops.Run(async () =>
        {
            var x = await ops.Db.ReportDefs.FirstOrDefaultAsync(a => a.Id == id) ?? throw AppError.NotFound("Báo cáo");
            ops.Db.ReportDefs.Remove(x);
            ops.Log("Xóa báo cáo động", x.Name);
        }));

        // Bảng điều khiển: của riêng mỗi người, chưa đặt thì dùng bảng mặc định của công ty.
        api.MapGet("/board", async (ShipDb db, Me me) =>
        {
            var boards = await db.Boards.AsNoTracking().Where(b => b.UserId == me.Id || b.UserId == null).ToListAsync();
            var mine = boards.FirstOrDefault(b => b.UserId != null);
            return new { widgets = (mine ?? boards.FirstOrDefault(b => b.UserId == null))?.Widgets ?? First, mine = mine is not null, canDefault = me.Can("users.manage") };
        });
        api.MapPut("/board", (BoardReq r, ShipDb db, Me me) => Put(db, me.Id, r.Widgets));
        api.MapDelete("/board", async (ShipDb db, Me me) => { await db.Boards.Where(b => b.UserId == me.Id).ExecuteDeleteAsync(); return Results.NoContent(); });
        var d = api.MapGroup("/board/default").Need("users.manage");
        d.MapPut("", (BoardReq r, ShipDb db, Ops ops) => ops.Run(async () => { await Put(db, null, r.Widgets); ops.Log("Đặt bảng điều khiển mặc định", $"{r.Widgets?.Count} ô"); }));
        d.MapDelete("", (ShipDb db, Ops ops) => ops.Run(async () => { await db.Boards.Where(b => b.UserId == null).ExecuteDeleteAsync(); ops.Log("Bỏ bảng điều khiển mặc định", "Về bảng có sẵn"); }));
    }

    private static async Task<IResult> Put(ShipDb db, int? user, List<Widget>? widgets)
    {
        var list = Clean(widgets);
        var b = await db.Boards.FirstOrDefaultAsync(x => x.UserId == user);
        if (b is null) db.Boards.Add(b = new Board { UserId = user });
        (b.Widgets, b.At) = (list, Clock.UtcNow);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }
    public static List<Widget> Clean(List<Widget>? widgets)
    {
        var list = widgets ?? [];
        AppError.If(list.Count > 30, "Bảng điều khiển có tối đa 30 ô.");
        AppError.If(list.Select(x => x.Id).Distinct().Count() != list.Count, "Mã ô bị trùng.");
        foreach (var x in list)
        {
            AppError.If(string.IsNullOrWhiteSpace(x.Id) || x.Id.Length > 40, "Mã ô không hợp lệ.");
            AppError.If(!Kinds.Contains(x.Kind) || !Widths.Contains(x.W), "Loại hoặc độ rộng ô không hợp lệ.");
            if (x.Kind != "report") continue;
            AppError.If(string.IsNullOrWhiteSpace(x.Report) || x.Report.Length > 40, "Ô báo cáo cần chọn báo cáo.");
            AppError.If(x.View is not null && !Charts.Contains(x.View) || x.Period is not null && !Periods.Contains(x.Period), "Cách hiển thị hoặc khoảng ngày không hợp lệ.");
        }
        return [.. list.Select(x => x with { Title = x.Title?.Trim() is { Length: > 0 } t ? t.Cut(100) : null })];
    }
}
