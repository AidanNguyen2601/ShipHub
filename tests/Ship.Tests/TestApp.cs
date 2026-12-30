using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ship.Api.Core;
using Ship.Api.Data;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Ship.Tests;

/// <summary>Chạy trên PostgreSQL thật. Đặt TEST_PG nếu máy chủ khác mặc định; mỗi lần chạy dùng một CSDL riêng rồi xóa.</summary>
public class App : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "Demo@12345";
    private readonly string _cs = (Environment.GetEnvironmentVariable("TEST_PG") ?? "Host=localhost;Username=resort;Password=resort") + $";Database=ship_test_{Guid.NewGuid():N}";
    private readonly Dictionary<string, HttpClient> _clients = [];

    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseSetting("ConnectionStrings:Ship", _cs);
        b.UseSetting("Jwt:Key", "test-key-test-key-test-key-test-key-1234");
        b.UseSetting("Seed:AdminPassword", Password);
        b.UseSetting("Seed:DemoPassword", Password);
        b.UseSetting("Seed:DemoDays", "3");
        b.UseSetting("Jobs", "off");
        b.UseSetting("Storage:Path", Path.Combine(Path.GetTempPath(), "ship-test"));
        b.ConfigureTestServices(s => s.AddSingleton<IMap, GuessMap>());
    }
    /// <summary>Nhân viên theo tên; khách và tài xế theo số điện thoại.</summary>
    public async Task<HttpClient> As(string user, string kind = "staff")
    {
        if (_clients.TryGetValue(kind + user, out var c)) return c;
        c = CreateClient();
        var r = await c.PostAsJsonAsync("/api/public/login", new { userName = user, password = Password, @as = kind });
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        c.DefaultRequestHeaders.Authorization = new("Bearer", (await r.Json()).GetProperty("token").GetString());
        return _clients[kind + user] = c;
    }
    /// <summary>Gọi thẳng nghiệp vụ tại một thời điểm.</summary>
    public async Task<T> Do<T>(int region, Func<Ops, ShipDb, Task<T>> act, DateTimeOffset? at = null, string? user = null)
    {
        using var s = Services.CreateScope();
        var (db, me, ops) = (s.ServiceProvider.GetRequiredService<ShipDb>(), s.ServiceProvider.GetRequiredService<Me>(), s.ServiceProvider.GetRequiredService<Ops>());
        if (user is not null) me.User = await db.Users.FirstAsync(u => u.UserName == user);
        ops.NoPhoto = true;
        Clock.Freeze(at);
        try { return await ops.Run(region, () => act(ops, db)); } finally { Clock.Freeze(null); }
    }
    public Task Do(int region, Func<Ops, ShipDb, Task> act, DateTimeOffset? at = null, string? user = null) => Do(region, async (o, d) => { await act(o, d); return 0; }, at, user);
    public Task InitializeAsync() { _ = Server; return Task.CompletedTask; }
    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var s = Services.CreateScope()) await s.ServiceProvider.GetRequiredService<ShipDb>().Database.EnsureDeletedAsync();
        // Tài khoản chỉ đọc của báo cáo là của cả máy chủ CSDL, không mất theo CSDL thử.
        var b = new Npgsql.NpgsqlConnectionStringBuilder(_cs);
        var role = b.Database + "_report";
        b.Database = "postgres";
        await using (var c = new Npgsql.NpgsqlConnection(b.ConnectionString)) { await c.OpenAsync(); await new Npgsql.NpgsqlCommand($"DROP ROLE IF EXISTS \"{role}\"", c).ExecuteNonQueryAsync(); }
        await base.DisposeAsync();
    }
}

public static class Ext
{
    public static async Task<JsonElement> Json(this HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();
    public static async Task<JsonElement> Get(this HttpClient c, string url) { var r = await c.GetAsync("/api" + url); Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}"); return await r.Json(); }
    public static async Task<JsonElement> Post(this HttpClient c, string url, object? body = null)
    {
        var r = await c.PostAsJsonAsync("/api" + url, body ?? new { });
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{url}: {(int)r.StatusCode} {text}");
        return text == "" ? default : JsonDocument.Parse(text).RootElement;
    }
    public static async Task Fail(this HttpClient c, string url, object? body, HttpStatusCode code, string? text = null)
    {
        var r = await c.PostAsJsonAsync("/api" + url, body ?? new { });
        var got = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == code, $"{url}: {(int)r.StatusCode} {got}");
        if (text is not null) Assert.Contains(text, JsonDocument.Parse(got).RootElement.GetProperty("message").GetString());
    }
    public static async Task Photo(this HttpClient c, string root, string owner)
    {
        var f = new MultipartFormDataContent { { new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xD9]) { Headers = { ContentType = new("image/jpeg") } }, "file", "a.jpg" } };
        var r = await c.PostAsync($"/api{root}/files?owner={owner}", f);
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
    }
    public static int Id(this JsonElement e) => e.GetProperty("id").GetInt32();
    public static string Str(this JsonElement e, string p) => e.GetProperty(p).GetString()!;
    public static decimal Num(this JsonElement e, string p) => e.GetProperty(p).GetDecimal();
}
