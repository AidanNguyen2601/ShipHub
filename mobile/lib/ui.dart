import 'dart:async';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:url_launcher/url_launcher.dart';

import 'api.dart';

const ink = Color(0xFF2F2833), hoa = Color(0xFFC2185B), blush = Color(0xFFF8DCE7), sun = Color(0xFFEBA900), leaf = Color(0xFF22744A), rust = Color(0xFFB4380C), slate = Color(0xFF655D6A), line = Color(0xFFD3D7D1), ground = Color(0xFFEDEFEC);

/// Cho mọi màn hình truy cập [Api] và tự vẽ lại khi phiên thay đổi.
class ApiScope extends InheritedNotifier<Api> {
  const ApiScope({super.key, required Api api, required super.child}) : super(notifier: api);
  static Api of(BuildContext c) => c.dependOnInheritedWidgetOfExactType<ApiScope>()!.notifier!;
  static Api read(BuildContext c) => c.getInheritedWidgetOfExactType<ApiScope>()!.notifier!;
}

// ---------- Ngày, số ----------
String _2(int n) => n.toString().padLeft(2, '0');
String isoDate(DateTime d) => '${d.year}-${_2(d.month)}-${_2(d.day)}';

/// Mốc giờ có múi giờ được đổi sang giờ Việt Nam, vì mọi giờ hẹn là giờ tại nơi giao.
DateTime at(Object? v) {
  final d = DateTime.parse(v as String);
  return d.isUtc ? d.add(const Duration(hours: 7)) : d;
}

String dm(Object? v) {
  final d = v is DateTime ? v : at(v);
  return '${_2(d.day)}/${_2(d.month)}';
}

String date(Object? v) => v == null ? '' : '${dm(v)}/${(v is DateTime ? v : at(v)).year}';
String hm(Object? v) {
  final d = at(v);
  return '${_2(d.hour)}:${_2(d.minute)}';
}

String ago(Object? v) {
  final m = DateTime.now().difference(DateTime.parse(v as String)).inMinutes;
  return m < 60 ? '${m < 0 ? 0 : m} phút' : m < 1440 ? '${m ~/ 60} giờ ${m % 60} phút' : '${m ~/ 1440} ngày';
}

/// 1.234,5; tối đa ba số lẻ.
String q(Object? v) {
  if (v == null) return '';
  final n = ((v as num) * 1000).round() / 1000;
  final parts = n.abs().toString().split('.');
  final whole = parts[0].replaceAllMapped(RegExp(r'\B(?=(\d{3})+(?!\d))'), (_) => '.');
  final dec = parts.length > 1 && parts[1] != '0' ? ',${parts[1]}' : '';
  return '${n < 0 ? '-' : ''}$whole$dec';
}

String money(Object? v) => q((v as num? ?? 0).round());
String dong(Object? v) => '${money(v)} đ';

/// Số tiền gọn cho ô tổng: 1,2 tỷ, 45 tr.
String short(num v) => v.abs() >= 1e9 ? '${q((v / 1e8).round() / 10)} tỷ' : v.abs() >= 1e6 ? '${q((v / 1e5).round() / 10)} tr' : money(v);

/// Đọc số tiền người dùng gõ, bỏ mọi dấu phân nhóm.
num parseMoney(String s) => num.tryParse(s.replaceAll(RegExp(r'[^\d]'), '')) ?? 0;

