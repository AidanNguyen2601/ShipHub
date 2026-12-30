using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;
using Ship.Api.Core;
using Ship.Api.Data;
using Ship.Api.Modules;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("vi-VN"); // số trong thông báo: 1.000.000
var builder = WebApplication.CreateBuilder(args);
var key = builder.Configuration["Jwt:Key"];
if (key is null || key.Length < 32) throw new InvalidOperationException("Cần cấu hình Jwt:Key từ 32 ký tự trở lên.");

builder.Services.AddDbContext<ShipDb>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Ship"), n => n.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
    .ConfigureWarnings(w => w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning)));
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.Services.AddScoped<Me>();
builder.Services.AddHttpClient("payhub");
builder.Services.AddSingleton<PayHubGate>();
builder.Services.AddScoped<Ops>();
builder.Services.AddSingleton<ReportDb>();
builder.Services.AddMemoryCache(o => o.SizeLimit = 50_000);
builder.Services.AddSingleton<IMap, MapService>();
builder.Services.AddHttpClient("map", c => { c.Timeout = TimeSpan.FromSeconds(5); c.DefaultRequestHeaders.UserAgent.ParseAdd(builder.Configuration["Map:UserAgent"] is { Length: > 0 } ua ? ua : "ShipHub/1.0"); });
builder.Services.AddHttpClient("hook", c => c.Timeout = TimeSpan.FromSeconds(10)).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, ConnectCallback = Keeper.ConnectPublic });
builder.Services.AddHttpClient("push", c => c.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
builder.Services.AddSingleton<PushGate>();
if (builder.Configuration["Jobs"] != "off") { builder.Services.AddHostedService<Pusher>(); builder.Services.AddHostedService<Matcher>(); builder.Services.AddHostedService<Keeper>(); }
if (builder.Configuration["Seed:DemoLive"] is "1" or "true") builder.Services.AddHostedService<Simulator>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    o.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
});
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 12 * 1024 * 1024);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (c, ct) => await c.HttpContext.Response.WriteAsJsonAsync(new { message = "Thao tác quá nhanh, vui lòng đợi một phút." }, ct);
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter("l" + c.Connection.RemoteIpAddress, _ => new FixedWindowRateLimiterOptions { PermitLimit = 90, Window = TimeSpan.FromMinutes(1) }));
    // Sau Docker mọi khách có thể chung một địa chỉ, nên giới hạn chung để rộng; đăng nhập có khóa riêng theo tài khoản.
    o.AddPolicy("public", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "", _ => new FixedWindowRateLimiterOptions { PermitLimit = 1500, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new() { ValidIssuer = "shiphub", ValidAudience = "shiphub", RoleClaimType = "role", IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), ClockSkew = TimeSpan.FromMinutes(1) };
    o.Events = new JwtBearerEvents
    {
        // Đối chiếu ở mỗi yêu cầu: khóa tài khoản, đổi mật khẩu có hiệu lực ngay.
        OnTokenValidated = async ctx =>
        {
            var sp = ctx.HttpContext.RequestServices;
            var (db, me, who) = (sp.GetRequiredService<ShipDb>(), sp.GetRequiredService<Me>(), ctx.Principal!);
            var (id, stamp) = (int.TryParse(who.FindFirst("uid")?.Value, out var n) ? n : 0, who.FindFirst("stamp")?.Value);
            me.Ip = Audits.Ip(ctx.HttpContext);
            if (who.IsInRole(Auth.Customer))
            {
                var c = await db.Customers.AsNoTracking().Where(x => x.Id == id && x.IsActive).Select(x => new { x.Stamp, x.Name }).FirstOrDefaultAsync();
                if (c?.Stamp.ToString() != stamp) { ctx.Fail("expired"); return; }
                (me.CustomerId, me.Shown) = (id, c!.Name);
                return;
            }
            if (who.IsInRole(Auth.Driver))
            {
                var d = await db.Drivers.AsNoTracking().Where(x => x.Id == id && x.IsActive).Select(x => new { x.Stamp, x.FullName }).FirstOrDefaultAsync();
                if (d?.Stamp.ToString() != stamp) { ctx.Fail("expired"); return; }
                (me.DriverId, me.Shown) = (id, d!.FullName);
                return;
            }
            var user = await db.Users.FindAsync(id);
            if (user is null || !user.IsActive || user.Stamp.ToString() != stamp || user.Role.ToString() != who.FindFirst("role")?.Value) { ctx.Fail("expired"); return; }
            me.User = user;
            me.Perms = await Perms.Of(db, user);
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);

var app = builder.Build();
using (var scope = app.Services.CreateScope()) await Seed.RunAsync(scope.ServiceProvider, app.Configuration, app.Logger);

app.UseResponseCompression();
app.Use((ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    return next(ctx);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.Use(Errors.Handle);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

PublicApi.Map(app.MapGroup("/api/public").AllowAnonymous().RequireRateLimiting("public"));
CustomerApi.Map(app.MapGroup("/api/me").RequireAuthorization(p => p.RequireRole(Auth.Customer)));
DriverApi.Map(app.MapGroup("/api/driver").RequireAuthorization(p => p.RequireRole(Auth.Driver)));
CustomerApi.MapOpen(app.MapGroup("/api/open").AllowAnonymous());

var api = app.MapGroup("/api").RequireAuthorization(p => p.RequireRole(Enum.GetNames<Role>()));
api.AddEndpointFilter(async (ctx, next) =>
{
    if (ctx.HttpContext.RequestServices.GetRequiredService<Me>().User.MustChangePassword && !ctx.HttpContext.Request.Path.StartsWithSegments("/api/auth")) throw new AppError("Hãy đổi mật khẩu trước khi sử dụng.", 403);
    return await next(ctx);
});
// Thao tác của nhân viên có thay đổi dữ liệu mà chưa tự ghi nhật ký vẫn được ghi, kèm giá trị trước và sau.
api.AddEndpointFilter(async (ctx, next) =>
{
    var http = ctx.HttpContext;
    if (!HttpMethods.IsGet(http.Request.Method))
    {
        var (me, db) = (http.RequestServices.GetRequiredService<Me>(), http.RequestServices.GetRequiredService<ShipDb>());
        db.Fallback = () => Audits.Default(http, me);
    }
    return await next(ctx);
});
Auth.MapStaff(api);
Setup.Map(api);
Desk.Map(api);
Drivers.Map(api);
Customers.Map(api);
Tickets.Map(api);
Notices.Map(api);
Money.Map(api);
Reports.Map(api);
Boards.Map(api);
Files.Map(api);
Audits.Map(api);
PayHubLink.Map(app);
app.MapHealthChecks("/health").AllowAnonymous();
app.Map("/api/{**rest}", () => Results.NotFound(new { message = "Không tìm thấy." })).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();
app.Run();

public partial class Program;
