import 'dart:convert';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:latlong2/latlong.dart';
import 'package:shiphub/alerts.dart';
import 'package:shiphub/api.dart';
import 'package:shiphub/duty.dart';
import 'package:shiphub/main.dart';
import 'package:shiphub/map.dart';
import 'package:shiphub/screens/driver.dart';
import 'package:shiphub/screens/shell.dart';
import 'package:shiphub/ui.dart';

final sent = <http.Request>[];

/// Lệnh app gửi xuống phần Android: đổ chuông, hiện tin, tắt chuông.
final bells = <MethodCall>[];

/// Điện thoại đứng yên ở chợ Bến Thành.
class StillGps extends Gps {
  @override
  Future<({double lat, double lng})> now() async => (lat: 10.7725, lng: 106.698);
  @override
  Stream<({double lat, double lng, double heading})> follow() => const Stream.empty();
}

Map<String, dynamic> stop(int id, int seq, {String status = 'Pending', num cod = 0, int? at}) => {'id': id, 'seq': seq, 'tripSeq': at ?? seq, 'address': 'Số $id đường Lê Lợi', 'detail': '', 'lat': 10.77 + id * 0.004, 'lng': 106.69 + id * 0.003, 'name': 'Người $id', 'phone': '090500000$id', 'note': '', 'ref': '', 'cod': cod, 'status': status, 'arrivedAt': null, 'doneAt': null, 'receiver': '', 'failReason': '', 'pin': null, 'key': null};
Map<String, dynamic> order(int id, String status, List<Map<String, dynamic>> stops, {bool pin = false}) => {
      'id': id, 'code': 'SGTEST$id', 'status': status, 'service': 'Now', 'goods': 'Bánh kem', 'weightKg': 2, 'note': '', 'needPin': pin, 'payBy': 'ReceiverCash', 'due': 31000, 'estimated': true, 'line': '', 'nextStop': stops.last['id'], 'eta': 6, 'searchAt': '2026-12-25T01:00:00+00:00', 'scheduledAt': null, 'stars': null, 'cancelReason': '', 'cancelCost': 0,
      'vehicle': {'id': 1, 'name': 'Xe máy', 'icon': 'moto'}, 'customer': {'name': 'Shop Mộc An', 'phone': '0901000001'}, 'driver': {'fullName': 'Đặng Thanh Mai', 'phone': '0911000004', 'plate': '59X241632', 'vehicleName': 'Honda Vision', 'rating': 4.9, 'lat': 10.77, 'lng': 106.7},
      'fare': {'fareRoad': 31000, 'fareStops': 0, 'farePeak': 0, 'returnFee': 0, 'tolls': 0, 'discount': 0, 'cancelFee': 0, 'extras': []}, 'tollFees': [], 'stops': stops,
    };
Map<String, dynamic> brief(num km) => {'id': 9, 'code': 'CTEST', 'service': 'Now', 'vehicle': 'Xe máy', 'icon': 'moto', 'weightKg': 2, 'distanceM': 4900, 'line': '', 'orders': 1, 'net': 23405, 'need': 211000, 'cod': 200000, 'cash': 31000, 'goods': 'Bánh kem', 'extras': ['Giao tận tay'], 'km': km, 'stops': [stop(1, 0), stop(2, 1, cod: 200000)]};

/// Trạng thái máy chủ giả, đổi theo thao tác.
class World {
  String offer = 'none', delivering = 'Arrived';
  int? trip;
  bool online = false;
  List<Map<String, dynamic>> mail = [];
}

