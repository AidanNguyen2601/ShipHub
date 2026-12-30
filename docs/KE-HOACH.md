# Kế hoạch ShipHub

Bản đầy đủ có hình: https://claude.ai/artifact/QrJMo2kuuQqGCif6dZBMrW

## Nguyên tắc nghiệp vụ
1. Giá chốt trước khi đặt; giá đổi giữa lúc xem và lúc đặt thì từ chối và báo giá mới.
2. Một chuyến chỉ một tài xế nhận, một tài xế chỉ chạy một chuyến. Khóa trong cơ sở dữ liệu bằng chỉ mục duy nhất.
3. Giao ngay không bao giờ bị ghép. Chỉ đơn trong ngày mới gom tuyến.
4. Tài xế chỉ nhận được đơn khi ví đủ tiền thu hộ cộng phần nền tảng sẽ trừ. Số đó được giữ tới khi giao xong.
5. Tiền chia trong một giao dịch khi đơn hoàn tất. Mỗi giao dịch có tổng bằng 0; không sửa, không xóa, ghi sai thì đảo.
6. Bằng chứng giao hàng (ảnh, giờ, vị trí, người nhận, mã) không thêm bớt được sau khi đơn đóng.

## Trạng thái đơn
Chờ tới giờ → Đang tìm tài xế → Tài xế tới lấy → Đang lấy hàng → Đang giao → (Đang trả hàng) → Hoàn tất, hoặc Đã hủy.

## Ghép tài xế
Mời người gần nhất (cùng nửa cây số thì ưu tiên sao cao), 20 giây mỗi người, tối đa 5 người → mở cho tài xế trong 12 km tự chọn → sau 8 phút báo điều phối → sau 40 phút tự hủy và trả tiền. Mọi con số sửa ở Thiết lập.

## Chia tiền một đơn
- Chiết khấu = (cước + phí hoàn - khoản tài xế hưởng trọn) x tỷ lệ của loại xe.
- Thuế khấu trừ = (cước + phí hoàn) x tỷ lệ GTGT và TNCN theo ngày hiệu lực.
- Mã giảm giá do công ty chịu, tài xế vẫn nhận đủ trên cước gốc.
- Cầu đường, phí chờ: khách duyệt mới tính, tài xế nhận trọn.

## Phân quyền
Quyền chia theo tính năng và việc làm, 39 quyền, danh sách đầy đủ ở `src/Ship.Api/Core/Perms.cs`. Quản lý tại Thiết lập, tab Nhân viên và Nhóm quyền.

- **Nhóm quyền**: tạo, sửa, xóa trên giao diện. Có sẵn 6 nhóm hệ thống theo chức danh, quyền mặc định như bảng dưới. Nhóm hệ thống sửa được quyền nhưng không xóa được. Nhóm "Chủ" luôn có mọi quyền, kể cả quyền thêm sau này.
- **Người dùng**: thuộc một hoặc nhiều nhóm, thêm quyền cấp riêng và quyền thu hồi riêng. Quyền thực có = các nhóm + cấp riêng - thu hồi riêng. Quản trị luôn có mọi quyền.
- Đổi quyền có hiệu lực ngay ở thao tác kế tiếp, không cần đăng nhập lại.
- **Chống tự nâng quyền**: người không phải Quản trị chỉ cấp được quyền mình đang có, chỉ sửa được người và nhóm có quyền không vượt quá mình, và không tự đổi quyền của mình.
- Chức danh chỉ còn quyết định trang mở đầu và nhóm mặc định khi tạo tài khoản.

Quyền mặc định của các nhóm hệ thống:

| | Vận hành | Điều phối | Tài xế (quản lý) | Kế toán | Chăm sóc khách |
|---|---|---|---|---|---|
| Bản đồ, gán, gom chuyến | có | có | | | xem |
| Đặt hộ, hủy đơn | có | có | | | có |
| Duyệt, khóa tài xế, xem giấy tờ | có | | có | | |
| Nạp rút, thu hộ, sổ, thuế | | | | có | |
| Hoàn tiền | có | | | | trong hạn mức |
| Bảng giá, mã giảm giá | có | | | | |
| Báo cáo | có | | | có | |
| Sửa quy tắc vận hành, quản lý tài khoản | | | | | |

Mọi nhân viên có thể bị giới hạn theo khu vực:

- Đơn, chuyến, tài xế, khiếu nại, ảnh và báo cáo chỉ gồm khu vực của mình. Chọn khu vực khác bị từ chối.
- Khách chỉ hiện khi đã từng đặt đơn trong khu vực của mình. Ví, sao kê ví của khách không hiện.
- Sổ tiền, nhật ký thao tác, tài khoản nhân viên, cài đặt và các danh mục dùng chung (khu vực, loại xe, bảng giá, giờ cao điểm, dịch vụ thêm, mã giảm giá, thuế) là phần toàn công ty: tài khoản bị giới hạn không mở được, dù vai trò cho phép.

## Nhật ký thao tác

Mục Quản lý, Nhật ký thao tác. Cần quyền "Xem nhật ký thao tác" và xem được toàn công ty.