// ---------- Nhãn ----------
const roleNames = {'Admin': 'Quản trị', 'Owner': 'Chủ', 'Operations': 'Quản lý vận hành', 'Dispatcher': 'Điều phối', 'DriverCare': 'Quản lý tài xế', 'Accountant': 'Kế toán', 'Support': 'Chăm sóc khách'};
const orderNames = {'Waiting': 'Chờ tới giờ', 'Searching': 'Đang tìm tài xế', 'Assigned': 'Tài xế đang tới lấy', 'AtPickup': 'Đang lấy hàng', 'Delivering': 'Đang giao', 'Returning': 'Đang trả hàng', 'Completed': 'Hoàn tất', 'Cancelled': 'Đã hủy'};
const serviceNames = {'Now': 'Giao ngay', 'SameDay': 'Trong ngày'};
const payNames = {'SenderCash': 'Người gửi trả tiền mặt', 'ReceiverCash': 'Người nhận trả tiền mặt', 'Wallet': 'Trừ ví ShipHub'};
const driverNames = {'Pending': 'Chờ duyệt', 'NeedMore': 'Cần bổ sung', 'Active': 'Đã duyệt', 'Suspended': 'Tạm khóa', 'Rejected': 'Bị từ chối'};
const docNames = {'portrait': 'Ảnh chân dung', 'citizen1': 'Căn cước mặt trước', 'citizen2': 'Căn cước mặt sau', 'license': 'Giấy phép lái xe', 'vehicle': 'Đăng ký xe', 'insurance': 'Bảo hiểm xe', 'plate': 'Ảnh xe và biển số'};
const cashNames = {'TopUp': 'Nạp ví', 'Withdraw': 'Rút ví', 'CodPayout': 'Nhận tiền thu hộ'};
const cashStates = {'Waiting': 'Chờ xử lý', 'Done': 'Đã xong', 'Refused': 'Từ chối'};
const ticketNames = {'Lost': 'Thất lạc', 'Damaged': 'Hư hỏng', 'Late': 'Giao trễ', 'Attitude': 'Thái độ', 'Money': 'Tiền cước, thu hộ', 'Other': 'Khác'};
const banks = {'970436': 'Vietcombank', '970415': 'VietinBank', '970418': 'BIDV', '970405': 'Agribank', '970407': 'Techcombank', '970422': 'MB Bank', '970416': 'ACB', '970432': 'VPBank', '970423': 'TPBank', '970403': 'Sacombank', '970437': 'HDBank', '970441': 'VIB', '970443': 'SHB', '970448': 'OCB', '970426': 'MSB'};
String km(Object? meters) => '${q(((meters as num? ?? 0) / 100).round() / 10)} km';

/// 95 phút thành 1 giờ 35.
String mins(Object? v) {
  final m = (v as num? ?? 0).round();
  return m < 60 ? '$m phút' : '${m ~/ 60} giờ${m % 60 == 0 ? '' : ' ${m % 60}'}';
}

/// Trong hôm nay chỉ ghi giờ.
String when(Object? v) => v == null ? '' : date(v) == date(DateTime.now()) ? hm(v) : '${hm(v)} ${dm(v)}';
String low(Object? v) => '$v'.isEmpty ? '' : '$v'[0].toLowerCase() + '$v'.substring(1);

/// Màu nền và chữ của nhãn trạng thái; luôn đi cùng chữ.
(Color, Color) tint(String s) => switch (s) {
      'Searching' || 'Pending' || 'NeedMore' || 'Waiting' || 'Open' => (const Color(0xFFFBE6AE), const Color(0xFF4E3800)),
      'Assigned' || 'AtPickup' || 'Delivering' || 'Working' => (blush, const Color(0xFF7D0B3B)),
      'Completed' || 'Done' || 'Active' => (const Color(0xFFD3EADC), const Color(0xFF0E4F2E)),
      'Returning' || 'Suspended' || 'Rejected' || 'Refused' => (const Color(0xFFF8DACE), const Color(0xFF842504)),
      _ => (const Color(0xFFE3E6E1), const Color(0xFF4C4650)),
    };

class Tag extends StatelessWidget {
  const Tag(this.text, this.state, {super.key});
  final String text, state;
  @override
  Widget build(BuildContext context) {
    final (bg, fg) = tint(state);
    return Container(padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4), decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(4)), child: Text(text, style: TextStyle(color: fg, fontSize: 13, fontWeight: FontWeight.w600)));
  }
}

// ---------- Thao tác ----------
void toast(BuildContext c, String text) => ScaffoldMessenger.of(c)
  ..hideCurrentSnackBar()
  ..showSnackBar(SnackBar(content: Text(text)));

/// Chạy một thao tác, báo kết quả; trả về true nếu thành công.
Future<bool> attempt(BuildContext c, Future<void> Function() action, [String? ok]) async {
  try {
    await action();
    if (ok != null && c.mounted) toast(c, ok);
    return true;
  } on ApiException catch (e) {
    if (c.mounted) toast(c, e.message);
    return false;
  }
}

Future<bool> confirm(BuildContext c, String title, String text, String action) async =>
    await showDialog<bool>(
      context: c,
      builder: (d) => AlertDialog(title: Text(title), content: Text(text), actions: [
        TextButton(onPressed: () => Navigator.pop(d, false), child: Text('Quay lại')),
        TextButton(onPressed: () => Navigator.pop(d, true), child: Text(action, style: const TextStyle(fontWeight: FontWeight.w700))),
      ]),
    ) ??
    false;