http.Client server(World w) => MockClient((r) async {
      sent.add(r);
      Object? body;
      Object state() => {'online': w.online, 'tripId': w.trip, 'now': '2026-12-25T01:00:00+00:00', 'open': 2, 'unread': w.mail.where((n) => n['read'] != true).length, 'news': w.mail.where((n) => n['read'] != true).firstOrNull, 'offer': w.offer == 'live' ? {'id': 5, 'seconds': 20, 'expiresAt': '2026-12-25T01:00:20+00:00', 'trip': brief(1.2)} : null};
      switch ('${r.method} ${r.url.path}') {
        case 'POST /api/public/login':
          if (jsonDecode(r.body)['password'] != 'dung') return http.Response.bytes(utf8.encode(jsonEncode({'message': 'Sai số điện thoại hoặc mật khẩu.'})), 401);
          body = {'token': 't'};
        case 'GET /api/public/catalog':
          body = {
            'hotline': '1900 0000', 'batchAt': ['10:30', '15:00'], 'regions': [{'id': 1, 'name': 'TP. Hồ Chí Minh', 'lat': 10.7769, 'lng': 106.7009}],
            'vehicles': [{'id': 1, 'name': 'Xe máy', 'icon': 'moto', 'maxKg': 30}, {'id': 4, 'name': 'Xe tải 1 tấn', 'icon': 'truck', 'maxKg': 1000}],
            'extras': [{'id': 3, 'name': 'Giao tận tay', 'kind': 'Fixed', 'amount': 5000, 'vehicleTypeIds': [], 'description': 'Lên tận cửa'}, {'id': 6, 'name': 'Bốc xếp hai đầu', 'kind': 'Fixed', 'amount': 110000, 'vehicleTypeIds': [4], 'description': 'Tại sàn xe'}],
          };
        case 'GET /api/public/map':
          body = {'provider': 'osm', 'tiles': 'https://tile.example/{z}/{x}/{y}.png'};
        case 'GET /api/public/places':
          body = [{'name': 'Landmark 81', 'address': 'Nguyễn Hữu Cảnh', 'lat': 10.7951, 'lng': 106.7218}];
        case 'GET /api/me/profile':
          body = {'profile': {'name': 'Cô Lan', 'phone': '0905111222', 'creditLimit': 0}, 'wallet': 0, 'cod': 0, 'open': 0};
        case 'GET /api/me/notices' || 'GET /api/driver/notices':
          body = {'unread': w.mail.where((n) => n['read'] != true).length, 'list': {'total': w.mail.length, 'items': w.mail}};
        case 'POST /api/me/notices/read' || 'POST /api/driver/notices/read':
          for (final n in w.mail) {
            n['read'] = true;
          }
        case 'GET /api/me/places':
          body = [{'id': 1, 'label': 'Kho chính', 'address': 'Chợ Bến Thành', 'detail': '', 'lat': 10.7725, 'lng': 106.698, 'name': '', 'phone': ''}];
        case 'POST /api/me/quote':
          body = {'distanceM': 4900, 'estimated': false, 'line': '', 'list': [for (final (id, n) in [(1, 31000), (4, 220000)]) {'vehicleTypeId': id, 'road': n, 'stops': 0, 'extras': [], 'peak': 0, 'peakName': '', 'peakPercent': 0, 'discount': 0, 'total': n, 'voucherNote': null, 'blocked': null}]};
        case 'POST /api/me/orders':
          body = {'id': 3, 'code': 'SGTEST3'};
        case 'GET /api/me/orders/3':
          body = {'order': order(3, 'Assigned', [stop(1, 0), stop(2, 1)]), 'photos': [], 'events': []};
        case 'GET /api/driver/profile':
          body = {'driver': {'id': 7, 'fullName': 'Đặng Thanh Mai', 'code': 'TX007M', 'status': 'Active', 'statusNote': '', 'plate': '59X241632', 'lat': 10.77, 'lng': 106.7, 'vehicleType': {'name': 'Xe máy', 'icon': 'moto'}}, 'expired': null, 'hotline': '1900 0000'};
        case 'GET /api/driver/state' || 'POST /api/driver/ping':
          body = state();
        case 'POST /api/driver/online':
          w.online = jsonDecode(r.body)['online'] == true;
          body = state();
        case 'POST /api/driver/offers/5/accept':
          w.offer = 'taken';
          w.trip = 9;
        case 'GET /api/driver/trips/9':
          body = {
            'trip': {'id': 9, 'code': 'CTEST', 'status': 'Active', 'service': 'Now', 'distanceM': 4900, 'line': '', 'net': 23405, 'cash': 31000, 'cod': 0, 'held': 211000},
            'orders': [order(3, 'Delivering', [stop(1, 0, status: 'Done'), stop(2, 1, status: w.delivering, cod: 200000)], pin: true)], 'photos': [],
          };
        case 'GET /api/driver/files' || 'GET /api/me/files':
          body = [];
        case 'GET /api/auth/me':
          body = {'user': {'id': 1, 'fullName': 'Lê Hoài Nam', 'role': 'Dispatcher', 'mustChangePassword': false}};
        case 'GET /api/live':
          body = {'drivers': [], 'trips': [{'id': 9, 'code': 'CTEST', 'status': 'Searching', 'icon': 'moto', 'searchAt': DateTime.now().toUtc().subtract(const Duration(minutes: 9)).toIso8601String(), 'openAt': null, 'alertAt': '2026-12-25T01:00:00+00:00', 'assignedAt': null, 'offer': null, 'driver': null, 'plate': null, 'line': '', 'orders': [{'id': 3, 'code': 'SGTEST3', 'status': 'Searching', 'goods': 'Bánh kem', 'customer': 'Shop Mộc An', 'codTotal': 0}], 'stops': [stop(1, 0), stop(2, 1)]}]};
        case 'GET /api/trips/9/candidates':
          body = {'need': 8000, 'list': [{'id': 7, 'fullName': 'Đặng Thanh Mai', 'phone': '0911000004', 'plate': '59X241632', 'rating': 4.9, 'km': 0.8, 'free': 500000, 'short_': false, 'busy': false, 'refused': false}, {'id': 8, 'fullName': 'Phạm Minh Linh', 'phone': '0911000005', 'plate': '59X241633', 'rating': 4.7, 'km': 1.1, 'free': 2000, 'short_': true, 'busy': false, 'refused': false}]};
        default:
          body = null;
      }
      return http.Response.bytes(utf8.encode(jsonEncode(body)), 200);
    });

