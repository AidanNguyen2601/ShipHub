import 'package:flutter/material.dart';

import '../api.dart';
import '../ui.dart';

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});
  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  late String who = ApiScope.read(context).kind;
  late final server = TextEditingController(text: ApiScope.read(context).server);
  final a = TextEditingController(), b = TextEditingController();

  Future<void> enter() async {
    if (a.text.trim().isEmpty || b.text.isEmpty) return toast(context, who == 'staff' ? 'Nhập tên đăng nhập và mật khẩu.' : 'Nhập số điện thoại và mật khẩu.');
    await attempt(context, () => ApiScope.read(context).login(server.text, who, a.text.trim(), b.text));
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        backgroundColor: ink,
        body: SafeArea(
          child: Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(20),
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 440),
                child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  const Row(children: [Moc('0', 'next', size: 54), SizedBox(width: 12), Expanded(child: Text('ShipHub', style: TextStyle(fontSize: 38, fontWeight: FontWeight.w900, color: Colors.white)))]),
                  const SizedBox(height: 18),
                  Box(
                    padding: const EdgeInsets.all(18),
                    child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                      for (final (k, name, icon) in const [('customer', 'Tôi gửi hàng', Icons.inventory_2_outlined), ('driver', 'Tôi là tài xế', Icons.two_wheeler_outlined), ('staff', 'Nhân viên ShipHub', Icons.badge_outlined)])
                        Padding(
                          padding: const EdgeInsets.only(bottom: 6),
                          child: Material(
                            color: who == k ? blush : ground,
                            child: InkWell(key: Key(k), onTap: () => setState(() => who = k), child: Semantics(selected: who == k, button: true, child: Padding(padding: const EdgeInsets.all(12), child: Row(children: [Icon(icon, color: who == k ? hoa : slate), const SizedBox(width: 12), Expanded(child: Text(name, style: TextStyle(fontSize: 16, fontWeight: who == k ? FontWeight.w700 : FontWeight.w400)))])))),
                          ),
                        ),
                      const SizedBox(height: 10),
                      TextField(key: const Key('a'), controller: a, keyboardType: who == 'staff' ? null : TextInputType.phone, autocorrect: false, decoration: InputDecoration(labelText: who == 'staff' ? 'Tên đăng nhập' : 'Số điện thoại')),
                      const SizedBox(height: 12),
                      TextField(key: const Key('b'), controller: b, obscureText: true, onSubmitted: (_) => enter(), decoration: const InputDecoration(labelText: 'Mật khẩu')),
                      const SizedBox(height: 16),
                      BusyButton('Đăng nhập', enter),
                      if (who != 'staff') TextButton(onPressed: () => go(context, SignUpScreen(who: who, server: server.text)), child: Text(who == 'driver' ? 'Đăng ký chạy xe' : 'Tạo tài khoản mới')),
                      ExpansionTile(tilePadding: EdgeInsets.zero, shape: const Border(), title: const Text('Địa chỉ máy chủ', style: TextStyle(fontSize: 14, color: slate)), children: [Padding(padding: const EdgeInsets.only(top: 8, bottom: 4), child: TextField(controller: server, keyboardType: TextInputType.url, autocorrect: false, decoration: const InputDecoration(labelText: 'Địa chỉ')))]),
                    ]),
                  ),
                ]),
              ),
            ),
          ),
        ),
      );
}

/// Đăng ký khách hoặc tài xế.
class SignUpScreen extends StatefulWidget {
  const SignUpScreen({super.key, required this.who, required this.server});
  final String who, server;
  @override
  State<SignUpScreen> createState() => _SignUpScreenState();
}

class _SignUpScreenState extends State<SignUpScreen> {
  final name = TextEditingController(), phone = TextEditingController(), pass = TextEditingController(), plate = TextEditingController(), car = TextEditingController();
  Object? region, vehicle;
  String kind = 'Person', trouble = '';
  bool ready = false;
  bool get driver => widget.who == 'driver';

  @override
  void initState() {
    super.initState();
    load();
  }

  Future<void> load() async {
    final api = ApiScope.read(context)..aim(widget.server);
    try {
      await api.loadCatalog();
      if (mounted) {
        setState(() {
          ready = true;
          trouble = '';
        });
      }
    } on ApiException catch (e) {
      if (mounted) setState(() => trouble = e.message);
    }
  }