Những gì được ghi:

- **Đăng nhập:** mọi lần đăng nhập vào trang quản trị, ứng dụng tài xế và ứng dụng khách, kể cả lần sai. Lần sai ghi lý do (không có tài khoản, sai mật khẩu, tài khoản đã khóa) và khi nào bị tạm khóa 15 phút.
- **Thao tác của nhân viên:** mọi thao tác làm thay đổi dữ liệu. Thao tác nào chưa đặt tên riêng thì vẫn được ghi, với tên là đường dẫn API.
- **Giá trị trước và sau:** ghi cho từng trường thay đổi. Dòng thêm mới chỉ ghi tên hoặc mã. Dòng bị xóa ghi đủ giá trị cũ, vì sau khi xóa không còn ở đâu khác.
- **Người và nơi làm:** mỗi dòng giữ tên người làm tại thời điểm đó, nên đổi tên tài khoản sau này không làm sai nhật ký. Mỗi dòng cũng ghi địa chỉ IP.

Giới hạn:

- **Mật khẩu, mã API, mã phiên:** chỉ ghi là đã đổi, không ghi giá trị.
- **Số tài khoản ngân hàng:** chỉ giữ 4 số cuối.
- **Số thay đổi:** mỗi thao tác giữ tối đa 300 thay đổi.
- **Không ghi:** vị trí GPS, thông báo, thiết bị nhận tin và việc gửi webhook, vì các dữ liệu này sinh liên tục.
- **Thao tác của khách và tài xế trên ứng dụng:** không vào nhật ký này. Chúng đã nằm trong diễn biến đơn và sổ giao dịch.

Lọc được theo khoảng ngày, người làm, tên việc và loại dòng (thao tác, có đổi dữ liệu, đăng nhập). Ô tìm kiếm tìm trong nội dung, tên người và địa chỉ IP. Kết quả xuất được ra Excel.

## Ngôn ngữ Anh, Việt

Trang quản trị chọn được tiếng Việt hoặc tiếng Anh, ở trang đăng nhập hoặc trong menu tài khoản (Ngôn ngữ). Lựa chọn lưu theo trình duyệt. Trang của khách luôn dùng tiếng Việt.

Cách làm:

- **Khóa dịch:** chính câu tiếng Việt là khóa, ví dụ `t('Đơn hàng')`. Câu chưa có bản dịch thì hiện tiếng Việt, nên không vỡ trang và dịch dần được.
- **Câu có chỗ trống:** viết `{tên}`, ví dụ `t('Còn {n} người', { n })`.
- **Từ điển:** nằm ở `web/src/i18n/en.ts`, chỉ được tải khi chọn tiếng Anh.
- **Lời báo của máy chủ:** vẫn viết bằng tiếng Việt. Trình duyệt tra cùng từ điển, kể cả câu có chỗ trống như "Còn {a} người trong nhóm…".
- **Tự dịch ở thành phần dùng chung:** tiêu đề trang và khung, tiêu đề cột bảng (cả khi xuất Excel), nhãn ô nhập, lời báo đã lưu và các bảng tên gọi (trạng thái, vai trò, loại giao dịch…). Chữ ở những chỗ này chỉ cần thêm vào từ điển.
- **Chữ viết thẳng trong trang:** như tên tab, chữ trong ô tìm kiếm, chữ trên nút, phải bọc bằng `t()` thì mới dịch được.
- **Tìm câu chưa dịch:** mở trang ở chế độ tiếng Anh, gõ `shipMissing()` trong console của trình duyệt.

Phạm vi hiện tại:

- **Đã dịch:** toàn bộ chữ của trang quản trị, gồm cả phần dùng chung với trang khách (ô đặt đơn, chi tiết đơn, bản đồ).
- **Giữ nguyên tiếng Việt:**
  - dữ liệu thật như tên người, địa chỉ, tên loại xe trong danh mục;
  - diễn biến đơn do máy chủ ghi;
  - nội dung và tên trường trong nhật ký thao tác.
- **Thêm chữ mới vào trang:** bọc câu bằng `t()`, thêm bản dịch vào `en.ts`, rồi mở trang ở chế độ tiếng Anh và gõ `shipMissing()` để soát.
- **Ghi chú tự do gửi về máy chủ** (như ghi chú tăng giá, ghi chú kỳ thuế) được lưu theo ngôn ngữ người dùng đang chọn.

## Giao diện, bảng và menu

Mỗi người tự chỉnh giao diện trong menu tài khoản, mục Giao diện. Mọi lựa chọn lưu theo trình duyệt.

- **Vị trí menu:** trái, phải, trên hoặc dưới. Menu trên và dưới gom các trang theo nhóm thành menu thả.
- **Màu chủ đạo:** 7 màu có sẵn, hoặc tự chọn màu bất kỳ.
- **Phông và cỡ chữ:** 4 phông (Overpass, phông hệ thống, Arial, Georgia) và 4 cỡ chữ.
- **Chế độ tối:** chuyển được ngay từ menu tài khoản, không cần mở mục Giao diện.
- **Menu bên:**
  - mỗi mục có biểu tượng;
  - mỗi nhóm gập, mở được bằng cách bấm tên nhóm;
  - menu thu nhỏ chỉ còn biểu tượng, tên trang hiện khi rê chuột;
  - nhóm chứa trang đang mở luôn được mở, để biết mình đang ở đâu.
