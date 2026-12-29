import 'dart:async';

import 'package:flutter/material.dart';

import '../alerts.dart';
import '../api.dart';
import '../duty.dart';
import '../ui.dart';
import 'customer.dart';
import 'driver.dart';
import 'login.dart';
import 'notices.dart';
import 'staff.dart';
import 'wallet.dart';

typedef Dest = ({String name, IconData icon, Widget page});

/// Các mục ở thanh dưới theo người dùng; mỗi người chỉ thấy việc của mình.
List<Dest> destinations(Api api) {
  if (api.kind == 'driver') {
    return const [
      (name: 'Nhận đơn', icon: Icons.two_wheeler_outlined, page: DriverHome()),
      (name: 'Tự chọn', icon: Icons.list_alt_outlined, page: OpenPage()),
      (name: 'Ví', icon: Icons.account_balance_wallet_outlined, page: WalletPage()),
      (name: 'Hồ sơ', icon: Icons.person_outline, page: DriverProfile()),
    ];
  }
  if (api.kind == 'customer') {
    return const [
      (name: 'Đặt đơn', icon: Icons.add_location_alt_outlined, page: NewOrderPage()),
      (name: 'Đơn hàng', icon: Icons.receipt_long_outlined, page: MyOrdersPage()),
      (name: 'Ví', icon: Icons.account_balance_wallet_outlined, page: WalletPage()),
      (name: 'Tài khoản', icon: Icons.person_outline, page: CustomerProfile()),
    ];
  }
  const Dest wait = (name: 'Chờ tài xế', icon: Icons.hourglass_empty, page: TripsPage());
  const Dest run = (name: 'Đang chạy', icon: Icons.route_outlined, page: TripsPage(running: true));
  const Dest map = (name: 'Bản đồ', icon: Icons.map_outlined, page: LiveMapPage());
  const Dest orders = (name: 'Đơn hàng', icon: Icons.receipt_long_outlined, page: StaffOrdersPage());
  const Dest today = (name: 'Hôm nay', icon: Icons.today_outlined, page: TodayPage());
  return switch (api.role) {
    'Dispatcher' => const [wait, run, map, orders],
    'Admin' || 'Owner' || 'Operations' => const [today, wait, run, map, orders],
    _ => const [today, orders],
  };
}

/// Ca chạy của tài xế, dùng chung cho mọi trang con.
class DutyScope extends InheritedNotifier<Duty> {
  const DutyScope({super.key, required Duty duty, required super.child}) : super(notifier: duty);
  static Duty of(BuildContext c) => c.dependOnInheritedWidgetOfExactType<DutyScope>()!.notifier!;
}

class Shell extends StatefulWidget {
  const Shell({super.key});
  static Gps? gps;
  @override
  State<Shell> createState() => _ShellState();
}

class _ShellState extends State<Shell> with WidgetsBindingObserver {
  int tab = 0, unread = 0;
  Duty? duty;
  Timer? _look;
  Object? _seen;
  bool _primed = false;

  @override
  void initState() {
    super.initState();
    final api = ApiScope.read(context);
    WidgetsBinding.instance.addObserver(this);
    if (api.kind == 'driver') {
      duty = Duty(api, gps: Shell.gps)..start();
      duty!.fresh.addListener(() => _nudge(duty?.fresh.value));
    }
    if (api.kind == 'customer') {
      _check();
      _look = Timer.periodic(const Duration(seconds: 25), (_) => _check());
    }
    if (api.kind != 'staff') Alerts.start(api, open: _open, changed: () => duty != null ? duty!.refresh() : _check());
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState s) {
    if (s != AppLifecycleState.resumed) return;
    if (duty != null) {
      Alerts.hush();
      duty!.refresh();
    } else {
      _check();
    }
  }

  /// Khách: xem có tin mới không.
  Future<void> _check() async {
    final api = ApiScope.read(context);
    if (api.kind != 'customer' || api.token == null) return;
    try {
      final r = await api.get('/notices');
      if (!mounted) return;
      final top = (r['list']['items'] as List).where((n) => n['read'] != true).firstOrNull as Json?;
      if (r['unread'] != unread) setState(() => unread = r['unread'] as int);
      if (top != null && top['id'] != _seen) {
        _seen = top['id'];
        if (_primed) Alerts.away ? Alerts.show(top) : _nudge(top);
      }
      _primed = true;
    } on ApiException {
      // Lần sau thử lại.
    }
  }

  void _nudge(Json? n) {
    if (n == null || !mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text('${n['title']}'), duration: const Duration(seconds: 6), persist: false, action: SnackBarAction(label: 'Xem', onPressed: () => _open({'kind': n['kind'], 'order': n['orderId'], 'trip': n['tripId'], 'ticket': n['ticketId']}))));
  }

  /// Mở đúng trang của một thông báo.
  void _open(Json d) {
    if (!mounted) return;
    final driver = duty != null, order = int.tryParse('${d['order']}'), ticket = int.tryParse('${d['ticket']}');
    Navigator.of(context).popUntil((r) => r.isFirst);
    switch (d['kind']) {
      case 'Offer' || 'Trip':
        setState(() => tab = 0);
        duty?.refresh();
      case 'Money':
        setState(() => tab = 2);
      case 'Account':
        setState(() => tab = 3);
      case 'Ticket' when ticket != null:
        go(context, TicketPage(ticket));
      case 'Order' when order != null && !driver:
        go(context, OrderPage(order));
      default:
        _inbox();
    }
  }

  Future<void> _inbox() async {
    await go(context, NoticesPage(open: _open));
    await (duty != null ? duty!.refresh() : _check());
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _look?.cancel();
    duty?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context);
    final list = destinations(api);
    final i = tab < list.length ? tab : 0;
    final name = switch (api.kind) { 'driver' => '${api.me?['driver']?['fullName']}', 'customer' => '${api.me?['profile']?['name']}', _ => '${api.me?['user']?['fullName']}\n${roleNames[api.role]}' };
    final page = Scaffold(
      appBar: AppBar(
        title: Text(list[i].name),
        actions: [
          if (api.kind != 'staff') duty == null ? Bell(unread, _inbox) : ListenableBuilder(listenable: duty!, builder: (_, _) => Bell(duty!.unread, _inbox)),
          PopupMenuButton<String>(
            tooltip: 'Tài khoản',
            icon: const Icon(Icons.more_vert),
            onSelected: (v) async {
              if (v == 'pw') {
                await go(context, const PasswordScreen());
              } else {
                if (duty?.online == true) await attempt(context, () => duty!.turn(false));
                if (api.kind != 'staff') await Alerts.leave(api);
                await api.logout();
              }
            },
            itemBuilder: (_) => [PopupMenuItem(enabled: false, child: Text(name, style: const TextStyle(color: ink))), const PopupMenuItem(value: 'pw', child: Text('Đổi mật khẩu')), const PopupMenuItem(value: 'out', child: Text('Đăng xuất'))],
          ),
        ],
      ),
      body: list[i].page,
      bottomNavigationBar: NavigationBar(selectedIndex: i, onDestinationSelected: (v) => setState(() => tab = v), destinations: [for (final d in list) NavigationDestination(icon: Icon(d.icon), label: d.name)]),
    );
    final d = duty;
    if (d == null) return page;
    return DutyScope(duty: d, child: Builder(builder: (context) => Stack(children: [page, if (DutyScope.of(context).offer != null) Positioned.fill(child: OfferSheet(DutyScope.of(context).offer!, key: ValueKey(DutyScope.of(context).offer!['id'])))])));
  }
}
