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
public record UserReq(string? UserName, string? FullName, Role Role, List<int>? RegionIds = null, string? Phone = null, bool IsActive = true);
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
    private static async Task<object> SignIn(LoginReq r, ShipDb db, IConfiguration cfg)
    {
        var l = await Find(db, r.As, r.UserName);
        if (l is { LockedUntil: { } until } && until > DateTimeOffset.UtcNow) throw new AppError("Tài khoản tạm khóa do nhập sai nhiều lần. Thử lại sau 15 phút.", 429);
        if (l is null || !l.IsActive || !Passwords.Check(l, r.Password ?? ""))
        {
            if (l is not null && ++l.FailedLogins >= 5) (l.LockedUntil, l.FailedLogins) = (DateTimeOffset.UtcNow.AddMinutes(15), 0);
            await db.SaveChangesAsync();
            throw new AppError(l is { IsActive: false } && Passwords.Check(l, r.Password ?? "") ? "Tài khoản đang bị khóa. Hãy liên hệ tổng đài." : r.As is null or "staff" ? "Sai tên đăng nhập hoặc mật khẩu." : "Sai số điện thoại hoặc mật khẩu.", 401);
        }
        (l.FailedLogins, l.LockedUntil) = (0, null);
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
        g.MapPost("/login", (LoginReq r, ShipDb db, IConfiguration cfg) => SignIn(r, db, cfg)).RequireRateLimiting("login");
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
        api.MapGet("/auth/me", async (Me me, ShipDb db, Ops ops) => new
        {
            user = new { me.User.Id, me.User.UserName, me.User.FullName, me.User.Role, me.User.RegionIds, me.User.MustChangePassword }, today = Clock.Today, supportLimit = (await ops.Set()).SupportLimit,
            regions = await db.Regions.Where(r => r.IsActive && (me.User.RegionIds.Count == 0 || me.User.RegionIds.Contains(r.Id))).OrderBy(r => r.Id).ToListAsync(), vehicles = await db.VehicleTypes.OrderBy(v => v.SortOrder).ToListAsync()
        });
        api.MapPost("/auth/change-password", (ChangePasswordReq r, Me me, ShipDb db, IConfiguration cfg) => Change(r, me.User, db, cfg));

        // Người bị giới hạn khu vực không cấp được tài khoản, để không tự mở rộng vùng của mình qua người khác.
        var g = api.MapGroup("/users").Allow().WholeCompany();
        static void Fill(Me me, User u, UserReq r)
        {
            if (u.Role == Role.Admin && me.User.Role != Role.Admin || r.Role == Role.Admin && me.User.Role != Role.Admin) throw AppError.Forbidden();
            (u.FullName, u.Phone, u.Role, u.RegionIds, u.IsActive) = (r.FullName.Need("họ tên", 100), r.Phone.Cut(20), r.Role, r.RegionIds?.Distinct().ToList() ?? [], r.IsActive);
        }
        g.MapGet("/", async (ShipDb db) => await db.Users.OrderBy(u => u.UserName).Select(u => new { u.Id, u.UserName, u.FullName, u.Phone, u.Role, u.RegionIds, u.IsActive }).ToListAsync());
        g.MapPost("/", (UserReq r, Me me, Ops ops) => ops.Run(async () =>
        {
            var password = Passwords.Generate();
            var u = new User { UserName = r.UserName.Need("tên đăng nhập", 50).ToLowerInvariant(), MustChangePassword = true, Role = r.Role };
            AppError.If(await ops.Db.Users.AnyAsync(x => x.UserName == u.UserName), "Tên đăng nhập đã có.");
            Fill(me, u, r);
            Passwords.Set(u, password);
            ops.Db.Users.Add(u);
            ops.Log("Tạo tài khoản", $"{u.UserName} ({u.Role})");
            return new Credential(u.UserName, u.FullName, password);
        }));
        g.MapPut("/{id:int}", (int id, UserReq r, Me me, Ops ops) => ops.Run(async () =>
        {
            var u = await ops.Db.Users.FindAsync(id) ?? throw AppError.NotFound("Người dùng");
            AppError.If(u.Id == me.Id && (!r.IsActive || r.Role != u.Role), "Không thể tự khóa hoặc tự đổi vai trò của mình.");
            ops.Log("Sửa tài khoản", $"{u.UserName}: {u.Role} → {r.Role}, {(r.IsActive ? "hoạt động" : "khóa")}");
            Fill(me, u, r);
        }));
        g.MapPost("/{id:int}/reset-password", (int id, Me me, Ops ops) => ops.Run(async () =>
        {
            var u = await ops.Db.Users.FindAsync(id) ?? throw AppError.NotFound("Người dùng");
            if (u.Role == Role.Admin && me.User.Role != Role.Admin) throw AppError.Forbidden();
            return Reset(ops, u, u.UserName, u.FullName);
        }));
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
