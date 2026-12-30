namespace Ship.Api.Core;

/// <summary>
/// Một báo cáo có sẵn. Sql chạy trên các view của lược đồ report với @from, @to, @regions như báo cáo động,
/// nhưng @regions do máy chủ đặt theo vùng dữ liệu của người xem nên người bị giới hạn khu vực vẫn xem được.
/// Whole: số liệu toàn công ty, người bị giới hạn khu vực không xem được.
/// </summary>
public record StandardReport(string Id, string Group, string Name, string Note, string Chart, string X, string Y, string Sql, string Perm = "reports.view", bool Whole = false);

public static class StandardReports
{
    private static string In(string a = "") => $"(cardinality(@regions) = 0 OR {a}region_id = ANY(@regions))";
    private static string Done(string a = "") => $"{a}status = 'Completed' AND {a}done_at >= @from AND {a}done_at < @to AND {In(a)}";
    private static string Made(string a = "") => $"{a}created_at >= @from AND {a}created_at < @to AND {In(a)}";

    public static readonly StandardReport[] All =
    [
        new("s-revenue-day", "Doanh thu", "Doanh thu theo ngày", "Đơn hoàn tất trong khoảng ngày, tính theo ngày giao xong.", "columns", "Ngày", "Cước",
            $"""
            SELECT done_day AS "Ngày", count(*) AS "Đơn", sum(gross) AS "Cước", sum(commission) AS "Chiết khấu", sum(discount) AS "Giảm giá", sum(driver_net) AS "Tài xế nhận", sum(cod_total) AS "Thu hộ"
            FROM orders WHERE {Done()} GROUP BY done_day ORDER BY done_day
            """),
        new("s-revenue-vehicle", "Doanh thu", "Doanh thu theo loại xe", "Cước và chiết khấu của đơn hoàn tất theo loại xe và dịch vụ.", "bars", "Loại xe", "Cước",
            $"""
            SELECT v.name AS "Loại xe", CASE o.service WHEN 'Now' THEN 'Giao ngay' ELSE 'Trong ngày' END AS "Dịch vụ", count(*) AS "Đơn", sum(o.gross) AS "Cước", sum(o.commission) AS "Chiết khấu",
              round(avg(o.gross)) AS "Bình quân đơn", round(avg(o.distance_km), 1) AS "Km bình quân"
            FROM orders o JOIN vehicle_types v ON v.id = o.vehicle_type_id WHERE {Done("o.")} GROUP BY v.name, o.service ORDER BY 4 DESC
            """),
        new("s-revenue-region", "Doanh thu", "Doanh thu theo khu vực", "So sánh các khu vực trong cùng khoảng ngày.", "bars", "Khu vực", "Cước",
            $"""
            SELECT r.name AS "Khu vực", count(*) AS "Đơn", sum(o.gross) AS "Cước", sum(o.commission) AS "Chiết khấu", sum(o.discount) AS "Giảm giá", sum(o.cod_total) AS "Thu hộ"
            FROM orders o JOIN regions r ON r.id = o.region_id WHERE {Done("o.")} GROUP BY r.name ORDER BY 3 DESC
            """),
        new("s-vouchers", "Doanh thu", "Mã giảm giá đã dùng", "Số đơn hoàn tất và tiền đã giảm theo từng mã.", "bars", "Mã", "Tiền giảm",
            $"""
            SELECT v.code AS "Mã", v.name AS "Tên", count(*) AS "Đơn", sum(o.discount) AS "Tiền giảm", sum(o.gross) AS "Cước của các đơn"
            FROM orders o JOIN vouchers v ON v.id = o.voucher_id WHERE {Done("o.")} GROUP BY v.code, v.name ORDER BY 4 DESC
            """),
        new("s-orders-status", "Đơn hàng", "Đơn theo trạng thái", "Đơn đặt trong khoảng ngày, theo trạng thái hiện tại.", "bars", "Trạng thái", "Đơn",
            $"""
            SELECT CASE status WHEN 'Waiting' THEN 'Chờ tới giờ' WHEN 'Searching' THEN 'Đang tìm tài xế' WHEN 'Assigned' THEN 'Tài xế đang tới lấy' WHEN 'AtPickup' THEN 'Đang lấy hàng'
              WHEN 'Delivering' THEN 'Đang giao' WHEN 'Returning' THEN 'Đang trả hàng' WHEN 'Completed' THEN 'Hoàn tất' ELSE 'Đã hủy' END AS "Trạng thái", count(*) AS "Đơn", sum(gross) AS "Cước"
            FROM orders WHERE {Made()} GROUP BY status ORDER BY 2 DESC
            """),
        new("s-orders-hour", "Đơn hàng", "Đơn theo giờ trong ngày", "Giờ nào nhiều đơn, giờ nào hay hủy vì không tìm được tài xế.", "columns", "Giờ", "Đơn",
            $"""
            SELECT extract(hour FROM created_at)::int AS "Giờ", count(*) AS "Đơn", count(*) FILTER (WHERE status = 'Completed') AS "Hoàn tất", count(*) FILTER (WHERE cancel_by = 'System') AS "Không có tài xế"
            FROM orders WHERE {Made()} GROUP BY 1 ORDER BY 1
            """),
        new("s-cancels", "Đơn hàng", "Lý do hủy đơn", "Đơn hủy trong khoảng ngày theo người hủy và lý do.", "bars", "Lý do", "Đơn",
            $"""
            SELECT CASE cancel_by WHEN 'Customer' THEN 'Khách' WHEN 'Driver' THEN 'Tài xế' WHEN 'Staff' THEN 'Nhân viên' ELSE 'Hệ thống' END AS "Người hủy", COALESCE(NULLIF(cancel_reason, ''), '(không ghi)') AS "Lý do", count(*) AS "Đơn"
            FROM orders WHERE status = 'Cancelled' AND {Made()} GROUP BY 1, 2 ORDER BY 3 DESC LIMIT 50
            """),
        new("s-service-time", "Đơn hàng", "Thời gian giao theo ngày", "Số phút ở giữa của các đơn giao ngay: tìm tài xế, tài xế tới lấy, từ đặt tới xong.", "columns", "Ngày", "Từ đặt tới xong",
            $"""
            SELECT created_day AS "Ngày", count(*) AS "Đơn",
              round((percentile_cont(0.5) WITHIN GROUP (ORDER BY extract(epoch FROM assigned_at - search_at)) / 60)::numeric, 1) AS "Tìm tài xế",
              round((percentile_cont(0.5) WITHIN GROUP (ORDER BY extract(epoch FROM arrived_at - assigned_at)) / 60)::numeric, 1) AS "Tới lấy",
              round((percentile_cont(0.5) WITHIN GROUP (ORDER BY extract(epoch FROM done_at - search_at)) FILTER (WHERE status = 'Completed') / 60)::numeric, 1) AS "Từ đặt tới xong"
            FROM orders WHERE service = 'Now' AND {Made()} GROUP BY created_day ORDER BY created_day
            """),
        new("s-driver-earn", "Tài xế", "Thu nhập tài xế", "Đơn hoàn tất, cước và tiền thực nhận của từng tài xế.", "bars", "Tài xế", "Thực nhận",
            $"""
            SELECT d.name AS "Tài xế", d.plate AS "Biển số", count(*) AS "Đơn", round(sum(o.distance_km), 1) AS "Km", sum(o.gross) AS "Cước", sum(o.commission) AS "Chiết khấu", sum(o.driver_net) AS "Thực nhận", round(avg(o.stars), 2) AS "Sao"
            FROM orders o JOIN drivers d ON d.id = o.driver_id WHERE {Done("o.")} GROUP BY d.id, d.name, d.plate ORDER BY 7 DESC
            """),
        new("s-driver-accept", "Tài xế", "Tài xế nhận lời mời", "Số lời mời tài xế nhận, từ chối hoặc để hết giờ.", "bars", "Tài xế", "Tỷ lệ nhận %",
            $"""
            SELECT d.name AS "Tài xế", count(*) AS "Lời mời", count(*) FILTER (WHERE f.answer = 'Accepted') AS "Nhận", count(*) FILTER (WHERE f.answer = 'Declined') AS "Từ chối", count(*) FILTER (WHERE f.answer = 'Expired') AS "Hết giờ",
              round(100.0 * count(*) FILTER (WHERE f.answer = 'Accepted') / count(*), 1) AS "Tỷ lệ nhận %"
            FROM offers f JOIN drivers d ON d.id = f.driver_id WHERE f.answer IS NOT NULL AND f.answer <> 'Revoked' AND f.sent_at >= @from AND f.sent_at < @to AND {In("f.")}
            GROUP BY d.id, d.name ORDER BY 2 DESC
            """),
        new("s-customer-top", "Khách hàng", "Khách đặt nhiều nhất", "200 khách có cước đơn hoàn tất cao nhất trong khoảng ngày.", "table", "Khách", "Cước",
            $"""
            SELECT c.name AS "Khách", c.phone AS "Điện thoại", CASE c.kind WHEN 'Person' THEN 'Cá nhân' WHEN 'Shop' THEN 'Shop' ELSE 'Doanh nghiệp' END AS "Loại", count(*) AS "Đơn đặt",
              count(*) FILTER (WHERE o.status = 'Completed') AS "Hoàn tất", COALESCE(sum(o.gross) FILTER (WHERE o.status = 'Completed'), 0) AS "Cước", COALESCE(sum(o.cod_total) FILTER (WHERE o.status = 'Completed'), 0) AS "Thu hộ"
            FROM orders o JOIN customers c ON c.id = o.customer_id WHERE {Made("o.")} GROUP BY c.id, c.name, c.phone, c.kind ORDER BY 6 DESC LIMIT 200
            """),
        new("s-customer-new", "Khách hàng", "Khách mới theo ngày", "Khách đặt đơn đầu tiên trong khoảng ngày.", "columns", "Ngày", "Khách mới",
            $"""
            SELECT first_day AS "Ngày", count(*) AS "Khách mới" FROM (SELECT customer_id, min(created_day) first_day, min(created_at) first_at FROM orders WHERE {In()} GROUP BY customer_id) f
            WHERE first_at >= @from AND first_at < @to GROUP BY first_day ORDER BY first_day
            """),
        new("s-tickets", "Chăm sóc khách", "Khiếu nại theo loại", "Khiếu nại mở trong khoảng ngày, số đã đóng, thời gian xử lý và tiền hoàn.", "bars", "Loại", "Khiếu nại",
            $"""
            SELECT CASE kind WHEN 'Lost' THEN 'Thất lạc' WHEN 'Damaged' THEN 'Hư hỏng' WHEN 'Late' THEN 'Giao trễ' WHEN 'Attitude' THEN 'Thái độ' WHEN 'Money' THEN 'Tiền cước, thu hộ' ELSE 'Khác' END AS "Loại",
              count(*) AS "Khiếu nại", count(*) FILTER (WHERE status = 'Closed') AS "Đã đóng", round(avg(extract(epoch FROM closed_at - at) / 3600)::numeric, 1) AS "Giờ xử lý bình quân", sum(refund) AS "Tiền hoàn"
            FROM tickets WHERE at >= @from AND at < @to AND (cardinality(@regions) = 0 OR region_id = ANY(@regions)) GROUP BY kind ORDER BY 2 DESC
            """),
        new("s-cash", "Tiền", "Nạp, rút và trả thu hộ", "Lệnh đã xong theo ngày và loại. Số liệu toàn công ty.", "columns", "Ngày", "Số tiền",
            """
            SELECT (done_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date AS "Ngày", CASE kind WHEN 'TopUp' THEN 'Nạp ví' WHEN 'Withdraw' THEN 'Rút ví' ELSE 'Trả tiền thu hộ' END AS "Loại", count(*) AS "Lệnh", sum(amount) AS "Số tiền"
            FROM cash WHERE status = 'Done' AND done_at >= @from AND done_at < @to GROUP BY 1, kind ORDER BY 1, 2
            """, "money.view", true),
        new("s-ledger", "Tiền", "Dòng tiền theo loại tài khoản", "Tổng cộng trừ trên sổ cái theo loại giao dịch và loại tài khoản. Số liệu toàn công ty.", "table", "Giao dịch", "Số tiền",
            """
            SELECT CASE txn_kind WHEN 'Delivery' THEN 'Cước' WHEN 'Cod' THEN 'Thu hộ' WHEN 'TopUp' THEN 'Nạp' WHEN 'Withdraw' THEN 'Rút' WHEN 'CodPayout' THEN 'Trả thu hộ' WHEN 'CancelFee' THEN 'Phí hủy'
              WHEN 'Adjust' THEN 'Điều chỉnh' WHEN 'Transfer' THEN 'Chuyển quỹ' WHEN 'TaxPaid' THEN 'Nộp thuế' ELSE 'Đảo bút toán' END AS "Giao dịch",
              CASE account_kind WHEN 'Driver' THEN 'Ví tài xế' WHEN 'Wallet' THEN 'Ví khách' WHEN 'Cod' THEN 'Thu hộ của shop' WHEN 'Bank' THEN 'Ngân hàng công ty' WHEN 'BankCod' THEN 'Ngân hàng thu hộ'
              WHEN 'Commission' THEN 'Doanh thu chiết khấu' WHEN 'TaxVat' THEN 'Thuế GTGT giữ hộ' WHEN 'TaxPit' THEN 'Thuế TNCN giữ hộ' WHEN 'Promo' THEN 'Chi khuyến mãi' ELSE 'Điều chỉnh, bồi hoàn' END AS "Tài khoản",
              count(*) AS "Bút toán", sum(amount) AS "Số tiền"
            FROM entries WHERE at >= @from AND at < @to GROUP BY txn_kind, account_kind ORDER BY 1, 2
            """, "money.view", true),
    ];
    public static StandardReport? Find(string id) => All.FirstOrDefault(r => r.Id == id);
}