/// Hỏi một dòng chữ; null khi quay lại.
Future<String?> ask(BuildContext c, String title, String label, String action, {bool money = false, String first = ''}) async {
  final text = TextEditingController(text: first);
  final r = await showDialog<String>(
    context: c,
    builder: (d) => AlertDialog(title: Text(title), content: TextField(controller: text, autofocus: true, keyboardType: money ? TextInputType.number : TextInputType.text, decoration: InputDecoration(labelText: label, suffixText: money ? 'đ' : null)), actions: [
      TextButton(onPressed: () => Navigator.pop(d), child: Text('Quay lại')),
      TextButton(onPressed: () => Navigator.pop(d, text.text.trim()), child: Text(action, style: const TextStyle(fontWeight: FontWeight.w700))),
    ]),
  );
  return r;
}

Future<T?> go<T>(BuildContext c, Widget page) => Navigator.push<T>(c, MaterialPageRoute(builder: (_) => page));

// ---------- Tải dữ liệu ----------
/// Tải dữ liệu, hiển thị chờ và lỗi, kéo để làm mới. Đổi [path] thì tải lại.
class Loader extends StatefulWidget {
  const Loader({super.key, required this.path, required this.builder, this.every});
  final String path;

  /// Tự tải lại sau mỗi khoảng này.
  final Duration? every;
  final Widget Function(BuildContext context, dynamic data, Future<void> Function() reload) builder;
  @override
  State<Loader> createState() => _LoaderState();
}

class _LoaderState extends State<Loader> {
  dynamic data;
  String? error;
  bool loaded = false;
  Timer? timer;

  @override
  void initState() {
    super.initState();
    load();
    if (widget.every != null) timer = Timer.periodic(widget.every!, (_) => load());
  }

  @override
  void dispose() {
    timer?.cancel();
    super.dispose();
  }

  @override
  void didUpdateWidget(Loader old) {
    super.didUpdateWidget(old);
    if (old.path != widget.path) {
      loaded = false;
      data = null;
      load();
    }
  }

  Future<void> load() async {
    final path = widget.path;
    try {
      final d = await ApiScope.read(context).get(path);
      if (mounted && path == widget.path) {
        setState(() {
          data = d;
          error = null;
          loaded = true;
        });
      }
    } on ApiException catch (e) {
      if (mounted && path == widget.path) {
        setState(() {
          error = e.message;
          loaded = true;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    if (!loaded) return const Center(child: Padding(padding: EdgeInsets.all(32), child: CircularProgressIndicator()));
    if (error != null && data == null) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisSize: MainAxisSize.min, children: [Text(error!, textAlign: TextAlign.center), const SizedBox(height: 12), OutlinedButton(onPressed: load, child: Text('Tải lại'))]),
        ),
      );
    }
    final body = RefreshIndicator(onRefresh: load, child: widget.builder(context, data, load));
    if (error == null) return body;
    // Mất mạng: vẫn cho xem số liệu cũ nhưng nói rõ.
    return Column(children: [
      Container(width: double.infinity, color: rust, padding: const EdgeInsets.all(10), child: Text('$error ${'Đang hiện số liệu cũ.'}', style: const TextStyle(color: Colors.white))),
      Expanded(child: body),
    ]);
  }
}

// ---------- Khối giao diện ----------
/// Danh sách cuộn được, có dòng chữ khi trống.
class Rows extends StatelessWidget {
  const Rows({super.key, required this.children, this.empty = ''});
  final List<Widget> children;
  final String empty;
  @override
  Widget build(BuildContext context) => ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(14, 14, 14, 96),
        children: children.isEmpty ? [Padding(padding: const EdgeInsets.all(40), child: Text(empty, textAlign: TextAlign.center, style: const TextStyle(color: slate, fontSize: 16)))] : children,
      );
}

/// Khung trắng viền mảnh dùng chung.
class Box extends StatelessWidget {
  const Box({super.key, required this.child, this.onTap, this.color, this.border, this.padding = const EdgeInsets.all(14)});
  final Widget child;
  final VoidCallback? onTap;
  final Color? color, border;
  final EdgeInsets padding;
  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(bottom: 10),
        child: Material(
          color: color ?? Colors.white,
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(5), side: BorderSide(color: border ?? line, width: border == null ? 1 : 2)),
          clipBehavior: Clip.antiAlias,
          child: InkWell(onTap: onTap, child: Padding(padding: padding, child: child)),
        ),
      );
}

