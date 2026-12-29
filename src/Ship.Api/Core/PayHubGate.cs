using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ship.Api.Core;

/// <summary>Tình trạng một thanh toán ở PayHub.</summary>
public record PayHubFact(string Code, string OrderRef, decimal Amount, string Status, decimal Refunded, string? Extra) { public bool Paid => Status == "paid"; }

/// <summary>
/// Cửa nối ví điện tử PayHub. Chưa khai PayHub:Url, Key, Secret thì đứng yên và hệ thống chạy như trước.
/// Chỉ tin hai nguồn: tin có chữ ký PayHub gửi tới, và câu trả lời khi mình chủ động hỏi. Tham số trên đường dẫn quay về không chứng minh gì.
/// </summary>
public class PayHubGate(IConfiguration cfg, IHttpClientFactory http, ILogger<PayHubGate> log)
{
    private string V(string k) => (cfg["PayHub:" + k] ?? "").Trim().TrimEnd('/');
    public bool On => V("Url") != "" && V("Key") != "" && V("Secret") != "";
    private static string Sign(string secret, string text) => Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private async Task<JsonElement?> Call(HttpMethod method, string path, object? body)
    {
        if (!On) throw new AppError("Chưa nối ví PayHub.");
        var text = body is null ? "" : JsonSerializer.Serialize(body, JsonSerializerOptions.Web);
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        path = "/api/open" + path;
        using var m = new HttpRequestMessage(method, V("Url") + path);
        if (body is not null) m.Content = new StringContent(text, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        m.Headers.Add("X-Key", V("Key")); m.Headers.Add("X-Time", time); m.Headers.Add("X-Signature", Sign(V("Secret"), $"{time}\n{method.Method}\n{path}\n{text}"));
        string answer; int status;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            using var r = await http.CreateClient("payhub").SendAsync(m, cts.Token);
            (answer, status) = (await r.Content.ReadAsStringAsync(cts.Token), (int)r.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { log.LogWarning("Không gọi được PayHub: {Message}", ex.Message); throw new AppError("Ví PayHub đang bận. Hãy thử lại sau ít phút, hoặc chọn cách trả khác."); }
        if (status == 404) return null;
        JsonElement j;
        try { j = JsonDocument.Parse(answer).RootElement; } catch (JsonException) { throw new AppError("Ví PayHub trả lời không hợp lệ."); }
        if (status < 300) return j;
        log.LogWarning("PayHub từ chối {Path}: {Status} {Answer}", path, status, answer.Length > 300 ? answer[..300] : answer);
        throw new AppError(j.TryGetProperty("message", out var msg) ? "PayHub: " + msg.GetString() : "Ví PayHub từ chối yêu cầu.");
    }
    private static PayHubFact Read(JsonElement p) => new(p.GetProperty("code").GetString()!, p.GetProperty("orderRef").GetString()!, p.GetProperty("amount").GetDecimal(), p.GetProperty("status").GetString()!, p.GetProperty("refunded").GetDecimal(), p.TryGetProperty("extra", out var x) ? x.GetString() : null);

    /// <summary>Mã đơn gửi PayHub: mã gốc kèm giờ phút, để lần trả sau khi hết hạn có mã mới, còn bấm hai lần liền nhau vẫn là một.</summary>
    public static string Ref(string code) => $"{code}-{DateTime.UtcNow:yyMMddHHmm}";
    public static string Base(string orderRef) => orderRef.LastIndexOf('-') is > 0 and var i ? orderRef[..i] : orderRef;

    /// <summary>Tạo thanh toán, trả về đường dẫn để đưa khách sang PayHub.</summary>
    public async Task<string> Start(string code, decimal amount, string info, string returnPath, int minutes)
    {
        var r = await Call(HttpMethod.Post, "/payments", new { orderRef = Ref(code), amount, info, minutes = Math.Clamp(minutes, 1, 1440), returnUrl = V("Return") + returnPath, ipnUrl = V("Ipn") + "/payhub/ipn" });
        return r!.Value.GetProperty("payUrl").GetString()!;
    }
    public async Task<PayHubFact?> Ask(string orderRef) => await Call(HttpMethod.Get, "/payments/" + Uri.EscapeDataString(orderRef), null) is { } j ? Read(j.GetProperty("payment")) : null;
    /// <summary>Trả lại toàn bộ cho khách khi không ghi nhận được. Gọi lại nhiều lần chỉ hoàn một lần.</summary>
    public async Task GiveBack(PayHubFact f, string reason)
    {
        await Call(HttpMethod.Post, $"/payments/{Uri.EscapeDataString(f.OrderRef)}/refunds", new { amount = f.Amount, reason = reason.Length > 180 ? reason[..180] : reason, refundRef = "TRA-" + f.Code });
        log.LogWarning("Đã hoàn {Amount} của {Ref} qua PayHub: {Reason}", f.Amount, f.OrderRef, reason);
    }
    /// <summary>Đọc tin PayHub gửi tới. Sai chữ ký, tin quá cũ hoặc chưa nối thì trả về null.</summary>
    public async Task<(string Event, PayHubFact Fact)?> Hear(HttpRequest req)
    {
        if (!On) return null;
        using var reader = new StreamReader(req.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        var (time, sign) = (req.Headers["X-PayHub-Time"].ToString(), req.Headers["X-PayHub-Signature"].ToString());
        if (body.Length > 50_000 || !long.TryParse(time, out var at) || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at) > 600) return null;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(V("Secret"), time + "\n" + body)), Encoding.ASCII.GetBytes(sign))) return null;
        var j = JsonDocument.Parse(body).RootElement;
        return (j.GetProperty("event").GetString()!, Read(j.GetProperty("payment")));
    }
}
