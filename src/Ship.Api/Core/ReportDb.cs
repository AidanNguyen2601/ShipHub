using System.Data;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Ship.Api.Data;

namespace Ship.Api.Core;

/// <summary>Kết quả một lần chạy báo cáo. Type của cột: number, date, time, bool hoặc text.</summary>
public record ReportResult(List<ReportCol> Columns, List<object?[]> Rows, bool Cut, long Ms);
public record ReportCol(string Name, string Type);

/// <summary>
/// Báo cáo chạy bằng một tài khoản CSDL riêng, chỉ được đọc các view trong lược đồ report: không thấy mật khẩu, khóa API,
/// số căn cước hay tài khoản ngân hàng, không ghi được gì, mỗi câu tối đa 10 giây. Tài khoản và view được tạo lại mỗi lần khởi động.
/// </summary>
public partial class ReportDb(IConfiguration cfg, ILogger<ReportDb> log)
{
    public const int MaxRows = 5000, Seconds = 10;
    private static readonly SemaphoreSlim Gate = new(4);
    private string? _cs;
    public string? Problem { get; private set; } = "Chưa chuẩn bị tài khoản chỉ đọc cho báo cáo.";

    public async Task Prepare(ShipDb db)
    {
        try
        {
            var main = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
            var given = cfg.GetConnectionString("Report");
            var cs = given is { Length: > 0 } ? new NpgsqlConnectionStringBuilder(given) : new NpgsqlConnectionStringBuilder(main.ConnectionString)
            {
                Username = Regex.Replace($"{main.Database}".ToLowerInvariant(), "[^a-z0-9_]", "_")[..Math.Min(50, $"{main.Database}".Length)] + "_report",
                // Mật khẩu suy ra từ khóa bí mật: mọi máy chạy cùng cấu hình dùng chung được, không cần lưu thêm.
                Password = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(cfg["Jwt:Key"] ?? ""), Encoding.UTF8.GetBytes("report:" + main.Database))).ToLowerInvariant(),
            };
            (cs.ApplicationName, cs.MaxPoolSize, cs.CommandTimeout, cs.SearchPath) = ("shiphub-report", 8, Seconds + 5, "report");
            var role = Quote(cs.Username!);
            var sql = new StringBuilder();
            if (given is not { Length: > 0 })
                sql.Append($"""
                    DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{cs.Username}') THEN CREATE ROLE {role} LOGIN; END IF; END $$;
                    ALTER ROLE {role} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS CONNECTION LIMIT 10 PASSWORD '{cs.Password}';
                    """);
            sql.Append($"""
                ALTER ROLE {role} SET default_transaction_read_only = on;
                ALTER ROLE {role} SET statement_timeout = '{Seconds}s';
                ALTER ROLE {role} SET idle_in_transaction_session_timeout = '30s';
                ALTER ROLE {role} SET timezone = 'Asia/Ho_Chi_Minh';
                ALTER ROLE {role} SET search_path = report;
                DROP SCHEMA IF EXISTS report CASCADE;
                CREATE SCHEMA report;
                {Views}
                GRANT USAGE ON SCHEMA report TO {role};
                GRANT SELECT ON ALL TABLES IN SCHEMA report TO {role};
                """);
            await using (var tx = await db.Database.BeginTransactionAsync())
            {
                await db.Database.ExecuteSqlRawAsync(sql.ToString());
                await tx.CommitAsync();
            }
            // Thử đăng nhập bằng tài khoản vừa tạo để báo lỗi sớm, ví dụ máy chủ CSDL không cho đăng nhập bằng mật khẩu.
            await using (var c = new NpgsqlConnection(cs.ConnectionString)) { await c.OpenAsync(); }
            (_cs, Problem) = (cs.ConnectionString, null);
        }
        catch (Exception ex)
        {
            Problem = "Chưa bật được tài khoản chỉ đọc cho báo cáo: " + ex.Message;
            log.LogWarning(ex, "Báo cáo chuẩn và báo cáo động tạm tắt. Cần tài khoản CSDL có quyền tạo vai trò, hoặc đặt ConnectionStrings:Report.");
        }
    }

    /// <summary>Tham số có sẵn cho mọi câu SQL: @from, @to (mốc giờ, @to không tính), @regions (mảng mã khu vực, rỗng là mọi khu vực).</summary>
    public async Task<ReportResult> Run(string sql, DateOnly from, DateOnly to, int[] regions, CancellationToken ct)
    {
        if (_cs is null) throw new AppError(Problem!, 503);
        Check(sql);
        if (!await Gate.WaitAsync(TimeSpan.FromSeconds(Seconds), ct)) throw new AppError("Đang có nhiều báo cáo chạy cùng lúc, thử lại sau ít giây.", 503);
        try
        {
            var watch = Stopwatch.StartNew();
            await using var c = new NpgsqlConnection(_cs);
            await c.OpenAsync(ct);
            await using var tx = await c.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await using var cmd = new NpgsqlCommand(sql, c, tx) { CommandTimeout = Seconds + 2 };
            cmd.Parameters.Add(new NpgsqlParameter("from", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = from.Start().UtcDateTime });
            cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = to.AddDays(1).Start().UtcDateTime });
            cmd.Parameters.Add(new NpgsqlParameter("regions", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Integer) { Value = regions });
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                var cols = Enumerable.Range(0, r.FieldCount).Select(i => new ReportCol(r.GetName(i), Kind(r.GetFieldType(i)))).ToList();
                var rows = new List<object?[]>();
                var cut = false;
                while (await r.ReadAsync(ct))
                {
                    if (rows.Count == MaxRows) { cut = true; break; }
                    var row = new object?[r.FieldCount];
                    for (var i = 0; i < row.Length; i++) row[i] = r.IsDBNull(i) ? null : Value(r.GetValue(i));
                    rows.Add(row);
                }
                return new(cols, rows, cut, watch.ElapsedMilliseconds);
            }
            catch (PostgresException ex) when (ex.SqlState == "57014") { throw new AppError($"Báo cáo chạy quá {Seconds} giây nên đã dừng. Hãy thu hẹp khoảng ngày hoặc thêm điều kiện."); }
            catch (PostgresException ex) { throw new AppError("Câu SQL lỗi: " + ex.MessageText + (ex.Position > 0 ? $" (ký tự {ex.Position})" : "")); }
            catch (NpgsqlException ex) when (ex.InnerException is TimeoutException) { throw new AppError($"Báo cáo chạy quá {Seconds} giây nên đã dừng."); }
        }
        finally { Gate.Release(); }
    }

    /// <summary>Tên view và cột trong lược đồ report, để người viết SQL tra.</summary>
    public async Task<object> Schema(CancellationToken ct)
    {
        var r = await Run("select table_name, column_name, data_type from information_schema.columns where table_schema = 'report' order by table_name, ordinal_position", Clock.Today, Clock.Today, [], ct);
        return r.Rows.GroupBy(x => (string)x[0]!).Select(g => new { name = g.Key, note = Notes.GetValueOrDefault(g.Key, ""), columns = g.Select(x => new { name = x[1], type = x[2] }) });
    }

    /// <summary>Chỉ một câu SELECT hoặc WITH. Tài khoản chỉ đọc vẫn là lớp chặn chính; kiểm tra này để báo lỗi dễ hiểu.</summary>
    public static void Check(string sql)
    {
        AppError.If(string.IsNullOrWhiteSpace(sql), "Chưa có câu SQL.");
        AppError.If(sql.Length > 20_000, "Câu SQL dài quá 20.000 ký tự.");
        var bare = Bare().Replace(sql, " ").Trim().TrimEnd(';').Trim();
        AppError.If(!Start().IsMatch(bare), "Báo cáo chỉ được dùng câu SELECT hoặc WITH.");
        AppError.If(bare.Contains(';'), "Mỗi báo cáo chỉ được một câu SQL.");
    }
    /// <summary>Bỏ chuỗi, tên trong ngoặc kép và chú thích để không nhầm dấu chấm phẩy bên trong.</summary>
    [GeneratedRegex(@"'(?:[^']|'')*'|""(?:[^""]|"""")*""|--[^\n]*|/\*[\s\S]*?\*/")] private static partial Regex Bare();
    [GeneratedRegex(@"^\(*\s*(select|with)\b", RegexOptions.IgnoreCase)] private static partial Regex Start();

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
    private static string Kind(Type t) => t == typeof(DateTime) || t == typeof(DateTimeOffset) ? "time" : t == typeof(DateOnly) ? "date" : t == typeof(bool) ? "bool"
        : t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(decimal) || t == typeof(double) || t == typeof(float) ? "number" : "text";
    private static object? Value(object v) => v switch
    {
        // timestamp không múi giờ là giờ địa phương sẵn: trả nguyên văn để trình duyệt không đổi giờ lần nữa.
        DateTime x => x.Kind == DateTimeKind.Unspecified ? x.ToString("s") : new DateTimeOffset(x),
        DateOnly or TimeSpan or bool or int or long or short or decimal or double or float or string => v,
        Array a => string.Join(", ", a.Cast<object>()),
        _ => v.ToString(),
    };

    public static readonly Dictionary<string, string> Notes = new()
    {
        ["orders"] = "Đơn hàng. Tiền tính bằng đồng; created_day, done_day là ngày theo giờ Việt Nam.",
        ["stops"] = "Điểm lấy (seq = 0) và các điểm giao của đơn.",
        ["trips"] = "Chuyến chạy: một chuyến có thể gom nhiều đơn trong ngày.",
        ["offers"] = "Lời mời gửi tài xế và câu trả lời.",
        ["drivers"] = "Tài xế, không gồm giấy tờ và tài khoản ngân hàng.",
        ["customers"] = "Khách hàng, không gồm khóa API và tài khoản ngân hàng.",
        ["regions"] = "Khu vực.",
        ["vehicle_types"] = "Loại xe.",
        ["vouchers"] = "Mã giảm giá.",
        ["toll_fees"] = "Phí phát sinh trên đường của đơn.",
        ["tickets"] = "Khiếu nại.",
        ["cash"] = "Lệnh nạp, rút ví và trả tiền thu hộ.",
        ["entries"] = "Bút toán sổ cái: mỗi giao dịch có các dòng cộng trừ vào từng loại tài khoản.",
    };

    /// <summary>Tên cột tiếng Anh viết thường, thứ tự cố định để câu SQL đã lưu không bị hỏng khi đổi mã nguồn.</summary>
    private const string Views = """
        CREATE VIEW report.regions AS SELECT "Id" AS id, "Code" AS code, "Name" AS name, "IsActive" AS is_active FROM "Regions";
        CREATE VIEW report.vehicle_types AS SELECT "Id" AS id, "Code" AS code, "Name" AS name, "MaxKg" AS max_kg, "CommissionPercent" AS commission_percent, "IsActive" AS is_active FROM "VehicleTypes";
        CREATE VIEW report.customers AS SELECT "Id" AS id, "Name" AS name, "Phone" AS phone, "Kind" AS kind, "CreditLimit" AS credit_limit, "CreatedAt" AS created_at, ("CreatedAt" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS created_day, "IsActive" AS is_active FROM "Customers";
        CREATE VIEW report.drivers AS SELECT "Id" AS id, "Code" AS code, "FullName" AS name, "Phone" AS phone, "RegionId" AS region_id, "VehicleTypeId" AS vehicle_type_id, "Plate" AS plate, "Status" AS status, "Online" AS online, "Bot" AS bot,
            CASE WHEN "RatingCount" > 0 THEN round("RatingSum"::numeric / "RatingCount", 2) END AS stars, "CreatedAt" AS created_at, "ApprovedAt" AS approved_at, "IsActive" AS is_active FROM "Drivers";
        CREATE VIEW report.trips AS SELECT "Id" AS id, "Code" AS code, "RegionId" AS region_id, "VehicleTypeId" AS vehicle_type_id, "Service" AS service, "Status" AS status, "DriverId" AS driver_id, "How" AS how,
            round("DistanceM" / 1000.0, 2) AS distance_km, "CreatedAt" AS created_at, "AssignedAt" AS assigned_at, "DoneAt" AS done_at FROM "Trips";
        CREATE VIEW report.orders AS SELECT o."Id" AS id, o."Code" AS code, o."RegionId" AS region_id, o."CustomerId" AS customer_id, o."VehicleTypeId" AS vehicle_type_id, o."TripId" AS trip_id, t."DriverId" AS driver_id,
            o."Service" AS service, o."Status" AS status, o."Source" AS source, o."PayBy" AS pay_by, round(o."DistanceM" / 1000.0, 2) AS distance_km, o."WeightKg" AS weight_kg,
            o."Fare" AS fare, o."ReturnFee" AS return_fee, o."Fare" + o."ReturnFee" AS gross, o."Discount" AS discount, o."VoucherId" AS voucher_id, o."Tolls" AS tolls, o."CancelFee" AS cancel_fee, o."CodTotal" AS cod_total,
            o."Commission" AS commission, o."Vat" AS vat, o."Pit" AS pit, o."DriverNet" AS driver_net, o."CreatedAt" AS created_at, (o."CreatedAt" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS created_day,
            o."ScheduledAt" AS scheduled_at, o."SearchAt" AS search_at, o."AssignedAt" AS assigned_at, o."ArrivedAt" AS arrived_at, o."PickedAt" AS picked_at, o."DoneAt" AS done_at, (o."DoneAt" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS done_day,
            o."CancelBy" AS cancel_by, o."CancelReason" AS cancel_reason, o."Stars" AS stars FROM "Orders" o LEFT JOIN "Trips" t ON t."Id" = o."TripId";
        CREATE VIEW report.stops AS SELECT "Id" AS id, "OrderId" AS order_id, "Seq" AS seq, "Address" AS address, "Lat" AS lat, "Lng" AS lng, "Cod" AS cod, "Status" AS status, "ArrivedAt" AS arrived_at, "DoneAt" AS done_at, "FailReason" AS fail_reason, "OffM" AS off_m FROM "Stops";
        CREATE VIEW report.offers AS SELECT f."Id" AS id, f."TripId" AS trip_id, t."RegionId" AS region_id, f."DriverId" AS driver_id, f."SentAt" AS sent_at, f."AnsweredAt" AS answered_at, f."Answer" AS answer, f."Km" AS km FROM "Offers" f JOIN "Trips" t ON t."Id" = f."TripId";
        CREATE VIEW report.vouchers AS SELECT "Id" AS id, "Code" AS code, "Name" AS name, "Percent" AS percent, "Amount" AS amount, "MaxDiscount" AS max_discount, "Used" AS used, "MaxUses" AS max_uses, "IsActive" AS is_active FROM "Vouchers";
        CREATE VIEW report.toll_fees AS SELECT "Id" AS id, "OrderId" AS order_id, "Name" AS name, "Amount" AS amount, "Status" AS status, "At" AS at FROM "TollFees";
        CREATE VIEW report.tickets AS SELECT k."Id" AS id, k."Code" AS code, k."Kind" AS kind, k."Status" AS status, k."OrderId" AS order_id, k."CustomerId" AS customer_id, k."DriverId" AS driver_id,
            COALESCE(o."RegionId", d."RegionId") AS region_id, k."Refund" AS refund, k."At" AS at, k."ClosedAt" AS closed_at FROM "Tickets" k LEFT JOIN "Orders" o ON o."Id" = k."OrderId" LEFT JOIN "Drivers" d ON d."Id" = k."DriverId";
        CREATE VIEW report.cash AS SELECT c."Id" AS id, c."Code" AS code, c."Kind" AS kind, c."Status" AS status, c."Amount" AS amount, a."Kind" AS account_kind, a."DriverId" AS driver_id, a."CustomerId" AS customer_id, c."At" AS at, c."DoneAt" AS done_at FROM "Cash" c JOIN "Accounts" a ON a."Id" = c."AccountId";
        CREATE VIEW report.entries AS SELECT e."Id" AS id, e."TxnId" AS txn_id, x."At" AS at, (x."At" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS day, x."Kind" AS txn_kind, x."OrderId" AS order_id, a."Kind" AS account_kind,
            a."DriverId" AS driver_id, a."CustomerId" AS customer_id, e."Label" AS label, e."Amount" AS amount FROM "Entries" e JOIN "Txns" x ON x."Id" = e."TxnId" JOIN "Accounts" a ON a."Id" = e."AccountId";
        """;
}