class Heading extends StatelessWidget {
  const Heading(this.text, {super.key, this.trailing});
  final String text;
  final Widget? trailing;
  @override
  Widget build(BuildContext context) => Padding(padding: const EdgeInsets.fromLTRB(2, 12, 2, 8), child: Row(children: [Expanded(child: Text(text, style: const TextStyle(fontSize: 19, fontWeight: FontWeight.w600, color: ink))), if (trailing != null) trailing!]));
}

/// Một dòng nhãn và giá trị, giá trị canh phải.
class Line extends StatelessWidget {
  const Line(this.label, this.value, {super.key, this.bold = false, this.note = '', this.color});
  final String label, value, note;
  final bool bold;
  final Color? color;
  @override
  Widget build(BuildContext context) {
    final style = TextStyle(fontSize: bold ? 17 : 15, fontWeight: bold ? FontWeight.w700 : FontWeight.w400, color: color);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
        Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text(label, style: style), if (note.isNotEmpty) Text(note, style: const TextStyle(color: slate, fontSize: 13))])),
        const SizedBox(width: 12),
        Flexible(child: Text(value, textAlign: TextAlign.right, style: style.copyWith(fontFeatures: const [FontFeature.tabularFigures()]))),
      ]),
    );
  }
}

/// Ô số lớn kèm chú thích.
class Figure extends StatelessWidget {
  const Figure(this.value, this.label, {super.key, this.color = ink});
  final String value, label;
  final Color color;
  @override
  Widget build(BuildContext context) => Box(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [FittedBox(child: Text(value, style: TextStyle(fontSize: 29, fontWeight: FontWeight.w600, color: color))), Text(label, style: const TextStyle(color: slate, fontSize: 13.5))]));
}

/// Các ô xếp hai cột.
class Pairs extends StatelessWidget {
  const Pairs(this.children, {super.key});
  final List<Widget> children;
  @override
  Widget build(BuildContext context) => Column(children: [
        for (var i = 0; i < children.length; i += 2)
          IntrinsicHeight(child: Row(crossAxisAlignment: CrossAxisAlignment.stretch, children: [Expanded(child: children[i]), const SizedBox(width: 10), Expanded(child: i + 1 < children.length ? children[i + 1] : const SizedBox())])),
      ]);
}

/// Nút tự khóa khi đang xử lý để không gửi hai lần.
class BusyButton extends StatefulWidget {
  const BusyButton(this.label, this.onPressed, {super.key, this.quiet = false, this.color});
  final String label;
  final Color? color;
  final Future<void> Function()? onPressed;
  final bool quiet;
  @override
  State<BusyButton> createState() => _BusyButtonState();
}

class _BusyButtonState extends State<BusyButton> {
  bool busy = false;
  Future<void> _run() async {
    setState(() => busy = true);
    try {
      await widget.onPressed!();
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final on = busy || widget.onPressed == null ? null : _run;
    final child = busy ? const SizedBox.square(dimension: 20, child: CircularProgressIndicator(strokeWidth: 2)) : Text(widget.label, textAlign: TextAlign.center);
    return widget.quiet ? OutlinedButton(onPressed: on, child: child) : FilledButton(onPressed: on, style: widget.color == null ? null : FilledButton.styleFrom(backgroundColor: widget.color), child: child);
  }
}

/// Ảnh của một đối tượng (stop:1, goods:2, doc-license:3); chụp thêm nếu được phép.
class Attachments extends StatefulWidget {
  const Attachments(this.owner, {super.key, this.canAdd = true, this.label = 'Chụp ảnh', this.onCount, this.gallery = false});
  final String owner, label;
  final bool canAdd;
  final bool gallery;
  final ValueChanged<int>? onCount;
  @override
  State<Attachments> createState() => _AttachmentsState();
}

class _AttachmentsState extends State<Attachments> {
  List<dynamic> files = [];
  bool busy = false;
  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    try {
      final r = await ApiScope.read(context).get('/files?owner=${widget.owner}');
      if (mounted) setState(() => files = r as List? ?? []);
      if (mounted) widget.onCount?.call(files.length);
    } on ApiException {
      // Phần phụ, không chặn màn hình chính.
    }
  }

  Future<void> shoot() async {
    final x = await ImagePicker().pickImage(source: widget.gallery ? ImageSource.gallery : ImageSource.camera, maxWidth: 1600, imageQuality: 85);
    if (x == null || !mounted) return;
    setState(() => busy = true);
    final ok = await attempt(context, () => ApiScope.read(context).upload(widget.owner, x.path), 'Đã thêm ảnh.');
    if (!mounted) return;
    setState(() => busy = false);
    if (ok) await load();
  }