  Future<void> save() async {
    if (name.text.trim().isEmpty || phone.text.trim().isEmpty) return toast(context, 'Nhập tên và số điện thoại.');
    if (pass.text.length < 8) return toast(context, 'Mật khẩu cần ít nhất 8 ký tự.');
    if (driver && (region == null || vehicle == null || plate.text.trim().isEmpty)) return toast(context, 'Chọn khu vực, loại xe và nhập biển số.');
    final nav = Navigator.of(context);
    final ok = await attempt(context, () => ApiScope.read(context).signUp(widget.server, widget.who, driver ? {'fullName': name.text, 'phone': phone.text, 'password': pass.text, 'regionId': region, 'vehicleTypeId': vehicle, 'plate': plate.text, 'vehicleName': car.text} : {'name': name.text, 'phone': phone.text, 'password': pass.text, 'kind': kind}));
    if (ok) nav.popUntil((r) => r.isFirst);
  }

  @override
  Widget build(BuildContext context) {
    final cat = ApiScope.of(context).catalog;
    Widget field(TextEditingController c, String label, {TextInputType? type, bool hide = false}) => Padding(padding: const EdgeInsets.only(bottom: 12), child: TextField(controller: c, keyboardType: type, obscureText: hide, decoration: InputDecoration(labelText: label)));
    Widget pick(String label, String list, Object? value, ValueChanged<Object?> on) => Padding(padding: const EdgeInsets.only(bottom: 12), child: DropdownButtonFormField<Object>(initialValue: value, isExpanded: true, decoration: InputDecoration(labelText: label), items: [for (final r in cat[list] as List? ?? []) DropdownMenuItem<Object>(value: r['id'], child: Text('${r['name']}'))], onChanged: on));
    return Scaffold(
      appBar: AppBar(title: Text(driver ? 'Đăng ký chạy xe' : 'Tạo tài khoản')),
      body: !ready
          ? Center(child: trouble.isEmpty ? const CircularProgressIndicator() : Column(mainAxisSize: MainAxisSize.min, children: [Text(trouble), const SizedBox(height: 12), OutlinedButton(onPressed: load, child: const Text('Tải lại'))]))
          : Rows(children: [
              if (!driver) Padding(padding: const EdgeInsets.only(bottom: 14), child: SegmentedButton<String>(segments: const [ButtonSegment(value: 'Person', label: Text('Cá nhân')), ButtonSegment(value: 'Shop', label: Text('Shop'))], selected: {kind}, showSelectedIcon: false, onSelectionChanged: (v) => setState(() => kind = v.first))),
              field(name, driver ? 'Họ và tên' : 'Họ tên hoặc tên shop'),
              field(phone, 'Số điện thoại', type: TextInputType.phone),
              field(pass, 'Mật khẩu, ít nhất 8 ký tự', hide: true),
              if (driver) ...[pick('Khu vực chạy', 'regions', region, (v) => region = v), pick('Loại xe', 'vehicles', vehicle, (v) => vehicle = v), field(plate, 'Biển số'), field(car, 'Hiệu xe'), const Padding(padding: EdgeInsets.only(bottom: 14), child: Text('Sau bước này, bạn chụp căn cước, giấy phép lái xe, đăng ký xe và bảo hiểm để được duyệt.', style: TextStyle(color: slate)))],
              BusyButton(driver ? 'Gửi đăng ký' : 'Tạo tài khoản', save),
            ]),
    );
  }
}

class PasswordScreen extends StatefulWidget {
  const PasswordScreen({super.key, this.forced = false});
  final bool forced;
  @override
  State<PasswordScreen> createState() => _PasswordScreenState();
}

class _PasswordScreenState extends State<PasswordScreen> {
  final now = TextEditingController(), next = TextEditingController(), again = TextEditingController();
  Future<void> save() async {
    if (next.text.length < 8) return toast(context, 'Mật khẩu mới cần ít nhất 8 ký tự.');
    if (next.text != again.text) return toast(context, 'Hai lần nhập chưa giống nhau.');
    if (await attempt(context, () => ApiScope.read(context).changePassword(now.text, next.text), 'Đã đổi mật khẩu.') && mounted && !widget.forced) Navigator.pop(context);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Đổi mật khẩu'), actions: [if (widget.forced) TextButton(onPressed: ApiScope.read(context).logout, child: const Text('Đăng xuất', style: TextStyle(color: Colors.white)))]),
        body: Rows(children: [
          if (widget.forced) const Padding(padding: EdgeInsets.only(bottom: 12), child: Text('Tài khoản mới cấp cần đổi mật khẩu trước khi dùng.')),
          for (final (label, c) in [('Mật khẩu hiện tại', now), ('Mật khẩu mới', next), ('Nhập lại mật khẩu mới', again)]) Padding(padding: const EdgeInsets.only(bottom: 12), child: TextField(controller: c, obscureText: true, decoration: InputDecoration(labelText: label))),
          BusyButton('Đổi mật khẩu', save),
        ]),
      );
}
