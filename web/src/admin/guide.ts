/**
 * Nội dung trang Hướng dẫn, viết sẵn hai thứ tiếng: [tiếng Việt, tiếng Anh].
 * Bước có đường dẫn thì hiện thành liên kết tới đúng trang. Perm: quyền cần để làm kịch bản, để nhắc người chưa có.
 */
export type L = [vi: string, en: string]
export type Step = { text: L; to?: string }
export type Scenario = { id: string; title: L; who: L; perm: string[]; goal: L; steps: Step[]; note?: L }
export type Screen = { path: string; perm: string[]; text: L }

export const scenarios: Scenario[] = [
  {
    id: 'giao-ngay', title: ['Đặt hộ một đơn giao ngay và theo dõi tới khi xong', 'Place an on-demand order for a customer and follow it to the end'], who: ['Chăm sóc khách, điều phối', 'Customer support, dispatch'], perm: ['orders.create'],
    goal: ['Khách gọi tổng đài nhờ đặt đơn; đơn có tài xế nhận và giao xong.', 'A customer calls to place an order; a driver takes it and delivers it.'],
    steps: [
      { text: ['Mở Đặt hộ khách, nhập số điện thoại khách. Số mới thì tài khoản khách được mở khi đặt đơn.', 'Open Order for a customer and enter the customer\'s phone. A new number gets a customer account when the order is placed.'], to: '/dat-ho' },
      { text: ['Nhập điểm lấy hàng và điểm giao; nhiều nơi nhận thì bấm Thêm điểm giao. Có thu tiền người nhận thì điền Thu hộ ở điểm đó.', 'Enter the pickup and drop-off; click Add drop-off for more stops. Fill in COD at a stop if the recipient pays for the goods.'] },
      { text: ['Điền loại hàng, cân nặng, chọn loại xe và dịch vụ Giao ngay, chọn cách thanh toán, rồi bấm Đặt đơn.', 'Fill in goods and weight, pick a vehicle and the Now service, choose who pays, then click Place order.'] },
      { text: ['Giá chốt lúc đặt. Nếu giá đổi giữa lúc xem và lúc đặt, hệ thống báo giá mới để khách đồng ý lại.', 'The price is locked when placing. If it changed after the quote, the system shows the new price for the customer to accept.'] },
      { text: ['Hệ thống mời tài xế gần nhất, mỗi người 20 giây, tối đa 5 người, sau đó mở cho tài xế trong 12 km tự chọn.', 'The system invites the nearest driver, 20 seconds each, up to 5 drivers, then opens the trip to drivers within 12 km.'] },
      { text: ['Theo dõi trên Bản đồ trực tiếp, hoặc ở Đơn hàng, tab Đang giao.', 'Follow it on the Live map, or in Orders, Delivering tab.'], to: '/ban-do' },
      { text: ['Tài xế giao xong thì đơn Hoàn tất và tiền được chia ngay: tài xế nhận cước trừ chiết khấu và thuế khấu trừ.', 'When delivered the order is Completed and money is split at once: the driver gets the fare minus commission and withheld tax.'] },
    ],
    note: ['Mọi con số ghép tài xế sửa được ở Thiết lập, Quy tắc.', 'All matching numbers can be changed in Settings, Rules.'],
  },
  {
    id: 'gan-tay', title: ['Gán tay chuyến chờ quá lâu, đổi tài xế', 'Assign a trip that waited too long, or change the driver'], who: ['Điều phối', 'Dispatch'], perm: ['dispatch.assign'],
    goal: ['Không đơn nào bị bỏ quên khi không tài xế nào nhận.', 'No order is forgotten when no driver takes it.'],
    steps: [
      { text: ['Sau 8 phút chưa có tài xế, trang Hôm nay hiện dòng đỏ "Chuyến chờ quá lâu, cần gán tay".', 'After 8 minutes without a driver, Today shows the red line "Trips waiting too long, assign by hand".'], to: '/' },
      { text: ['Mở Bản đồ trực tiếp, chọn chuyến trong danh sách chờ để xem các tài xế gần, rồi bấm Gán cho người phù hợp.', 'Open the Live map, pick the trip in the waiting list to see nearby drivers, then click Assign on the right one.'], to: '/ban-do' },
      { text: ['Tài xế chỉ nhận được khi ví đủ tiền thu hộ cộng phần nền tảng sẽ trừ. Không đủ thì chọn người khác hoặc nhắc họ nạp ví.', 'A driver can only take it if the wallet covers the COD plus the platform\'s cut. Otherwise pick someone else or ask them to top up.'] },
      { text: ['Chuyến đang chạy mà tài xế gặp sự cố: mở chuyến, bấm Đổi tài xế.', 'If a running trip has a problem: open it and click Change driver.'] },
      { text: ['Sau 40 phút vẫn không có tài xế, đơn tự hủy và trả lại tiền đã giữ.', 'After 40 minutes without a driver, the order cancels itself and held money is returned.'] },
    ],
  },
  {
    id: 'gom-chuyen', title: ['Gom các đơn trong ngày thành chuyến', 'Bundle same-day orders into trips'], who: ['Điều phối', 'Dispatch'], perm: ['batches.manage'],
    goal: ['Đơn giao trong ngày được gom theo tuyến để rẻ hơn cho khách và đủ việc cho tài xế.', 'Same-day orders are bundled by route: cheaper for customers and enough work for drivers.'],
    steps: [
      { text: ['Khách chọn dịch vụ Trong ngày; đơn nằm ở trạng thái Chờ tới giờ.', 'The customer picks the Same day service; the order stays Scheduled.'] },
      { text: ['Mở Gom chuyến, chọn khu vực. Hệ thống gợi ý các chuyến gom theo tuyến, kèm số đơn và quãng đường.', 'Open Batching and pick a region. The system suggests trips by route with order counts and distance.'], to: '/gom' },
      { text: ['Đánh dấu các chuyến muốn chạy, bấm Tạo N chuyến. Hệ thống bắt đầu mời tài xế cho từng chuyến.', 'Tick the trips to run and click Create N trips. The system starts inviting drivers for each one.'] },
    ],
    note: ['Đơn giao ngay không bao giờ bị gom.', 'On-demand orders are never bundled.'],
  },
  {
    id: 'thu-ho', title: ['Thu hộ tiền hàng và trả lại cho shop', 'Collect COD and pay it back to shops'], who: ['Kế toán', 'Accounting'], perm: ['money.cash'],
    goal: ['Tiền người nhận trả được giữ an toàn và trả đúng cho shop.', 'Money paid by recipients is held safely and paid back to the right shop.'],
    steps: [
      { text: ['Khi đặt đơn, điền Thu hộ ở điểm giao. Tài xế nhận đơn phải có ví đủ số này; số đó bị giữ tới khi giao xong.', 'When placing, fill in COD at the drop-off. The driver\'s wallet must cover it; that amount is held until delivery.'] },
      { text: ['Giao xong, tiền thu hộ vào tài khoản thu hộ của shop.', 'On delivery, the COD goes to the shop\'s COD account.'] },
      { text: ['Mở Tiền thu hộ, bấm Lập đợt trả để tạo lệnh trả cho các shop đủ ngưỡng.', 'Open COD money and click Create payout batch to make payout requests for shops above the threshold.'], to: '/thu-ho' },
      { text: ['Chuyển khoản cho shop, rồi mở Nạp, rút, chọn các lệnh, bấm Xác nhận và nhập mã giao dịch ngân hàng.', 'Transfer to the shops, then open Top-ups, withdrawals, select the requests, click Confirm and enter the bank reference.'], to: '/nap-rut' },
    ],
  },
  {
    id: 'phi-phat-sinh', title: ['Duyệt phí phát sinh trên đường', 'Approve extra fees on the way'], who: ['Chăm sóc khách, điều phối', 'Customer support, dispatch'], perm: ['orders.cancel'],
    goal: ['Phí cầu đường, phí chờ chỉ tính khi khách đồng ý.', 'Tolls and waiting fees are only charged when the customer agrees.'],
    steps: [
      { text: ['Tài xế báo phí trong app, kèm ảnh. Khách duyệt hoặc từ chối trong app của mình.', 'The driver reports the fee in the app with a photo. The customer approves or refuses in their app.'] },
      { text: ['Khách không trả lời: trang Hôm nay nhắc "Đơn có phí phát sinh chờ duyệt". Gọi khách, rồi mở đơn và bấm Duyệt thay khách.', 'If the customer does not answer, Today shows "Orders with extra charges to approve". Call them, open the order and click Approve for the customer.'], to: '/don?tab=running' },
      { text: ['Phí được duyệt cộng vào đơn, tài xế nhận trọn phần này.', 'Approved fees are added to the order and go fully to the driver.'] },
    ],
  },
  {
    id: 'huy-don', title: ['Hủy đơn', 'Cancel an order'], who: ['Chăm sóc khách, điều phối', 'Customer support, dispatch'], perm: ['orders.cancel'],
    goal: ['Dừng đơn khách không cần nữa và trả lại tiền đúng.', 'Stop an order the customer no longer needs and refund correctly.'],
    steps: [
      { text: ['Tìm đơn bằng ô tìm kiếm trên cùng (mã đơn, điện thoại, tên), mở đơn.', 'Find the order with the search box at the top (code, phone, name) and open it.'] },
      { text: ['Bấm Hủy đơn và ghi lý do. Phí hủy, nếu có, tính theo Quy tắc trong Thiết lập.', 'Click Cancel order and give a reason. A cancellation fee, if any, follows the Rules in Settings.'] },
      { text: ['Tiền đang giữ của khách và tài xế được trả lại. Lý do hủy hiện trong báo cáo Lý do hủy đơn.', 'Held money is returned to the customer and driver. The reason shows up in the Cancellation reasons report.'], to: '/danh-sach-bao-cao/s-cancels' },
    ],
  },
  {
    id: 'khieu-nai', title: ['Xử lý khiếu nại và hoàn tiền', 'Handle a complaint and refund'], who: ['Chăm sóc khách', 'Customer support'], perm: ['tickets.handle'],
    goal: ['Mỗi khiếu nại có người xử lý, có trả lời và có kết quả.', 'Every complaint has an owner, a reply and an outcome.'],
    steps: [
      { text: ['Khách gửi khiếu nại trong app, hoặc nhân viên mở đơn và bấm Mở khiếu nại.', 'The customer files it in the app, or staff open the order and click Open complaint.'] },
      { text: ['Mở Khiếu nại, tab Chưa đóng, chọn khiếu nại. Ghi chú nội bộ chỉ nhân viên đọc; Trả lời khách thì khách đọc được.', 'Open Complaints, Open tab, pick one. Internal notes are staff-only; Reply to the customer is visible to them.'], to: '/khieu-nai' },
      { text: ['Cần đền bù: Hoàn tiền vào ví khách trong hạn mức của mình; vượt hạn mức cần người có quyền hoàn vượt hạn mức. Lỗi do tài xế thì chọn trừ vào ví tài xế.', 'For compensation: Refund to customer wallet within your limit; above it needs someone allowed to refund over the limit. If the driver is at fault, choose Deduct from the driver wallet.'] },
      { text: ['Bấm Đóng khiếu nại và ghi kết quả xử lý cho khách.', 'Click Close complaint and write the outcome for the customer.'] },
    ],
  },
  {
    id: 'duyet-tai-xe', title: ['Duyệt hồ sơ tài xế mới', 'Approve a new driver'], who: ['Quản lý tài xế', 'Driver care'], perm: ['drivers.approve'],
    goal: ['Chỉ tài xế đủ giấy tờ mới được nhận đơn.', 'Only drivers with valid documents can take orders.'],
    steps: [
      { text: ['Tài xế đăng ký trong app và chụp giấy tờ: căn cước, giấy phép lái xe, đăng ký xe, bảo hiểm.', 'The driver signs up in the app and photographs their documents: ID, licence, registration, insurance.'] },
      { text: ['Mở Tài xế, tab Chờ duyệt, mở hồ sơ và xem từng ảnh.', 'Open Drivers, Pending tab, open the profile and check each photo.'], to: '/tai-xe?tab=pending' },
      { text: ['Bấm Duyệt hồ sơ, hoặc Yêu cầu bổ sung và ghi rõ cần chụp lại gì, hoặc Từ chối.', 'Click Approve profile, or Ask for more and say what to retake, or Reject.'] },
      { text: ['Tab Giấy tờ sắp hết hạn liệt kê người cần gia hạn bảo hiểm, đăng kiểm, giấy phép.', 'The Documents expiring soon tab lists drivers who must renew insurance, inspection or licence.'], to: '/tai-xe?tab=expiring' },
    ],
  },
  {
    id: 'nap-rut', title: ['Duyệt lệnh nạp, rút ví', 'Confirm wallet top-ups and withdrawals'], who: ['Kế toán', 'Accounting'], perm: ['money.cash'],
    goal: ['Số dư ví khớp với tiền thật trong ngân hàng.', 'Wallet balances match the real money in the bank.'],
    steps: [
      { text: ['Tài xế, khách tạo lệnh nạp (chuyển khoản theo mã QR) hoặc lệnh rút trong app.', 'Drivers and customers create top-ups (bank transfer by QR) or withdrawals in the app.'] },
      { text: ['Mở Nạp, rút, tab Chờ xử lý. Đối chiếu với sao kê ngân hàng.', 'Open Top-ups, withdrawals, Waiting tab. Compare with the bank statement.'], to: '/nap-rut' },
      { text: ['Chọn các lệnh đúng, bấm Xác nhận và nhập mã giao dịch ngân hàng. Lệnh sai thì Từ chối kèm lý do.', 'Select the right ones, click Confirm and enter the bank reference. Refuse wrong ones with a reason.'] },
      { text: ['Mở Đối soát để chắc sổ khớp: tổng mọi tài khoản bằng 0, số dư từng ví đúng với bút toán.', 'Open Reconciliation to check the books: all accounts sum to 0 and each wallet matches its entries.'], to: '/tien' },
    ],
  },
  {
    id: 'cuoi-ky', title: ['Việc cuối kỳ: thuế, hóa đơn, sửa sai sổ', 'Period end: tax, invoices, correcting the books'], who: ['Kế toán', 'Accounting'], perm: ['money.view'],
    goal: ['Nộp thuế khấu trừ thay tài xế và lập hóa đơn cho khách doanh nghiệp.', 'Pay the tax withheld for drivers and invoice business customers.'],
    steps: [
      { text: ['Thuế tài xế: xem số đã khấu trừ theo kỳ, bấm Ghi đã nộp thuế sau khi nộp.', 'Driver tax: see the amount withheld per period and click Record tax paid after paying.'], to: '/thue' },
      { text: ['Bảng kê hóa đơn: chọn kỳ, xuất Excel để lập hóa đơn.', 'Invoice list: pick a period and export to Excel to issue invoices.'], to: '/bang-ke' },
      { text: ['Sổ giao dịch không sửa, không xóa. Ghi sai thì mở bút toán và bấm Đảo, rồi ghi lại cho đúng.', 'The ledger is never edited or deleted. If something is wrong, open the entry, click Reverse, then record it correctly.'], to: '/so' },
    ],
  },
  {
    id: 'phan-quyen', title: ['Cấp tài khoản và phân quyền cho nhân viên', 'Create staff accounts and set permissions'], who: ['Người quản lý tài khoản', 'Account managers'], perm: ['users.manage'],
    goal: ['Mỗi người thấy đúng phần việc của mình, đúng khu vực mình phụ trách.', 'Everyone sees exactly their own work and their own regions.'],
    steps: [
      { text: ['Thiết lập, tab Nhóm quyền: dùng nhóm có sẵn theo vai trò, hoặc Thêm nhóm quyền rồi đánh dấu các việc được làm.', 'Settings, Permission group tab: use the built-in group per role, or Add permission group and tick what it may do.'], to: '/thiet-lap' },
      { text: ['Tab Nhân viên: thêm người, chọn nhóm, chọn khu vực phụ trách (để trống là mọi khu vực).', 'Staff tab: add a person, pick groups, pick regions (empty means all regions).'] },
      { text: ['Cần ngoại lệ thì Cấp thêm quyền riêng hoặc Thu hồi quyền riêng; thu hồi riêng thắng cả nhóm. Đổi quyền có hiệu lực ngay.', 'For exceptions use Extra permissions or Revoked permissions; a personal revoke beats the group. Changes take effect at once.'] },
      { text: ['Người mới phải đổi mật khẩu ở lần đăng nhập đầu. Mọi thay đổi quyền đều có trong Nhật ký thao tác.', 'New people must change their password on first sign-in. Every permission change is in the Audit log.'], to: '/nhat-ky' },
    ],
    note: ['Người bị giới hạn khu vực không xem được số liệu toàn công ty như sổ tiền và nhật ký.', 'People limited to some regions cannot see company-wide data such as the books and the audit log.'],
  },
  {
    id: 'bao-cao', title: ['Xem báo cáo, viết báo cáo động, gắn lên bảng điều khiển', 'Read reports, write custom reports, pin them to the board'], who: ['Quản lý, kế toán', 'Managers, accounting'], perm: ['reports.view'],
    goal: ['Có số liệu cần xem ngay trên trang đầu.', 'Have the figures you need right on the first page.'],
    steps: [
      { text: ['Mở Danh sách báo cáo, chọn báo cáo, chọn khoảng ngày và khu vực. Bấm Xuất Excel để tải về.', 'Open Report list, pick a report, set the dates and region. Click Export to Excel to download.'], to: '/danh-sach-bao-cao' },
      { text: ['Người có quyền viết SQL: bấm Báo cáo mới, hoặc Sao chép một báo cáo chuẩn, sửa câu SQL, bấm Chạy thử, rồi Lưu.', 'With SQL permission: click New report, or Copy a standard one, edit the SQL, click Test run, then Save.'] },
      { text: ['Về Hôm nay, bấm Sắp xếp bảng, Thêm ô, chọn báo cáo, cách hiển thị và khoảng ngày, rồi Lưu.', 'Back on Today, click Arrange board, Add tile, choose the report, display and date range, then Save.'], to: '/' },
    ],
    note: ['Báo cáo động chạy bằng tài khoản chỉ đọc, không làm thay đổi dữ liệu.', 'Custom reports run on a read-only account and cannot change data.'],
  },
  {
    id: 'nhat-ky', title: ['Tra ai đã làm gì', 'Find out who did what'], who: ['Quản lý, kế toán', 'Managers, accounting'], perm: ['audit.view'],
    goal: ['Biết ai đổi dữ liệu, lúc nào, từ đâu, trước và sau là gì.', 'Know who changed data, when, from where, and the before and after values.'],
    steps: [
      { text: ['Mở Nhật ký thao tác, lọc theo người làm, việc, ngày hoặc gõ nội dung, tên, địa chỉ IP.', 'Open the Audit log and filter by person, action, date, or type content, a name or an IP address.'], to: '/nhat-ky' },
      { text: ['Bấm vào một dòng để xem từng trường trước và sau.', 'Click a row to see each field before and after.'] },
      { text: ['Lọc việc Đăng nhập để xem cả các lần đăng nhập sai.', 'Filter by Sign in to see failed sign-ins too.'] },
    ],
  },
]

