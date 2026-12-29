using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

/// <summary>Nạp ví ShipHub bằng ví PayHub: lệnh nạp như chuyển khoản, chỉ khác là PayHub xác nhận thay kế toán.</summary>
public static class PayHubLink
{
    public static async Task<object> Start(Ops ops, PayHubGate gate, int id, string back)
    {
        var c = await ops.Db.Cash.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Kind == CashKind.TopUp && (ops.Me.CustomerId != null ? x.Account!.CustomerId == ops.Me.CustomerId : x.Account!.DriverId == ops.Me.DriverId)) ?? throw AppError.NotFound("Lệnh nạp");
        AppError.If(c.Status != CashStatus.Waiting, "Lệnh này đã được xử lý.");
        return new { url = await gate.Start(c.Code, c.Amount, $"Nạp ví ShipHub {c.Code}", $"/payhub/xong?ve={Uri.EscapeDataString(back)}", 60) };
    }
    /// <summary>Ghi nhận một khoản đã trả. Gọi nhiều lần chỉ cộng một lần; không ghi được thì hoàn lại khách qua PayHub.</summary>
    public static async Task Take(IServiceScopeFactory scopes, PayHubGate gate, PayHubFact f)
    {
        if (!f.Paid || f.Refunded > 0) return;
        using var s = scopes.CreateScope();
        var ops = s.ServiceProvider.GetRequiredService<Ops>();
        var (mark, code) = ("PayHub " + f.Code, PayHubGate.Base(f.OrderRef));
        Task<CashRequest?> Find() => ops.Db.Cash.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code && x.Kind == CashKind.TopUp);
        var c = await Find();
        if (c?.BankRef == mark) return;
        if (c is null || c.Amount != f.Amount) { await gate.GiveBack(f, "Không khớp lệnh nạp nào của ShipHub"); return; }
        try { await ops.Run(0, () => ops.DoneCash(c.Id, mark)); }
        catch (AppError e) { if ((await Find())?.BankRef != mark) await gate.GiveBack(f, e.Message); }
    }
    public static void Map(WebApplication app)
    {
        // Tin PayHub gửi tới. Trả lỗi thì PayHub tự gửi lại.
        app.MapPost("/payhub/ipn", async (HttpContext c, PayHubGate gate, IServiceScopeFactory scopes) =>
        {
            if (await gate.Hear(c.Request) is not { } x) return Results.Json(new { message = "Chữ ký không đúng." }, statusCode: 401);
            if (x.Event == "paid") await Take(scopes, gate, x.Fact);
            return Results.Ok(new { ok = true });
        }).AllowAnonymous();
        // Khách quay về từ PayHub: hỏi lại PayHub rồi đưa về trang cần xem.
        app.MapGet("/payhub/xong", async (string? ve, string? orderRef, PayHubGate gate, IServiceScopeFactory scopes) =>
        {
            var note = "Chưa nhận được thanh toán. Nếu bạn đã trả, tiền sẽ được ghi nhận trong ít phút.";
            try { if (gate.On && orderRef is { Length: > 3 and < 80 } && await gate.Ask(orderRef) is { Paid: true } f) { await Take(scopes, gate, f); note = "Đã ghi nhận thanh toán. Bạn có thể đóng trang này và quay lại ứng dụng."; } }
            catch (AppError) { /* tin có chữ ký sẽ tới sau */ }
            if (ve is ['/', not ('/' or '\\'), ..] or "/") return Results.Redirect(ve);
            return Results.Content($"<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>PayHub</title><p style=\"font:18px/1.6 sans-serif;max-width:30em;margin:18vh auto;padding:0 20px\">{note}</p></html>", "text/html; charset=utf-8");
        }).AllowAnonymous().RequireRateLimiting("public");
    }
}