Future<World> open(WidgetTester tester) async {
  sent.clear();
  bells.clear();
  tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(Alerts.channel, (c) async {
    bells.add(c);
    return null;
  });
  MapBox.tiles = false;
  Shell.gps = StillGps();
  tester.view.physicalSize = const Size(1080, 5600);
  tester.view.devicePixelRatio = 2.6;
  addTearDown(tester.view.reset);
  FlutterSecureStorage.setMockInitialValues({});
  final w = World(), api = Api(client: server(w));
  await tester.pumpWidget(ShipApp(api: api));
  await api.start();
  await tester.pump();
  return w;
}

Future<void> settle(WidgetTester tester) async {
  for (var i = 0; i < 9; i++) {
    await tester.pump(const Duration(milliseconds: 120));
  }
}

Future<void> login(WidgetTester tester, String who, {String password = 'dung'}) async {
  await tester.tap(find.byKey(Key(who)));
  await tester.pump();
  await tester.enterText(find.byKey(const Key('a')), who == 'staff' ? 'dieuphoi' : '0911000004');
  await tester.enterText(find.byKey(const Key('b')), password);
  await tester.tap(find.text('Đăng nhập'));
  await settle(tester);
}

/// Gỡ màn hình để dừng các bộ hẹn giờ tự tải lại.
Future<void> close(WidgetTester tester) => tester.pumpWidget(const SizedBox());

