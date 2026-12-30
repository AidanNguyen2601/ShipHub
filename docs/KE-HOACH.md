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
| | Vận hành | Điều phối | Tài xế (quản lý) | Kế toán | Chăm sóc khách |
|---|---|---|---|---|---|
| Bản đồ, gán, gom chuyến | có | có | | | xem |
| Đặt hộ, hủy đơn | có | có | | | có |
| Duyệt, khóa tài xế, xem giấy tờ | có | | có | | |
| Nạp rút, thu hộ, sổ, thuế | | | | có | |
| Hoàn tiền | có | | | | trong hạn mức |
| Bảng giá, mã giảm giá | có | | | | |
| Báo cáo | có | | | có | |

Chủ và quản trị làm được mọi việc. Mọi nhân viên có thể bị giới hạn theo khu vực:

- Đơn, chuyến, tài xế, khiếu nại, ảnh và báo cáo chỉ gồm khu vực của mình. Chọn khu vực khác bị từ chối.
- Khách chỉ hiện khi đã từng đặt đơn trong khu vực của mình. Ví, sao kê ví của khách không hiện.
- Sổ tiền, nhật ký, tài khoản nhân viên, cài đặt và các danh mục dùng chung (khu vực, loại xe, bảng giá, giờ cao điểm, dịch vụ thêm, mã giảm giá, thuế) là phần toàn công ty: tài khoản bị giới hạn không mở được, dù vai trò cho phép.
