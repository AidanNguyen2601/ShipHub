# Thiết kế ShipHub

## Ý chính
Đường và cột cây số. Mỗi điểm dừng là một cột cây số, điểm lấy hàng là km 0, chỏm màu đổi theo trạng thái; các cột nối nhau bằng mặt đường có vạch. Hình này dùng y hệt trên web, trên bản đồ và trong app, nên ai nhìn cũng biết hàng đang ở đâu.

## Màu
| Tên | Mã | Dùng cho |
|---|---|---|
| Nhựa đường | #2F2833 | Chữ, thanh trên, tài xế đang chạy |
| Hoa giấy | #C2185B | Nút chính, điểm kế tiếp, đường đi |
| Phấn hoa | #F8DCE7 | Dòng đang chọn |
| Lá | #22744A | Đã xong, tiền vào |
| Nắng | #EBA900 | Đang chờ |
| Gạch | #B4380C | Lỗi, chờ quá lâu, hủy |
| Bê tông | #EDEFEC | Nền |

Tránh cam, xanh lá, vàng làm màu chính vì các hãng giao hàng lớn tại Việt Nam đã dùng.

## Chữ
Overpass, dựa trên chữ biển báo giao thông, đủ dấu tiếng Việt. Một họ chữ cho toàn bộ, số cùng độ rộng.

## Màn hình chính
- **Khách**: ô nhập bên trái, bản đồ bên phải; xem giá mọi loại xe trước khi đăng nhập, đăng nhập giữa chừng không mất đơn đang nhập.
- **Tài xế**: tiền thực nhận là chữ to nhất trong lời mời; mỗi bước chỉ có một nút chính.
- **Điều phối**: danh sách chuyến chờ bên trái, bản đồ bên phải, bấm chuyến là thấy tài xế gần nhất và lý do ai không nhận được.
- **Kế toán**: trang đầu cho biết sổ có khớp không và tài khoản thu hộ có thiếu không.