export const screens: Screen[] = [
  { path: '/', perm: [], text: ['Bảng điều khiển: số liệu hôm nay, việc cần làm và các ô báo cáo. Bấm Sắp xếp bảng để đổi.', 'Dashboard: today\'s figures, to-dos and report tiles. Click Arrange board to change it.'] },
  { path: '/ban-do', perm: ['dispatch.view'], text: ['Chuyến đang chờ và đang chạy trên bản đồ, vị trí tài xế; gán, đổi tài xế, tăng giá theo nhu cầu.', 'Waiting and running trips on the map with driver positions; assign, change driver, surge pricing.'] },
  { path: '/don', perm: ['orders.view'], text: ['Mọi đơn theo trạng thái. Mở một đơn để xem diễn biến, điểm giao, ảnh, tiền, và hủy hoặc mở khiếu nại.', 'All orders by status. Open one to see its timeline, stops, photos and money, and to cancel or open a complaint.'] },
  { path: '/dat-ho', perm: ['orders.create'], text: ['Đặt đơn thay khách gọi tổng đài.', 'Place an order for a customer who calls.'] },
  { path: '/gom', perm: ['batches.manage'], text: ['Gom đơn trong ngày thành chuyến theo tuyến.', 'Bundle same-day orders into trips by route.'] },
  { path: '/tai-xe', perm: ['drivers.view'], text: ['Hồ sơ tài xế, duyệt, khóa, giấy tờ sắp hết hạn, thu nhập, ví.', 'Driver profiles, approval, blocking, expiring documents, earnings, wallets.'] },
  { path: '/khach', perm: ['customers.view'], text: ['Khách lẻ và shop: đơn hàng, ví, hạn mức trả sau, sao kê.', 'Individuals and shops: orders, wallet, credit limit, statements.'] },
  { path: '/khieu-nai', perm: ['tickets.view'], text: ['Khiếu nại đang mở và đã đóng, trả lời, hoàn tiền.', 'Open and closed complaints, replies, refunds.'] },
  { path: '/tien', perm: ['money.view'], text: ['Đối soát: tiền đang có ở từng loại tài khoản, kiểm tra sổ khớp.', 'Reconciliation: money in each account type and a check that the books balance.'] },
  { path: '/nap-rut', perm: ['money.view'], text: ['Lệnh nạp, rút ví và trả tiền thu hộ chờ kế toán xác nhận.', 'Top-up, withdrawal and COD payout requests waiting for accounting.'] },
  { path: '/thu-ho', perm: ['money.view'], text: ['Tiền thu hộ của từng shop, lập đợt trả.', 'COD balance per shop, create payouts.'] },
  { path: '/so', perm: ['money.view'], text: ['Sổ giao dịch: mọi bút toán, đảo bút toán khi ghi sai.', 'Ledger: every entry, reverse an entry when it is wrong.'] },
  { path: '/thue', perm: ['money.view'], text: ['Thuế khấu trừ thay tài xế và ghi đã nộp.', 'Tax withheld for drivers and recording payments.'] },
  { path: '/bang-ke', perm: ['money.view'], text: ['Bảng kê để lập hóa đơn cho khách.', 'Lists for issuing customer invoices.'] },
  { path: '/bao-cao', perm: ['reports.view'], text: ['Phân tích: doanh thu, chất lượng giao, bản đồ nơi lấy hàng, tài xế, khách hàng.', 'Analytics: revenue, delivery quality, pickup heat map, drivers, customers.'] },
  { path: '/danh-sach-bao-cao', perm: ['reports.view'], text: ['Báo cáo chuẩn và báo cáo động viết bằng SQL, xuất Excel, gắn lên bảng điều khiển.', 'Standard reports and SQL custom reports, Excel export, pin to the board.'] },
  { path: '/bang-gia', perm: ['pricing.edit'], text: ['Cước theo xe và khu vực, loại xe, dịch vụ thêm, giờ cao điểm.', 'Fares by vehicle and region, vehicle types, add-ons, peak hours.'] },
  { path: '/khuyen-mai', perm: ['vouchers.edit'], text: ['Mã giảm giá: mức giảm, thời hạn, số lần dùng.', 'Vouchers: discount, validity, usage limits.'] },
  { path: '/thiet-lap', perm: ['settings.edit', 'regions.edit', 'notify.view', 'money.tax', 'users.manage'], text: ['Quy tắc vận hành, khu vực, thông báo đẩy, thuế, nhân viên và nhóm quyền.', 'Operating rules, regions, push notifications, tax, staff and permission groups.'] },
  { path: '/nhat-ky', perm: ['audit.view'], text: ['Mọi lần đăng nhập và mọi thay đổi dữ liệu, kèm giá trị trước và sau.', 'Every sign-in and every data change, with before and after values.'] },
]

