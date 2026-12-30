# ShipHub

Nền tảng giao hàng theo yêu cầu: khách và shop gọi xe máy, ba gác, van, xe tải; tài xế tự do nhận đơn qua app; điều phối, kế toán và quản lý làm việc trên web.

## Chạy
Cần Docker Desktop. Bấm đúp `ChayDocker.bat`. Lần đầu tệp này tự tạo `.env` với mật khẩu ngẫu nhiên, chọn cổng còn trống từ 8230, build và tạo dữ liệu mẫu 14 ngày (thêm vài phút).

- Khách và shop: http://localhost:8230
- Điều hành: http://localhost:8230/admin

Chạy lại tệp này để cập nhật bản mới; CSDL được sao lưu vào `backups` trước.

## Tài khoản
Mật khẩu nằm trong `.env`: `ADMIN_PASSWORD` cho `admin`, `DEMO_PASSWORD` cho mọi tài khoản mẫu.

| Vai trò | Đăng nhập | Ở đâu |
|---|---|---|
| Quản trị, chủ | admin, chu | /admin và app |
| Quản lý vận hành | quanly, quanlyhn (chỉ Hà Nội) | /admin và app |
| Điều phối | dieuphoi, dieuphoihn (chỉ Hà Nội) | /admin và app |
| Trưởng ca điều phối (nhóm quyền tự tạo, có cấp và thu hồi riêng) | truongca | /admin và app |
| Quản lý tài xế, kế toán, chăm sóc khách | doitac, ketoan, cskh | /admin |
| Shop | 0901000001 đến 0901000007 | Trang khách, app |
| Khách lẻ | 0901000011 đến 0901000015 | Trang khách, app |
| Tài xế xe máy | 0911000001 đến 0911000015 | App |
| Tài xế ba gác, van, tải | 0911000016 đến 0911000025 | App |

## Thử một mình
Trang **Hướng dẫn** (menu Trợ giúp) có 13 kịch bản nghiệp vụ từng bước, mô tả từng màn hình và câu hỏi thường gặp, bằng tiếng Việt và tiếng Anh.

`DEMO_LIVE=1` bật tài xế ảo: đặt một đơn trên trang khách, vài giây sau có tài xế nhận, chạy nhanh gấp sáu lần thật tới khi giao xong. Tài xế nào có người đăng nhập app thì thôi là ảo. Đặt `DEMO_LIVE=0` khi dùng thật.

## Bản đồ
Sửa trong `.env` rồi chạy lại `ChayDocker.bat`.

| | OpenStreetMap | Goong | Google |
|---|---|---|---|
| `MAP_PROVIDER` | `osm` | `goong` | `google` |
| `MAP_SERVER_KEY` | để trống | khóa REST API | khóa có Places API (New), Routes API, Geocoding API |
| `MAP_BROWSER_KEY` | để trống | khóa Maptiles | khóa có Map Tiles API |

- Máy chủ OpenStreetMap công cộng (router.project-osrm.org, photon.komoot.io, tile.openstreetmap.org) chỉ để thử. Khi có đơn thật, dùng Goong, Google hoặc tự dựng máy chủ và điền `MAP_OSRM_URL`, `MAP_PHOTON_URL`, `MAP_TILE_URL`.
- Khóa trình duyệt hiện ra ở máy khách, cần giới hạn theo tên miền. Khóa máy chủ không gửi ra ngoài.
- Mất kết nối bản đồ thì hệ thống tính khoảng cách ước tính (đường chim bay x 1,35) và ghi rõ "ước tính".
- App điện thoại dùng nền OpenStreetMap khi chọn Goong, vì nền của Goong không phải dạng ảnh. Tìm địa chỉ và tính đường vẫn theo Goong.

Hai lựa chọn Goong và Google viết theo tài liệu của nhà cung cấp, chưa chạy thử vì cần khóa.

## App
`mobile\BuildApp.bat` chuẩn bị, kiểm tra và build APK vào `mobile\build\app\outputs\flutter-apk\app-release.apk`. Điện thoại thật cần máy chủ mở ra mạng nội bộ: đặt `WEB_BIND=0.0.0.0` trong `.env`, chạy lại `ChayDocker.bat`, cho cổng qua tường lửa Windows, rồi nhập `http://<IP máy>:8230` ở mục Địa chỉ máy chủ trên màn hình đăng nhập.

## Thông báo
Mọi tin (đơn mới, có tài xế, giao không được, duyệt phí, tiền về, giấy tờ sắp hết hạn, tin nhắn của điều hành) nằm trong hộp Thông báo của app và web. Cách tin tới điện thoại:

| | App đang mở | Tắt màn hình, app chạy nền | App đã tắt hẳn |
|---|---|---|---|
| Chưa nối Firebase | Có | Tài xế đang bật nhận đơn: có, chuông lặp lại | Không |
| Đã nối Firebase | Có | Có | Có |

Trên một số máy Xiaomi, Oppo, Vivo, tài xế cần cho app chạy nền không giới hạn pin. Vào Thông báo, bấm "Thử chuông báo đơn" và "Mở cài đặt của máy".

### Nối Firebase
Bạn tự làm bước lấy khóa; đừng gửi tệp khóa qua chat hay email.

1. Vào console.firebase.google.com, tạo dự án.
2. Thêm app Android với tên gói `vn.congty.shiphub`, tải `google-services.json`, chép vào thư mục `mobile`.
3. Ở Project settings, mục Service accounts, bấm Generate new private key. Đổi tên tệp thành `firebase.json`, chép vào thư mục `secrets`.
4. Chạy lại `mobile\BuildApp.bat` rồi cài APK mới lên điện thoại. Máy chủ tự đọc khóa trong 15 giây.
5. Mở Thiết lập, mục Thông báo để xem trạng thái. Dùng Nhắn tài xế để gửi thử.

App gửi theo Firebase Installation ID, cách nhận diện máy hiện hành của Google. Phần gọi Firebase đã kiểm thử với máy chủ giả lập, chưa chạy với dự án thật.

## Nối phần mềm bán hàng
Shop tạo khóa ở trang Tài khoản. Mọi lời gọi kèm tiêu đề `X-Api-Key`.

| Việc | Gọi |
|---|---|
| Báo giá | `POST /api/open/quote` với `{"stops":[{"lat":..,"lng":..},..],"service":"Now"}` |
| Đặt đơn | `POST /api/open/orders` với `vehicleTypeId, service, goods, payBy, stops[{lat,lng,address,name,phone,cod,ref}]` |
| Xem đơn | `GET /api/open/orders/{mã đơn}` |
| Hủy | `POST /api/open/orders/{mã đơn}/cancel` với `{"reason":".."}` |

Khi đơn đổi trạng thái, ShipHub gửi `POST` tới địa chỉ shop đã khai, tiêu đề `X-ShipHub-Signature` là HMAC-SHA256 của nội dung.

## Trước khi dùng thật
1. Tạo CSDL mới với `DEMO_PASSWORD` để trống và `DEMO_LIVE=0`.
2. Đặt web sau HTTPS, bỏ `usesCleartextTraffic` trong `mobile/setup.ps1`.
3. Kế toán xác nhận tỷ lệ thuế ở Thiết lập, và ai đứng tên hóa đơn cước.
4. Luật sư xác nhận giấy phép hoặc thông báo hoạt động bưu chính, ví nội bộ, hợp đồng với tài xế, xử lý dữ liệu cá nhân.
5. Điền tài khoản ngân hàng ở Thiết lập, mở tài khoản riêng cho tiền thu hộ.
6. Chỉnh bảng giá và chiết khấu; các mức có sẵn chỉ là số tạm.

## Chưa có
Cổng thanh toán tự động, tin nhắn OTP, thông báo đẩy cho iPhone, hóa đơn điện tử, bảo hiểm hàng hóa, giao liên tỉnh qua kho.

## Kiểm thử
`dotnet test tests/Ship.Tests` cần PostgreSQL; đặt `TEST_PG="Host=...;Username=...;Password=..."`. Mỗi lần chạy dùng CSDL riêng rồi xóa.

## Thư mục
- `src/Ship.Api`: máy chủ. `Core` là nghiệp vụ (`Orders` vòng đời đơn, `Match` ghép tài xế và gom chuyến, `Ledger` sổ ví, `Price` báo giá, `Geo` bản đồ), `Modules` là API.
- `web`: trang điều hành (`src/admin`) và trang khách (`src/site`).
- `mobile`: app Flutter cho khách, tài xế, điều phối.
- `docs`: kế hoạch và thiết kế.

## Ví PayHub
Khách bấm "Trả bằng ví PayHub" khi lấy mã nạp ví (web), tài xế bấm trong app. Tiền cộng ngay, không chờ kế toán. Khoản không ghi nhận được (đơn đã hủy, đã trả đủ) được hoàn tự động về ví của khách. Nhân viên hoàn tiền hoặc hủy phiếu ở đây thì cần hoàn riêng trên cổng shop của PayHub.

Bật bằng `NoiHeThong.bat` trong thư mục PayHub. Muốn tắt: xóa các dòng `PAYHUB_` trong `.env` rồi chạy lại `ChayDocker.bat`. Tiền vào PayHub nằm ở tài khoản shop của hệ thống này tới khi quyết toán về ngân hàng.