void main() {
  test('Số, tiền, đường vẽ', () {
    expect(money(1234567), '1.234.567');
    expect(km(4949), '4,9 km');
    expect(short(1250000), '1,3 tr');
    expect(decode(r'_p~iF~ps|U_ulLnnqC_mqNvxq`@').first, const LatLng(38.5, -120.2));
    expect(decode(r'_p~iF~ps|U_ulLnnqC_mqNvxq`@').length, 3);
  });

  test('Việc kế tiếp: lấy trước giao sau, trả hàng để cuối', () {
    final t = {'orders': [order(1, 'Returning', [stop(1, 0, status: 'Done'), stop(2, 1, status: 'Failed')]), order(2, 'Delivering', [stop(3, 0, status: 'Done', at: 1), stop(4, 1, at: 3)]), order(3, 'Assigned', [stop(5, 0, at: 2), stop(6, 1, at: 4)])]};
    final list = tasksOf(t);
    expect(list.map((x) => x.stop['id']), [5, 4, 6, 1]);
    expect(list.last.back, true);
  });

  testWidgets('Sai mật khẩu thì ở lại và báo lỗi', (tester) async {
    await open(tester);
    await login(tester, 'customer', password: 'sai');
    expect(find.text('Sai số điện thoại hoặc mật khẩu.'), findsOneWidget);
    await close(tester);
  });

  testWidgets('Tài xế bật máy, nhận lời mời, giao hàng có mã', (tester) async {
    final w = await open(tester);
    await login(tester, 'driver');
    expect(find.text('Bạn đang nghỉ'), findsOneWidget);
    w.offer = 'live';
    await tester.tap(find.text('Bật nhận đơn'));
    await settle(tester);
    expect(find.text('23.405 đ'), findsOneWidget);
    expect(find.textContaining('090500000'), findsNothing);
    await tester.tap(find.widgetWithText(FilledButton, 'Nhận đơn'));
    await settle(tester);
    expect(find.text('Giao hàng'), findsOneWidget);
    expect(find.text('Thu 231.000 đ'), findsOneWidget);
    await tester.enterText(find.byKey(const Key('pin')), '4821');
    await tester.tap(find.text('Đã giao'));
    await settle(tester);
    final done = sent.lastWhere((r) => r.url.path.endsWith('/stops/2/deliver'));
    expect(jsonDecode(done.body)['pin'], '4821');
    expect(jsonDecode(done.body)['lat'], 10.7725);
    await close(tester);
  });

  testWidgets('Khách chọn hai điểm, xem giá, đặt đơn', (tester) async {
    await open(tester);
    await login(tester, 'customer');
    await tester.tap(find.text('Lấy hàng ở đâu?'));
    await settle(tester);
    await tester.tap(find.text('Kho chính'));
    await settle(tester);
    await tester.tap(find.text('Dùng điểm này'));
    await settle(tester);
    await tester.tap(find.text('Giao tới đâu?'));
    await settle(tester);
    await tester.enterText(find.byKey(const Key('find')), 'landmark');
    await settle(tester);
    await tester.tap(find.text('Landmark 81'));
    await settle(tester);
    await tester.enterText(find.byKey(const Key('name')), 'Anh Tú');
    await tester.enterText(find.byKey(const Key('phone')), '0905333444');
    await tester.tap(find.text('Dùng điểm này'));
    await settle(tester);
    expect(find.text('Bốc xếp hai đầu, 110.000 đ'), findsNothing);
    await tester.enterText(find.byKey(const Key('goods')), 'Bánh kem');
    await tester.tap(find.widgetWithText(FilledButton, 'Đặt đơn'));
    await settle(tester);
    final placed = sent.lastWhere((r) => r.method == 'POST');
    expect(placed.url.path, '/api/me/orders');
    expect(jsonDecode(placed.body)['expectTotal'], 31000);
    expect(find.text('Tài xế đang tới lấy'), findsOneWidget);
    await close(tester);
  });

  testWidgets('Điều phối gán tay, người thiếu ví không gán được', (tester) async {
    await open(tester);
    await login(tester, 'staff');
    await tester.tap(find.text('Số 1 đường Lê Lợi'));
    await settle(tester);
    expect(find.text('Ví còn 2.000 đ'), findsOneWidget);
    final give = tester.widgetList<FilledButton>(find.widgetWithText(FilledButton, 'Gán')).toList();
    expect([give[0].onPressed != null, give[1].onPressed != null], [true, false]);
    await tester.tap(find.widgetWithText(FilledButton, 'Gán').first);
    await settle(tester);
    expect(jsonDecode(sent.lastWhere((r) => r.url.path == '/api/trips/9/assign').body)['driverId'], 7);
    await close(tester);
  });

  testWidgets('Tắt màn hình vẫn đổ chuông, lời mời hết thì chuông tắt', (tester) async {
    final w = await open(tester);
    await login(tester, 'driver');
    await tester.tap(find.text('Bật nhận đơn'));
    await settle(tester);
    for (final s in [AppLifecycleState.inactive, AppLifecycleState.hidden, AppLifecycleState.paused]) {
      tester.binding.handleAppLifecycleStateChanged(s);
    }
    w.offer = 'live';
    w.mail = [{'id': 41, 'kind': 'Money', 'title': 'Đã nạp 500.000 đ vào ví', 'body': 'Lệnh NAPX.', 'orderId': null, 'tripId': null, 'ticketId': null, 'at': '2026-12-25T01:00:00+00:00', 'read': false}];
    await tester.pump(const Duration(seconds: 5));
    await tester.pump(const Duration(seconds: 1));
    final shown = bells.where((c) => c.method == 'show').toList();
    expect(shown.map((c) => c.arguments['tag']), ['offer', 'n41']);
    expect(shown.first.arguments['title'], 'Đơn mới, bạn nhận 23.405 đ');
    expect(shown.first.arguments['seconds'], 20);
    bells.clear();
    w.offer = 'none';
    await tester.pump(const Duration(seconds: 5));
    await tester.pump(const Duration(seconds: 1));
    expect(bells.map((c) => c.method), ['cancel']);
    for (final s in [AppLifecycleState.hidden, AppLifecycleState.inactive, AppLifecycleState.resumed]) {
      tester.binding.handleAppLifecycleStateChanged(s);
    }
    await settle(tester);
    await close(tester);
  });

  testWidgets('Khách mở hộp thông báo, bấm tin thì vào đúng đơn', (tester) async {
    final w = await open(tester);
    w.mail = [{'id': 42, 'kind': 'Order', 'title': 'Đã có tài xế', 'body': 'Đặng Thanh Mai đang tới lấy.', 'orderId': 3, 'tripId': null, 'ticketId': null, 'at': '2026-12-25T01:00:00+00:00', 'read': false}];
    await login(tester, 'customer');
    expect(find.descendant(of: find.byType(Badge), matching: find.text('1')), findsOneWidget);
    await tester.tap(find.byTooltip('Thông báo, 1 chưa đọc'));
    await settle(tester);
    await tester.tap(find.text('Đã có tài xế'));
    await settle(tester);
    expect(find.text('Tài xế đang tới lấy'), findsOneWidget);
    expect(sent.any((r) => r.url.path == '/api/me/notices/read'), true);
    await close(tester);
  });
}