export const tips: [L, L][] = [
  [['Đổi giao diện, màu, phông chữ, chế độ tối?', 'Change layout, colour, font, dark mode?'], ['Bấm tên mình ở góc trên, chọn Giao diện. Đổi ngôn ngữ cũng ở đó.', 'Click your name at the top right and choose Appearance. Language is there too.']],
  [['Phím tắt?', 'Keyboard shortcuts?'], ['Alt + M thu nhỏ menu, Alt + [ gập mọi nhóm, Alt + ] mở mọi nhóm.', 'Alt + M collapses the menu, Alt + [ folds all groups, Alt + ] opens all groups.']],
  [['Bảng quá nhiều cột?', 'Too many columns?'], ['Bấm Cột để ẩn, kéo để đổi thứ tự, kéo mép tiêu đề để đổi độ rộng. Chọn 20, 50 hoặc 100 dòng mỗi trang. Bảng nhớ cách chỉnh của bạn.', 'Click Columns to hide or reorder, drag a header edge to resize. Choose 20, 50 or 100 rows per page. Each table remembers your setup.']],
  [['Không thấy một trang hay một nút?', 'A page or button is missing?'], ['Bạn chưa có quyền đó. Nhờ người quản lý tài khoản cấp thêm ở Thiết lập, tab Nhân viên.', 'You do not have that permission. Ask an account manager to grant it in Settings, Staff tab.']],
  [['Vì sao tài xế không nhận được đơn?', 'Why can a driver not take an order?'], ['Ví tài xế phải đủ tiền thu hộ cộng phần nền tảng sẽ trừ. Tài xế cũng cần bật máy và đang không chạy chuyến khác.', 'The driver\'s wallet must cover the COD plus the platform\'s cut. They must also be online and not on another trip.']],
  [['Ghi sai một khoản tiền?', 'Recorded money wrongly?'], ['Không sửa hay xóa được bút toán. Mở Sổ giao dịch, bấm Đảo, rồi ghi lại cho đúng.', 'Entries cannot be edited or deleted. Open the Ledger, click Reverse, then record it correctly.']],
]