- **Phím tắt:**
  - Alt + M: thu nhỏ hoặc mở rộng menu;
  - Alt + [: gập mọi nhóm;
  - Alt + ]: mở mọi nhóm.
- **Bảng danh sách** (mọi bảng có nút Xuất Excel):
  - chọn 20, 50 hoặc 100 dòng mỗi trang;
  - nút Cột để ẩn hiện cột và đổi thứ tự, bằng kéo thả hoặc nút lên xuống;
  - kéo mép tiêu đề để đổi độ rộng cột;
  - mỗi bảng nhớ cách chỉnh của riêng nó, có nút Về mặc định;
  - xuất Excel theo đúng các cột và thứ tự đang hiện.

## Báo cáo và bảng điều khiển

- **Danh sách báo cáo** (menu Quản lý). Trang Báo cáo cũ đổi tên thành Phân tích.
  - 15 báo cáo chuẩn, chia các nhóm Doanh thu, Đơn hàng, Tài xế, Khách hàng, Chăm sóc khách, Tiền.
  - Mỗi báo cáo có chọn khoảng ngày, khu vực, biểu đồ, bảng số liệu và xuất Excel.
  - Báo cáo chuẩn theo vùng dữ liệu: người bị giới hạn khu vực chỉ thấy khu vực của mình. Hai báo cáo nhóm Tiền là số liệu toàn công ty, cần quyền xem tiền.
- **Báo cáo động** viết bằng SQL (PostgreSQL). Cần quyền mới "Viết báo cáo động bằng SQL", mặc định chỉ Quản trị có.
  - Chạy bằng một tài khoản CSDL riêng, tạo lại mỗi lần khởi động, chỉ đọc được các view trong lược đồ `report`.
  - Các view không có mật khẩu, khóa API, số căn cước, tài khoản ngân hàng.
  - Chỉ một câu SELECT hoặc WITH, tối đa 10 giây, 5.000 dòng, 4 báo cáo chạy cùng lúc.
  - Tham số có sẵn: `@from`, `@to` (mốc giờ, `@to` không tính), `@regions` (mảng khu vực, rỗng là mọi khu vực).
  - Người có quyền xem báo cáo chạy được báo cáo đã lưu nhưng không thấy câu SQL. Người bị giới hạn khu vực không xem được báo cáo động.
  - Thêm, sửa, xóa báo cáo động được ghi nhật ký.
  - Tài khoản CSDL chính cần quyền tạo vai trò (bản Docker có sẵn). Nếu không, đặt `ConnectionStrings:Report` trỏ tới tài khoản chỉ đọc tự tạo.
- **Bảng điều khiển** (trang Hôm nay) gồm các ô: số liệu hôm nay, việc cần làm, đơn 14 ngày, đơn theo giờ, và ô báo cáo bất kỳ.
  - Ô báo cáo chọn cách hiển thị (bảng, cột, thanh ngang, con số) và khoảng ngày (hôm nay, 7 ngày, 30 ngày, tháng này, tháng trước).
  - Bấm Sắp xếp bảng để thêm, bỏ, kéo đổi chỗ, chọn độ rộng ¼, ⅓, ½, ⅔ hoặc cả hàng.
  - Bảng lưu trên máy chủ theo từng người. Người quản lý tài khoản đặt được bảng mặc định cho mọi người chưa tự sắp.

## Dữ liệu mẫu và hướng dẫn

- **Dữ liệu mẫu** (khi có `DEMO_PASSWORD`) gồm cả các tính năng quản trị, ngoài đơn, chuyến, tiền, khiếu nại có sẵn:
  - nhóm quyền tự tạo "Trưởng ca điều phối" và người dùng `truongca`, được cấp riêng quyền sửa khách và bị thu hồi riêng quyền gom chuyến;
  - quản lý chỉ một khu vực `quanlyhn`;
  - ba báo cáo động mẫu: đơn theo nguồn đặt, thu hộ theo shop, tài xế ít đơn;
  - bảng điều khiển riêng của kế toán `ketoan`;
  - vài lần đăng nhập, có một lần sai, trong nhật ký.
- **Trang Hướng dẫn** (menu Trợ giúp), viết sẵn tiếng Việt và tiếng Anh:
  - 13 kịch bản nghiệp vụ từng bước, có liên kết tới đúng trang. Kịch bản người xem chưa có quyền làm thì được đánh dấu.
  - Mô tả từng màn hình và câu hỏi thường gặp.
  - Bảng tài khoản mẫu, chỉ hiện khi máy chủ có dữ liệu mẫu.
  - Có ô tìm trong hướng dẫn và mục lục bám bên trái.
- Nội dung nằm ở `web/src/admin/guide.ts`. Khi đổi một luồng nghiệp vụ, sửa kịch bản tương ứng ở đây.
