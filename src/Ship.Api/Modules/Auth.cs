using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public record LoginReq(string? UserName, string? Password, string? As = null);
public record ChangePasswordReq(string? Current, string? New);
/// <summary>GroupIds, Grants, Denies để trống là giữ nguyên; tài khoản mới chưa chọn nhóm thì vào nhóm hệ thống của vai trò.</summary>
public record UserReq(string? UserName, string? FullName, Role Role, List<int>? RegionIds = null, string? Phone = null, bool IsActive = true, List<int>? GroupIds = null, List<string>? Grants = null, List<string>? Denies = null);
public record GroupReq(string? Name, string? Note, List<string>? Perms);
public record SignUpReq(string? Phone, string? Name, string? Password, CustomerKind Kind = CustomerKind.Person);
public record DriverSignUp(string? Phone, string? FullName, string? Password, int RegionId, int VehicleTypeId, string? Plate, string? VehicleName);
/// <summary>Tài khoản vừa cấp; mật khẩu chỉ hiển thị một lần.</summary>
public record Credential(string UserName, string FullName, string Password);

/// <summary>Đăng nhập cho nhân viên, khách và tài xế. Khóa 15 phút sau 5 lần sai.</summary>
public static class Auth
{
    public const string Customer = "Customer", Driver = "Driver";
    private static string Token(IConfiguration cfg, Login l) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = "shiphub", Audience = "shiphub", Expires = DateTime.UtcNow.Add(l is User ? TimeSpan.FromHours(12) : TimeSpan.FromDays(30)),
        Subject = new ClaimsIdentity([new("uid", l.Id.ToString()), new("role", l is User u ? u.Role.ToString() : l is Data.Driver ? Driver : Customer), new("stamp", l.Stamp.ToString())]),
        SigningCredentials = new(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!)), SecurityAlgorithms.HmacSha256)
    });
    private static async Task<Login?> Find(ShipDb db, string? kind, string? name)
    {
        if (kind is null or "staff") { name = (name ?? "").Trim().ToLowerInvariant(); return await db.Users.FirstOrDefaultAsync(x => x.UserName == name); }
        var phone = name.Phone();
        return kind == "driver" ? await db.Drivers.FirstOrDefaultAsync(x => x.Phone == phone) : await db.Customers.FirstOrDefaultAsync(x => x.Phone == phone);
    }
    private static async Task<object> SignIn(LoginReq r, ShipDb db, IConfiguration cfg, HttpContext http)
    {
        var kind = r.As is null or "staff" ? "staff" : r.As;
        var l = await Find(db, r.As, r.UserName);
        var typed = r.UserName.Cut(100);
        if (l is { LockedUntil: { } until } && until > DateTimeOffset.UtcNow)
        {
            Audits.Login(db, http, Audits.WhileLocked, l, typed, kind);
            await db.SaveChangesAsync();
            throw new AppError("Tài khoản tạm khóa do nhập sai nhiều lần. Thử lại sau 15 phút.", 429);
        }
        if (l is null || !l.IsActive || !Passwords.Check(l, r.Password ?? ""))
        {
            var why = l is null ? "Không có tài khoản này" : !l.IsActive && Passwords.Check(l, r.Password ?? "") ? "Tài khoản đã bị khóa" : "Sai mật khẩu";
            if (l is not null && ++l.FailedLogins >= 5) { (l.LockedUntil, l.FailedLogins) = (DateTimeOffset.UtcNow.AddMinutes(15), 0); why += ", tạm khóa 15 phút"; }
            Audits.Login(db, http, Audits.Failed, l, typed, kind, why);
            await db.SaveChangesAsync();
            throw new AppError(l is { IsActive: false } && Passwords.Check(l, r.Password ?? "") ? "Tài khoản đang bị khóa. Hãy liên hệ tổng đài." : r.As is null or "staff" ? "Sai tên đăng nhập hoặc mật khẩu." : "Sai số điện thoại hoặc mật khẩu.", 401);
        }
        (l.FailedLogins, l.LockedUntil) = (0, null);
        Audits.Login(db, http, Audits.SignedIn, l, typed, kind);
        await db.SaveChangesAsync();
        return new { token = Token(cfg, l), kind = l is User ? "staff" : l is Data.Driver ? "driver" : "customer", mustChange = l is User { MustChangePassword: true } };
    }
    private static async Task<object> Change(ChangePasswordReq r, Login l, ShipDb db, IConfiguration cfg)
    {
        AppError.If(!Passwords.Check(l, r.Current ?? ""), "Mật khẩu hiện tại không đúng.");
        AppError.If(r.Current == r.New, "Mật khẩu mới phải khác mật khẩu cũ.");
        Passwords.Set(l, r.New ?? "");
        if (l is User u) u.MustChangePassword = false;
        await db.SaveChangesAsync();
        return new { token = Token(cfg, l) };
    }

    public static void MapPublic(RouteGroupBuilder g)
    {
        g.MapPost("/login", (LoginReq r, ShipDb db, IConfiguration cfg, HttpContext http) => SignIn(r, db, cfg, http)).RequireRateLimiting("login");
        g.MapPost("/signup", async (SignUpReq r, Ops ops, IConfiguration cfg) => await ops.Run(async () =>
        {
            var c = new Customer { Phone = r.Phone.Phone(), Name = r.Name.Need("họ tên hoặc tên shop", 100), Kind = r.Kind == CustomerKind.Company ? CustomerKind.Shop : r.Kind, CreatedAt = Clock.UtcNow };
            AppError.If(await ops.Db.Customers.AnyAsync(x => x.Phone == c.Phone), "Số điện thoại này đã có tài khoản. Hãy đăng nhập.");
            Passwords.Set(c, r.Password ?? "");
            ops.Db.Customers.Add(c);
            await ops.Db.SaveChangesAsync();
            ops.OpenAccounts(null, c);
            return new { token = Token(cfg, c), kind = "customer" };
        }));
        g.MapPost("/driver-signup", async (DriverSignUp r, Ops ops, IConfiguration cfg) => await ops.Run(async () =>
        {
            var d = await Drivers.Create(ops, r);
            return new { token = Token(cfg, d), kind = "driver" };
        }));
    }
    public static void MapStaff(RouteGroupBuilder api)
    {
        api.MapGet("/auth/me", async (Me me, ShipDb db, Ops ops, IConfiguration cfg) => new
        {
            user = new { me.User.Id, me.User.UserName, me.User.FullName, me.User.Role, me.User.RegionIds, me.User.MustChangePassword }, perms = me.Perms.Order(), today = Clock.Today, supportLimit = (await ops.Set()).SupportLimit, demo = cfg["Seed:DemoPassword"] is { Length: >= 8 },
            regions = await db.Regions.Where(r => r.IsActive && (me.User.RegionIds.Count == 0 || me.User.RegionIds.Contains(r.Id))).OrderBy(r => r.Id).ToListAsync(), vehicles = await db.VehicleTypes.OrderBy(v => v.SortOrder).ToListAsync()
        });
        api.MapPost("/auth/change-password", (ChangePasswordReq r, Me me, ShipDb db, IConfiguration cfg) => Change(r, me.User, db, cfg));

        // Người bị giới hạn khu vực không cấp được tài khoản, để không tự mở rộng vùng của mình qua người khác.
        var g = api.MapGroup("/users").Need("users.manage").WholeCompany();
        static async Task Fill(Ops ops, User u, UserReq r)
        {
            var me = ops.Me;
            if (u.Role == Role.Admin && me.User.Role != Role.Admin || r.Role == Role.Admin && me.User.Role != Role.Admin) throw AppError.Forbidden();
            var self = u.Id != 0 && u.Id == me.Id;
            var groups = r.GroupIds?.Distinct().ToList() ?? (u.Id == 0 && Perms.GroupOf(ops.Db, r.Role) is { } first ? [first] : u.GroupIds);
            var (grants, denies) = (r.Grants is null ? u.Grants : Perms.Clean(r.Grants), r.Denies is null ? u.Denies : Perms.Clean(r.Denies));
            AppError.If(groups.Count > 0 && await ops.Db.PermGroups.CountAsync(x => groups.Contains(x.Id)) != groups.Count, "Có nhóm quyền không tồn tại.");
            AppError.If(self && (!groups.Order().SequenceEqual(u.GroupIds.Order()) || !grants.Order().SequenceEqual(u.Grants.Order()) || !denies.Order().SequenceEqual(u.Denies.Order())), "Không thể tự đổi quyền của mình.");
            await Guard(ops, u, new User { Role = r.Role, GroupIds = groups, Grants = grants, Denies = denies });
            (u.FullName, u.Phone, u.Role, u.RegionIds, u.IsActive, u.GroupIds, u.Grants, u.Denies) = (r.FullName.Need("họ tên", 100), r.Phone.Cut(20), r.Role, r.RegionIds?.Distinct().ToList() ?? [], r.IsActive, groups, grants, denies);
        }
        g.MapGet("/", async (ShipDb db) =>
        {
            var groups = await db.PermGroups.AsNoTracking().ToListAsync();
            var users = await db.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync();
            return users.Select(u => new { u.Id, u.UserName, u.FullName, u.Phone, u.Role, u.RegionIds, u.IsActive, u.GroupIds, u.Grants, u.Denies, Perms = Effective(groups, u).Order() });
        });
        g.MapPost("/", (UserReq r, Ops ops) => ops.Run(async () =>
        {
            var password = Passwords.Generate();
            var u = new User { UserName = r.UserName.Need("tên đăng nhập", 50).ToLowerInvariant(), MustChangePassword = true, Role = r.Role };
            AppError.If(await ops.Db.Users.AnyAsync(x => x.UserName == u.UserName), "Tên đăng nhập đã có.");
            await Fill(ops, u, r);
            Passwords.Set(u, password);
            ops.Db.Users.Add(u);
            ops.Log("Tạo tài khoản", $"{u.UserName} ({u.Role}), nhóm {string.Join(", ", u.GroupIds)}");
            return new Credential(u.UserName, u.FullName, password);
        }));
        g.MapPut("/{id:int}", (int id, UserReq r, Me me, Ops ops) => ops.Run(async () =>
        {
            var u = await ops.Db.Users.FindAsync(id) ?? throw AppError.NotFound("Người dùng");
            AppError.If(u.Id == me.Id && (!r.IsActive || r.Role != u.Role), "Không thể tự khóa hoặc tự đổi vai trò của mình.");
            var before = $"{u.Role}, nhóm [{string.Join(", ", u.GroupIds)}], cấp [{string.Join(", ", u.Grants)}], thu hồi [{string.Join(", ", u.Denies)}]";
            await Fill(ops, u, r);
            ops.Log("Sửa tài khoản", $"{u.UserName}: {before} → {u.Role}, nhóm [{string.Join(", ", u.GroupIds)}], cấp [{string.Join(", ", u.Grants)}], thu hồi [{string.Join(", ", u.Denies)}], {(r.IsActive ? "hoạt động" : "khóa")}");
        }));
        g.MapPost("/{id:int}/reset-password", (int id, Me me, Ops ops) => ops.Run(async () =>
        {
            var u = await ops.Db.Users.FindAsync(id) ?? throw AppError.NotFound("Người dùng");
            if (u.Role == Role.Admin && me.User.Role != Role.Admin) throw AppError.Forbidden();
            await Guard(ops, u, null);
            return Reset(ops, u, u.UserName, u.FullName);
        }));

        // ---------- Nhóm quyền ----------
        api.MapGet("/perms", () => Perms.All.Select(p => new { p.Key, p.Feature, p.Action })).Need("users.manage");
        var pg = api.MapGroup("/groups").Need("users.manage").WholeCompany();
        pg.MapGet("/", async (ShipDb db) =>
        {
            var used = (await db.Users.Select(u => u.GroupIds).ToListAsync()).SelectMany(x => x).GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count());
            return (await db.PermGroups.AsNoTracking().OrderBy(x => x.System == null).ThenBy(x => x.Id).ToListAsync()).Select(x => new { x.Id, x.Name, x.Note, x.Perms, x.Everything, x.System, Users = used.GetValueOrDefault(x.Id) });
        });
        async Task<object> SaveGroup(int id, GroupReq r, Ops ops) => await ops.Run(async () =>
        {
            var x = id == 0 ? new PermGroup() : await ops.Db.PermGroups.FirstOrDefaultAsync(a => a.Id == id) ?? throw AppError.NotFound("Nhóm quyền");
            var name = r.Name.Need("tên nhóm", 60);
            AppError.If(await ops.Db.PermGroups.AnyAsync(a => a.Name == name && a.Id != id), "Tên nhóm đã có.");
            // Nhóm có mọi quyền giữ nguyên quyền; chỉ đổi tên và ghi chú.
            var perms = x.Everything ? x.Perms : Perms.Clean(r.Perms);
            var me = ops.Me;
            if (me.User.Role != Role.Admin)
            {
                if (x.Everything || x.Perms.Any(p => !me.Perms.Contains(p))) throw new AppError("Nhóm này có quyền bạn không có, bạn không sửa được.", 403);
                if (perms.FirstOrDefault(p => !me.Perms.Contains(p)) is { } over) throw new AppError($"Bạn không có quyền {Label(over)} nên không cấp được cho nhóm.", 403);
            }
            var (added, removed) = (perms.Except(x.Perms).ToList(), x.Perms.Except(perms).ToList());
            (x.Name, x.Note, x.Perms) = (name, r.Note.Cut(300), perms);
            if (id == 0) ops.Db.PermGroups.Add(x);
            await ops.Db.SaveChangesAsync();
            ops.Log(id == 0 ? "Thêm nhóm quyền" : "Sửa nhóm quyền", $"{x.Name}: thêm [{string.Join(", ", added)}], bỏ [{string.Join(", ", removed)}]");
            return new { x.Id };
        });
        pg.MapPost("/", (GroupReq r, Ops ops) => SaveGroup(0, r, ops));
        pg.MapPut("/{id:int}", (int id, GroupReq r, Ops ops) => SaveGroup(id, r, ops));
        pg.MapDelete("/{id:int}", (int id, Ops ops) => ops.Run(async () =>
        {
            var x = await ops.Db.PermGroups.FirstOrDefaultAsync(a => a.Id == id) ?? throw AppError.NotFound("Nhóm quyền");
            AppError.If(x.System is not null, "Nhóm hệ thống không xóa được; có thể bỏ bớt quyền của nhóm.");
            var n = (await ops.Db.Users.Select(u => u.GroupIds).ToListAsync()).Count(l => l.Contains(id));
            AppError.If(n > 0, $"Còn {n} người trong nhóm. Chuyển họ sang nhóm khác trước khi xóa.");
            if (ops.Me.User.Role != Role.Admin && (x.Everything || x.Perms.Any(p => !ops.Me.Perms.Contains(p)))) throw new AppError("Nhóm này có quyền bạn không có, bạn không xóa được.", 403);
            ops.Db.PermGroups.Remove(x);
            ops.Log("Xóa nhóm quyền", x.Name);
        }));
    }
    private static string Label(string key) => Perms.All.FirstOrDefault(p => p.Key == key) is { } p ? $"\"{p.Feature}: {p.Action}\"" : key;
    private static HashSet<string> Effective(List<PermGroup> groups, User u) => u.Role == Role.Admin ? [.. Perms.Keys] : Perms.Resolve(groups.Any(g => g.Everything && u.GroupIds.Contains(g.Id)), groups.Where(g => u.GroupIds.Contains(g.Id)).SelectMany(g => g.Perms), u.Grants, u.Denies);
    /// <summary>
    /// Chống tự nâng quyền: người không phải Quản trị chỉ sửa được người có quyền không vượt quá mình,
    /// và chỉ cấp được những quyền mình đang có.
    /// </summary>
    private static async Task Guard(Ops ops, User target, User? next)
    {
        var me = ops.Me;
        if (me.User.Role == Role.Admin) return;
        var groups = await ops.Db.PermGroups.AsNoTracking().ToListAsync();
        if (target.Id != 0 && target.Id != me.Id && Effective(groups, target).FirstOrDefault(p => !me.Perms.Contains(p)) is { } has) throw new AppError($"Người này có quyền {Label(has)} mà bạn không có, bạn không sửa được.", 403);
        if (next is not null && Effective(groups, next).FirstOrDefault(p => !me.Perms.Contains(p)) is { } over) throw new AppError($"Bạn không có quyền {Label(over)} nên không cấp được.", 403);
    }
    public static Credential Reset(Ops ops, Login l, string name, string full)
    {
        var password = Passwords.Generate();
        Passwords.Set(l, password);
        if (l is User u) u.MustChangePassword = true;
        // Máy của người cũ không nhận tin nữa cho tới khi đăng nhập lại.
        if (l is not User) { var devices = l is Driver ? ops.Db.Devices.Where(d => d.DriverId == l.Id) : ops.Db.Devices.Where(d => d.CustomerId == l.Id); ops.Db.Devices.RemoveRange(devices); }
        ops.Log("Cấp lại mật khẩu", name);
        return new(name, full, password);
    }
    public static void MapSelf(RouteGroupBuilder g) => g.MapPost("/change-password", async (ChangePasswordReq r, Me me, ShipDb db, IConfiguration cfg) =>
        await Change(r, me.DriverId is { } d ? await db.Drivers.FirstAsync(x => x.Id == d) : await db.Customers.FirstAsync(x => x.Id == me.CustomerId), db, cfg));
}