/** Tài khoản mẫu, chỉ hiện khi máy chủ có dữ liệu mẫu. Mật khẩu là DEMO_PASSWORD trong tệp .env. */
export const demo: [string, L][] = [
  ['admin, chu', ['Quản trị, chủ: mọi quyền', 'Administrator, owner: everything']],
  ['quanly', ['Quản lý vận hành', 'Operations manager']],
  ['quanlyhn', ['Quản lý vận hành, chỉ Hà Nội', 'Operations manager, Hanoi only']],
  ['dieuphoi, dieuphoihn', ['Điều phối; dieuphoihn chỉ Hà Nội', 'Dispatch; dieuphoihn Hanoi only']],
  ['truongca', ['Trưởng ca: nhóm tự tạo, cấp thêm sửa khách, thu hồi gom chuyến', 'Shift lead: custom group, extra customer editing, batching revoked']],
  ['doitac', ['Quản lý tài xế', 'Driver care']],
  ['ketoan', ['Kế toán, có bảng điều khiển riêng', 'Accountant, with a personal board']],
  ['cskh', ['Chăm sóc khách', 'Customer support']],
  ['0901000001 … 0901000015', ['Shop và khách lẻ, đăng nhập trang khách và app', 'Shops and individuals, customer site and app']],
  ['0911000001 … 0911000025', ['Tài xế, đăng nhập app', 'Drivers, app sign-in']],
]