  @override
  Widget build(BuildContext context) => Wrap(spacing: 8, runSpacing: 8, crossAxisAlignment: WrapCrossAlignment.center, children: [
        for (final f in files) Shot(f),
        if (widget.canAdd) OutlinedButton.icon(onPressed: busy ? null : shoot, icon: const Icon(Icons.photo_camera_outlined), label: Text(busy ? 'Đang gửi ảnh' : widget.label)),
      ]);
}

/// Ảnh nhỏ, chạm để xem to.
class Shot extends StatelessWidget {
  const Shot(this.file, {super.key});
  final dynamic file;
  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context);
    Widget image(BoxFit fit, [double? w, double? h]) => Image.network(api.photoUrl(file['id']), headers: api.headers, width: w, height: h, fit: fit, cacheWidth: w == null ? null : 320, errorBuilder: (_, _, _) => SizedBox(width: w ?? 200, height: h ?? 200, child: const ColoredBox(color: line, child: Icon(Icons.image_outlined, color: slate))));
    return Semantics(
      button: true,
      label: 'Xem ảnh',
      child: InkWell(
        onTap: () => showDialog<void>(context: context, builder: (d) => Dialog.fullscreen(backgroundColor: Colors.black, child: Stack(children: [Center(child: InteractiveViewer(child: image(BoxFit.contain))), SafeArea(child: IconButton(tooltip: 'Đóng', onPressed: () => Navigator.pop(d), icon: const Icon(Icons.close, color: Colors.white)))]))),
        child: image(BoxFit.cover, 104, 78),
      ),
    );
  }
}

// ---------- Cột cây số, mặt đường, xe ----------
/// Mỗi điểm dừng là một cột cây số, chỏm màu theo trạng thái.
class Moc extends StatelessWidget {
  const Moc(this.number, this.state, {super.key, this.size = 40});
  final String number, state;
  final double size;
  static Color cap(String s) => switch (s) { 'next' || 'Arrived' => hoa, 'Done' => leaf, 'Failed' || 'Returned' => sun, _ => const Color(0xFF9B94A0) };
  @override
  Widget build(BuildContext context) => Semantics(label: 'Điểm $number', excludeSemantics: true, child: CustomPaint(size: Size(size * .78, size), painter: _MocPaint(number, cap(state))));
}

class _MocPaint extends CustomPainter {
  _MocPaint(this.number, this.cap);
  final String number;
  final Color cap;
  @override
  void paint(Canvas c, Size z) {
    final k = z.height / 36, edge = Paint()..color = ink..style = PaintingStyle.stroke..strokeWidth = 1.8 * k;
    c.translate((z.width - 28 * k) / 2, 0);
    final body = Path()..moveTo(4 * k, 33 * k)..lineTo(4 * k, 13 * k)..arcToPoint(Offset(24 * k, 13 * k), radius: Radius.circular(10 * k))..lineTo(24 * k, 33 * k)..close();
    final top = Path()..moveTo(4 * k, 14.5 * k)..lineTo(4 * k, 13 * k)..arcToPoint(Offset(24 * k, 13 * k), radius: Radius.circular(10 * k))..lineTo(24 * k, 14.5 * k)..close();
    c.drawPath(body, Paint()..color = Colors.white);
    c.drawPath(body, edge);
    c.drawPath(top, Paint()..color = cap);
    c.drawPath(top, edge);
    c.drawLine(Offset(1.5 * k, 33.5 * k), Offset(26.5 * k, 33.5 * k), Paint()..color = ink..strokeWidth = 3 * k..strokeCap = StrokeCap.round);
    final t = TextPainter(text: TextSpan(text: number, style: TextStyle(fontFamily: 'Overpass', fontWeight: FontWeight.w900, fontSize: 12.5 * k, color: ink, height: 1)), textDirection: TextDirection.ltr)..layout();
    t.paint(c, Offset(14 * k - t.width / 2, 24.6 * k - t.height / 2));
  }

  @override
  bool shouldRepaint(_MocPaint old) => old.number != number || old.cap != cap;
}

/// Một chặng: cột cây số bên trái, vạch đường nối xuống cột kế.
class Leg extends StatelessWidget {
  const Leg({super.key, required this.number, required this.state, required this.child, this.last = false, this.onTap});
  final String number, state;
  final Widget child;
  final bool last;
  final VoidCallback? onTap;
  @override
  Widget build(BuildContext context) => InkWell(
        onTap: onTap,
        child: IntrinsicHeight(
          child: Row(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Column(children: [Moc(number, state), if (!last) Expanded(child: CustomPaint(size: const Size(11, 14), painter: _RoadPaint(state == 'Done' || state == 'Returned')))]),
            const SizedBox(width: 12),
            Expanded(child: Padding(padding: EdgeInsets.only(bottom: last ? 0 : 18, top: 2), child: child)),
          ]),
        ),
      );
}

class _RoadPaint extends CustomPainter {
  _RoadPaint(this.done);
  final bool done;
  @override
  void paint(Canvas c, Size z) {
    c.drawRect(Offset.zero & z, Paint()..color = done ? const Color(0xFF4A434E) : const Color(0xFFB5AEB9));
    final p = Paint()..color = Colors.white..strokeWidth = 2;
    for (var y = 4.0; y < z.height; y += 13) {
      c.drawLine(Offset(z.width / 2, y), Offset(z.width / 2, (y + 7).clamp(0, z.height)), p);
    }
  }

  @override
  bool shouldRepaint(_RoadPaint old) => old.done != done;
}

IconData vehicleIcon(Object? icon) => switch (icon) { 'trike' => Icons.electric_rickshaw_outlined, 'van' => Icons.airport_shuttle_outlined, 'truck' => Icons.local_shipping_outlined, _ => Icons.two_wheeler_outlined };

/// Dải trạng thái có vạch màu bên trái.
class Band extends StatelessWidget {
  const Band(this.title, this.text, {super.key, this.state = 'Delivering'});
  final String title, text, state;
  @override
  Widget build(BuildContext context) {
    final (bg, fg) = tint(state);
    return Container(
      width: double.infinity,
      margin: const EdgeInsets.only(bottom: 12),
      decoration: BoxDecoration(color: bg, border: Border(left: BorderSide(color: fg, width: 6))),
      padding: const EdgeInsets.fromLTRB(14, 11, 14, 8),
      child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text(title, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700)), if (text.isNotEmpty) Text(text)]),
    );
  }
}

/// Mở ứng dụng gọi điện hoặc chỉ đường.
Future<void> launch(BuildContext c, String url) async {
  if (!await launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication) && c.mounted) toast(c, 'Điện thoại chưa có ứng dụng để mở.');
}

Future<void> call(BuildContext c, Object? phone) => launch(c, 'tel:$phone');

/// Chọn một dòng trong danh sách dài, có ô tìm.
Future<dynamic> pickFrom(BuildContext c, String title, List<dynamic> list, String Function(dynamic) name, [String Function(dynamic)? note]) => showModalBottomSheet<dynamic>(
      context: c,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => _Picker(title, list, name, note),
    );

class _Picker extends StatefulWidget {
  const _Picker(this.title, this.list, this.name, this.note);
  final String title;
  final List<dynamic> list;
  final String Function(dynamic) name;
  final String Function(dynamic)? note;
  @override
  State<_Picker> createState() => _PickerState();
}

class _PickerState extends State<_Picker> {
  String find = '';
  @override
  Widget build(BuildContext context) {
    final list = widget.list.where((x) => fold(widget.name(x)).contains(fold(find))).toList();
    return SizedBox(
      height: MediaQuery.sizeOf(context).height * .8,
      child: Padding(
        padding: EdgeInsets.fromLTRB(14, 14, 14, MediaQuery.viewInsetsOf(context).bottom),
        child: Column(children: [
          Heading(widget.title),
          if (widget.list.length > 8) TextField(autocorrect: false, decoration: const InputDecoration(prefixIcon: Icon(Icons.search), hintText: 'Tìm'), onChanged: (v) => setState(() => find = v)),
          Expanded(child: ListView(children: [for (final x in list) ListTile(contentPadding: const EdgeInsets.symmetric(horizontal: 4), title: Text(widget.name(x)), subtitle: widget.note == null ? null : Text(widget.note!(x)), onTap: () => Navigator.pop(context, x))])),
        ]),
      ),
    );
  }
}

/// Bỏ dấu tiếng Việt để tìm kiếm.
String fold(String s) {
  const from = 'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ', to = 'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd';
  return s.toLowerCase().split('').map((c) => from.contains(c) ? to[from.indexOf(c)] : c).join();
}
