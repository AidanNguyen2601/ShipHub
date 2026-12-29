import 'dart:async';

import 'package:flutter/material.dart';
import 'package:latlong2/latlong.dart';

import '../api.dart';
import '../map.dart';
import '../ui.dart';
import 'wallet.dart';

/// Một điểm đang nhập.
class Point {
  String address = '', detail = '', name = '', phone = '', note = '', ref = '';
  double? lat, lng;
  num cod = 0;
  bool get placed => lat != null && lng != null;
  bool get full => placed && name.trim().isNotEmpty && phone.replaceAll(RegExp(r'\D'), '').length >= 9;
  Json toJson() => {'lat': lat, 'lng': lng, 'address': address, 'detail': detail, 'name': name, 'phone': phone, 'note': note, 'cod': cod, 'ref': ref};
}

class NewOrderPage extends StatefulWidget {
  const NewOrderPage({super.key});
  @override
  State<NewOrderPage> createState() => _NewOrderPageState();
}

class _NewOrderPageState extends State<NewOrderPage> {
  List<Point> stops = [Point(), Point()];
  String service = 'Now', pay = 'SenderCash', voucher = '';
  int? vehicle;
  final extras = <int>{};
  bool pin = false;
  final goods = TextEditingController(), weight = TextEditingController(), note = TextEditingController();
  Json? quote;
  String trouble = '';
  bool asking = false;
  int turn = 0;

  @override
  void initState() {
    super.initState();
    final p = ApiScope.read(context).me?['profile'] as Json?;
    stops.first
      ..name = '${p?['name'] ?? ''}'
      ..phone = '${p?['phone'] ?? ''}';
  }

  dynamic get pick => (quote?['list'] as List?)?.where((x) => x['vehicleTypeId'] == vehicle).firstOrNull;

  Future<void> price() async {
    if (!stops.every((s) => s.placed)) return setState(() => quote = null);
    final me = ++turn;
    setState(() {
      asking = true;
      trouble = '';
    });
    try {
      final r = await ApiScope.read(context).post('/quote', {'stops': [for (final s in stops) {'lat': s.lat, 'lng': s.lng}], 'service': service, 'extraIds': extras.toList(), 'voucher': voucher.isEmpty ? null : voucher});
      if (!mounted || me != turn) return;
      setState(() {
        quote = r as Json;
        final list = r['list'] as List;
        if (!list.any((x) => x['vehicleTypeId'] == vehicle)) vehicle = (list.where((x) => x['blocked'] == null).firstOrNull ?? list.first)['vehicleTypeId'];
      });
    } on ApiException catch (e) {
      if (mounted && me == turn) {
        setState(() {
          quote = null;
          trouble = e.message;
        });
      }
    }
    if (mounted && me == turn) setState(() => asking = false);
  }

  Future<void> edit(int i) async {
    final ok = await go<bool>(context, PointPage(stops[i], pickup: i == 0, near: stops.where((s) => s.placed).firstOrNull));
    if (ok == true) await price();
  }

  Future<void> submit() async {
    final bad = stops.indexWhere((s) => !s.full);
    if (bad >= 0) {
      toast(context, bad == 0 ? 'Điền đủ người gửi.' : 'Điền đủ người nhận.');
      return edit(bad);
    }
    if (goods.text.trim().isEmpty) return toast(context, 'Nhập loại hàng.');
    final p = pick;
    if (p == null) return;
    if (p['voucherNote'] != null) return toast(context, '${p['voucherNote']}');
    dynamic made;
    final ok = await attempt(context, () async => made = await ApiScope.read(context).post('/orders', {'vehicleTypeId': vehicle, 'service': service, 'stops': [for (final s in stops) s.toJson()], 'goods': goods.text, 'weightKg': num.tryParse(weight.text.replaceAll(',', '.')) ?? 0, 'note': note.text, 'extraIds': extras.toList(), 'payBy': pay, 'voucher': voucher.isEmpty ? null : voucher, 'needPin': pin, 'expectTotal': p['total']}));
    if (!mounted) return;
    if (!ok) return price();
    final first = stops.first;
    setState(() {
      stops = [first, Point()];
      quote = null;
      extras.clear();
      voucher = '';
      goods.clear();
      weight.clear();
      note.clear();
    });
    await go(context, OrderPage(made['id'] as int));
  }

  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context), p = pick, list = quote?['list'] as List? ?? [];
    final wallet = (api.me?['wallet'] as num? ?? 0) + (api.me?['profile']?['creditLimit'] as num? ?? 0);
    final extra = (api.catalog['extras'] as List? ?? []).where((e) => (e['vehicleTypeIds'] as List).isEmpty || (e['vehicleTypeIds'] as List).contains(vehicle));
    return Column(children: [
      Expanded(
        child: Rows(children: [
          SegmentedButton<String>(segments: const [ButtonSegment(value: 'Now', label: Text('Giao ngay')), ButtonSegment(value: 'SameDay', label: Text('Trong ngày'))], selected: {service}, showSelectedIcon: false, onSelectionChanged: (v) { service = v.first; price(); setState(() {}); }),
          if (service == 'SameDay') Padding(padding: const EdgeInsets.only(top: 8), child: Text('Gom chuyến lúc ${(api.catalog['batchAt'] as List? ?? []).join(', ')}, giá rẻ hơn.', style: const TextStyle(color: slate))),
          const SizedBox(height: 14),
          Box(
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              for (final (i, s) in stops.indexed)
                Leg(
                  number: '$i',
                  state: s.full ? 'Pending' : 'next',
                  last: i == stops.length - 1,
                  onTap: () => edit(i),
                  child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                    Expanded(child: s.placed ? Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text(s.address, style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600)), Text(s.full ? '${s.name}, ${s.phone}${s.cod > 0 ? ', thu hộ ${dong(s.cod)}' : ''}' : 'Bấm để điền tên và số điện thoại', style: TextStyle(color: s.full ? slate : rust))]) : Padding(padding: const EdgeInsets.only(top: 8), child: Text(i == 0 ? 'Lấy hàng ở đâu?' : 'Giao tới đâu?', style: const TextStyle(fontSize: 17, color: slate)))),
                    if (stops.length > 2 && i > 0) IconButton(tooltip: 'Bỏ điểm này', onPressed: () { stops.removeAt(i); price(); setState(() {}); }, icon: const Icon(Icons.close, size: 20)),
                  ]),
                ),
              if (stops.length < 16) Align(alignment: Alignment.centerLeft, child: TextButton.icon(onPressed: () { setState(() => stops.add(Point())); if (pay == 'ReceiverCash') pay = 'SenderCash'; edit(stops.length - 1); }, icon: const Icon(Icons.add), label: const Text('Thêm điểm giao'))),
            ]),
          ),
          if (trouble.isNotEmpty) Band(trouble, '', state: 'Returning'),
          if (list.isNotEmpty) ...[
            Heading('Chọn xe', trailing: Text('${km(quote!['distanceM'])}${quote!['estimated'] == true ? ', ước tính' : ''}', style: const TextStyle(color: slate))),
            for (final x in list)
              Box(
                color: vehicle == x['vehicleTypeId'] ? blush : null,
                border: vehicle == x['vehicleTypeId'] ? hoa : null,
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                onTap: x['blocked'] != null ? null : () { vehicle = x['vehicleTypeId']; extras.removeWhere((e) => !extraFits(api, e, vehicle)); price(); setState(() {}); },
                child: Row(children: [Icon(vehicleIcon(api.vehicle(x['vehicleTypeId'])['icon']), size: 28), const SizedBox(width: 12), Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${api.vehicle(x['vehicleTypeId'])['name']}', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16)), Text(x['blocked'] == null ? 'Tới ${q(api.vehicle(x['vehicleTypeId'])['maxKg'])} kg' : '${x['blocked']}', style: const TextStyle(color: slate, fontSize: 13.5))])), Text(dong(x['total']), style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16))]),
              ),
            if (extra.isNotEmpty) const Heading('Dịch vụ thêm'),
            for (final e in extra) CheckboxListTile(contentPadding: EdgeInsets.zero, dense: true, controlAffinity: ListTileControlAffinity.leading, value: extras.contains(e['id']), onChanged: (v) { v == true ? extras.add(e['id'] as int) : extras.remove(e['id']); price(); setState(() {}); }, title: Text('${e['name']}, ${e['kind'] == 'Percent' ? '${q(e['amount'])}% cước' : dong(e['amount'])}', style: const TextStyle(fontSize: 15.5)), subtitle: Text('${e['description']}')),
            const Heading('Hàng gửi'),
            TextField(key: const Key('goods'), controller: goods, decoration: const InputDecoration(labelText: 'Loại hàng')),
            const SizedBox(height: 10),
            TextField(controller: weight, keyboardType: const TextInputType.numberWithOptions(decimal: true), decoration: const InputDecoration(labelText: 'Cân nặng', suffixText: 'kg')),
            const SizedBox(height: 10),
            TextField(controller: note, decoration: const InputDecoration(labelText: 'Dặn tài xế (nếu có)')),
            const Heading('Thanh toán'),
            RadioGroup<String>(
              groupValue: pay,
              onChanged: (v) => setState(() => pay = v ?? pay),
              child: Column(children: [
                for (final k in payNames.keys) RadioListTile<String>(contentPadding: EdgeInsets.zero, dense: true, value: k, enabled: k != 'ReceiverCash' || stops.length == 2, title: Text('${payNames[k]}${k == 'Wallet' ? ' (còn ${dong(wallet < 0 ? 0 : wallet)})' : ''}', style: const TextStyle(fontSize: 15.5))),
              ]),
            ),
            CheckboxListTile(contentPadding: EdgeInsets.zero, dense: true, controlAffinity: ListTileControlAffinity.leading, value: pin, onChanged: (v) => setState(() => pin = v ?? false), title: const Text('Người nhận đọc mã mới giao', style: TextStyle(fontSize: 15.5))),
            Box(
              onTap: () async {
                final v = await ask(context, 'Mã giảm giá', 'Nhập mã', 'Dùng', first: voucher);
                if (v == null) return;
                voucher = v.toUpperCase();
                await price();
              },
              child: Line('Mã giảm giá', voucher.isEmpty ? 'Nhập mã' : voucher, note: '${p?['voucherNote'] ?? ''}'),
            ),
            if (p != null) Box(child: Column(children: [Line('Cước đường', dong(p['road'])), if ((p['stops'] as num) > 0) Line('Điểm giao thêm', dong(p['stops'])), for (final e in p['extras'] as List) Line('${e['name']}', dong(e['amount'])), if ((p['peak'] as num) > 0) Line('${p['peakName']}, tăng ${q(p['peakPercent'])}%', dong(p['peak'])), if ((p['discount'] as num) > 0) Line('Mã giảm giá', '-${dong(p['discount'])}', color: leaf)])),
          ],
        ]),
      ),
      if (p != null)
        Container(
          color: Colors.white,
          padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
          child: Row(children: [Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, mainAxisSize: MainAxisSize.min, children: [const Text('Tổng cước', style: TextStyle(color: slate)), FittedBox(child: Text(dong(p['total']), style: const TextStyle(fontSize: 25, fontWeight: FontWeight.w900, height: 1.1)))])), const SizedBox(width: 12), Expanded(child: BusyButton('Đặt đơn', asking ? null : submit))]),
        ),
    ]);
  }
}

bool extraFits(Api api, int id, int? vehicle) {
  final e = (api.catalog['extras'] as List? ?? []).where((x) => x['id'] == id).firstOrNull;
  final only = e?['vehicleTypeIds'] as List? ?? [];
  return only.isEmpty || only.contains(vehicle);
}

/// Chọn một điểm: tìm địa chỉ hoặc bấm lên bản đồ, rồi điền người liên hệ.
class PointPage extends StatefulWidget {
  const PointPage(this.p, {super.key, required this.pickup, this.near});
  final Point p;
  final bool pickup;
  final Point? near;
  @override
  State<PointPage> createState() => _PointPageState();
}

class _PointPageState extends State<PointPage> {
  late final find = TextEditingController(text: widget.p.address), detail = TextEditingController(text: widget.p.detail), name = TextEditingController(text: widget.p.name), phone = TextEditingController(text: widget.p.phone), cod = TextEditingController(text: widget.p.cod > 0 ? money(widget.p.cod) : '');
  late double? lat = widget.p.lat, lng = widget.p.lng;
  List<dynamic> hits = [], saved = [];
  Timer? wait;
  int turn = 0;

  @override
  void initState() {
    super.initState();
    ApiScope.read(context).get('/places').then((r) { if (mounted) setState(() => saved = r as List? ?? []); }, onError: (_) {});
  }

  @override
  void dispose() {
    wait?.cancel();
    super.dispose();
  }

  void typed(String s) {
    wait?.cancel();
    setState(() => lat = lng = null);
    if (s.trim().length < 3) return setState(() => hits = []);
    wait = Timer(const Duration(milliseconds: 450), () async {
      final me = ++turn, near = widget.near;
      final api = ApiScope.read(context);
      final region = (api.catalog['regions'] as List? ?? []).firstOrNull;
      final (at, on) = near?.placed == true ? (near!.lat, near.lng) : (region?['lat'], region?['lng']);
      try {
        final r = await api.open('GET', '/places?q=${Uri.encodeQueryComponent(s)}${at == null ? '' : '&lat=$at&lng=$on'}');
        if (mounted && me == turn) setState(() => hits = r as List? ?? []);
      } on ApiException {
        // Vẫn chọn được trên bản đồ.
      }
    });
  }

  void take(dynamic h) => setState(() {
        lat = (h['lat'] as num).toDouble();
        lng = (h['lng'] as num).toDouble();
        hits = [];
        if (h['label'] != null) {
          find.text = '${h['address']}';
          detail.text = '${h['detail'] ?? ''}';
          if ('${h['name']}'.isNotEmpty) name.text = '${h['name']}';
          if ('${h['phone']}'.isNotEmpty) phone.text = '${h['phone']}';
        } else {
          find.text = ['${h['name']}', '${h['address']}'].where((x) => x.isNotEmpty).join(', ');
        }
        FocusScope.of(context).unfocus();
      });

  Future<void> tap(LatLng p) async {
    setState(() {
      lat = p.latitude;
      lng = p.longitude;
      hits = [];
      find.text = 'Vị trí ${p.latitude.toStringAsFixed(5)}, ${p.longitude.toStringAsFixed(5)}';
    });
    try {
      final r = await ApiScope.read(context).open('GET', '/places/at?lat=${p.latitude}&lng=${p.longitude}');
      final a = ['${r['name']}', '${r['address']}'].where((x) => x.isNotEmpty).join(', ');
      if (mounted && a.isNotEmpty && lat == p.latitude) setState(() => find.text = a);
    } on ApiException {
      // Giữ tọa độ làm địa chỉ.
    }
  }

  void save() {
    if (lat == null || find.text.trim().isEmpty) return toast(context, 'Chọn địa chỉ trong danh sách hoặc trên bản đồ.');
    if (name.text.trim().isEmpty || phone.text.replaceAll(RegExp(r'\D'), '').length < 9) return toast(context, 'Điền tên và số điện thoại.');
    widget.p
      ..address = find.text.trim()
      ..lat = lat
      ..lng = lng
      ..detail = detail.text
      ..name = name.text
      ..phone = phone.text
      ..cod = parseMoney(cod.text);
    Navigator.pop(context, true);
  }

  @override
  Widget build(BuildContext context) {
    final list = find.text.isEmpty ? saved : hits;
    final here = lat == null ? null : LatLng(lat!, lng!);
    return Scaffold(
      appBar: AppBar(title: Text(widget.pickup ? 'Nơi lấy hàng' : 'Nơi giao')),
      body: Column(children: [
        SizedBox(height: 210, child: MapBox(markers: [if (here != null) mocAt({'lat': lat, 'lng': lng}, widget.pickup ? '0' : '1', 'next')], center: widget.near?.placed == true ? LatLng(widget.near!.lat!, widget.near!.lng!) : null, fit: '$lat', onTap: tap)),
        Expanded(
          child: Rows(children: [
            TextField(key: const Key('find'), controller: find, onChanged: typed, decoration: const InputDecoration(labelText: 'Tìm địa chỉ, hoặc bấm lên bản đồ', prefixIcon: Icon(Icons.search))),
            for (final h in list) ListTile(contentPadding: EdgeInsets.zero, title: Text('${h['label'] ?? ('${h['name']}'.isEmpty ? h['address'] : h['name'])}', style: const TextStyle(fontWeight: FontWeight.w600)), subtitle: Text('${h['address']}'), onTap: () => take(h)),
            if (lat != null) ...[
              const SizedBox(height: 12),
              TextField(key: const Key('name'), controller: name, decoration: InputDecoration(labelText: widget.pickup ? 'Tên người gửi' : 'Tên người nhận')),
              const SizedBox(height: 10),
              TextField(key: const Key('phone'), controller: phone, keyboardType: TextInputType.phone, decoration: const InputDecoration(labelText: 'Số điện thoại')),
              const SizedBox(height: 10),
              TextField(controller: detail, decoration: const InputDecoration(labelText: 'Lầu, số căn, dặn thêm')),
              if (!widget.pickup) ...[const SizedBox(height: 10), TextField(controller: cod, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Thu hộ (nếu có)', suffixText: 'đ'))],
              const SizedBox(height: 14),
              BusyButton('Dùng điểm này', () async => save()),
            ],
          ]),
        ),
      ]),
    );
  }
}

class MyOrdersPage extends StatefulWidget {
  const MyOrdersPage({super.key});
  @override
  State<MyOrdersPage> createState() => _MyOrdersPageState();
}

class _MyOrdersPageState extends State<MyOrdersPage> {
  String tab = 'open';
  @override
  Widget build(BuildContext context) => Column(children: [
        Padding(padding: const EdgeInsets.fromLTRB(14, 14, 14, 0), child: SegmentedButton<String>(segments: const [ButtonSegment(value: 'open', label: Text('Đang giao')), ButtonSegment(value: 'done', label: Text('Xong')), ButtonSegment(value: 'cancelled', label: Text('Đã hủy'))], selected: {tab}, showSelectedIcon: false, onSelectionChanged: (v) => setState(() => tab = v.first))),
        Expanded(child: OrderList('/orders?tab=$tab&size=50', open: (id) => OrderPage(id))),
      ]);
}

/// Danh sách đơn dùng chung cho khách và nhân viên.
class OrderList extends StatelessWidget {
  const OrderList(this.path, {super.key, required this.open, this.staff = false});
  final String path;
  final bool staff;
  final Widget Function(int id) open;
  @override
  Widget build(BuildContext context) => Loader(
        path: path,
        every: const Duration(seconds: 12),
        builder: (context, r, reload) => Rows(empty: 'Không có đơn nào.', children: [
          for (final o in r['items'] as List)
            Box(
              onTap: () async {
                await go(context, open(o['id'] as int));
                await reload();
              },
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Row(children: [Icon(vehicleIcon(o['icon']), size: 22), const SizedBox(width: 8), Expanded(child: Text('${o['code']}', style: const TextStyle(fontWeight: FontWeight.w700))), Tag('${orderNames[o['status']]}', '${o['status']}')]),
                const SizedBox(height: 6),
                Text('${o['to']}${o['drops'] > 1 ? ' và ${o['drops'] - 1} điểm khác' : ''}', style: const TextStyle(fontSize: 16)),
                if (staff) Text('${o['customer']}${o['driver'] == null ? '' : ', tài xế ${o['driver']}'}'),
                Text('${when(o['createdAt'])}, ${low(serviceNames[o['service']])}, cước ${dong(o['due'])}${(o['codTotal'] as num) > 0 ? ', thu hộ ${dong(o['codTotal'])}' : ''}', style: const TextStyle(color: slate, fontSize: 14)),
              ]),
            ),
        ]),
      );
}

/// Đường đi của một đơn với các cột cây số.
List<Widget> roadOf(Json o, {bool pins = false}) {
  final stops = (o['stops'] as List).cast<Json>();
  return [
    for (final (i, s) in stops.indexed)
      Leg(
        number: '${s['seq']}',
        state: s['id'] == o['nextStop'] && s['status'] == 'Pending' ? 'next' : '${s['status']}',
        last: i == stops.length - 1,
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text('${s['name']}, ${s['phone']}', style: const TextStyle(fontWeight: FontWeight.w700)),
          Text('${s['address']}${'${s['detail']}'.isEmpty ? '' : ', ${s['detail']}'}'),
          if (s['doneAt'] != null) Text('${s['seq'] == 0 ? 'Đã lấy hàng' : s['status'] == 'Done' ? '${s['receiver']} đã nhận' : 'Chưa giao được'} lúc ${when(s['doneAt'])}', style: const TextStyle(color: slate)),
          if ('${s['failReason']}'.isNotEmpty) Text('${s['failReason']}', style: const TextStyle(color: rust)),
          if ((s['cod'] as num) > 0) Text('Thu hộ ${dong(s['cod'])}'),
          if (pins && '${s['pin'] ?? ''}'.isNotEmpty && s['status'] != 'Done') Text('Mã nhận hàng ${s['pin']}', style: const TextStyle(fontWeight: FontWeight.w700)),
        ]),
      ),
  ];
}

Widget mapOf(Json o) => SizedBox(height: 250, child: MapBox(markers: [for (final s in (o['stops'] as List)) mocAt(s, '${s['seq']}', s['id'] == o['nextStop'] ? 'next' : '${s['status']}'), if (o['driver']?['lat'] != null) carAt(o['driver'], o['vehicle']['icon'])], line: decode('${o['line'] ?? ''}'), dashed: o['estimated'] == true, fit: '${o['id']}'));

List<Widget> billOf(Json o) {
  final f = o['fare'] as Json;
  if (o['status'] == 'Cancelled') return [Line('Phí hủy', dong(f['cancelFee']), bold: true)];
  return [Line('Cước đường', dong(f['fareRoad'])), if ((f['fareStops'] as num) > 0) Line('Điểm giao thêm', dong(f['fareStops'])), for (final e in f['extras'] as List) Line('${e['name']}', dong(e['amount'])), if ((f['farePeak'] as num) > 0) Line('Tăng theo giờ', dong(f['farePeak'])), if ((f['returnFee'] as num) > 0) Line('Phí hoàn hàng', dong(f['returnFee'])), if ((f['tolls'] as num) > 0) Line('Cầu đường, phí chờ', dong(f['tolls'])), if ((f['discount'] as num) > 0) Line('Mã giảm giá', '-${dong(f['discount'])}', color: leaf), Line('Tổng cước', dong(o['due']), bold: true, note: '${payNames[o['payBy']]}')];
}

class OrderPage extends StatefulWidget {
  const OrderPage(this.id, {super.key});
  final int id;
  @override
  State<OrderPage> createState() => _OrderPageState();
}

class _OrderPageState extends State<OrderPage> {
  int stars = 5;
  final say = TextEditingController();
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Theo dõi đơn')),
        body: Loader(
          path: '/orders/${widget.id}',
          every: const Duration(seconds: 5),
          builder: (context, r, reload) {
            final o = r['order'] as Json, d = o['driver'] as Json?, status = '${o['status']}', photos = r['photos'] as List;
            final open = status != 'Completed' && status != 'Cancelled', early = open && status != 'Delivering' && status != 'Returning';
            return Rows(children: [
              mapOf(o),
              const SizedBox(height: 12),
              Band('${orderNames[status]}', status == 'Cancelled' ? '${o['cancelReason']}' : status == 'Searching' ? 'Từ ${when(o['searchAt'])}' : status == 'Waiting' ? (o['service'] == 'SameDay' ? 'Đơn vào đợt gom gần nhất' : 'Hẹn lấy ${when(o['scheduledAt'])}') : o['eta'] != null ? 'Tới điểm kế tiếp sau khoảng ${mins(o['eta'])}' : '', state: status),
              if (d != null)
                Box(child: Row(children: [
                  Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${d['fullName']}', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 17)), Text('${d['plate']}, ${d['vehicleName']}'), Text('${q(d['rating'])} sao', style: const TextStyle(color: slate))])),
                  if (open) IconButton.filled(tooltip: 'Gọi tài xế', onPressed: () => call(context, d['phone']), icon: const Icon(Icons.call)),
                ])),
              for (final f in (o['tollFees'] as List).where((f) => f['status'] == 'Pending'))
                Box(color: const Color(0xFFFBE6AE), child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [Text('Tài xế khai ${f['name']} ${dong(f['amount'])}', style: const TextStyle(fontWeight: FontWeight.w700)), const SizedBox(height: 10), Row(children: [for (final (yes, label) in const [(false, 'Từ chối'), (true, 'Đồng ý trả')]) Expanded(child: Padding(padding: EdgeInsets.only(left: yes ? 10 : 0), child: BusyButton(label, () async { if (await attempt(context, () => ApiScope.read(context).post('/orders/${widget.id}/tolls/${f['id']}?yes=$yes'))) await reload(); }, quiet: !yes)))])])),
              if (status == 'Completed' && o['stars'] == null)
                Box(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                  const Text('Chuyến này thế nào?', style: TextStyle(fontWeight: FontWeight.w700)),
                  Row(mainAxisAlignment: MainAxisAlignment.center, children: [for (var i = 1; i <= 5; i++) IconButton(tooltip: '$i sao', onPressed: () => setState(() => stars = i), icon: Icon(i <= stars ? Icons.star : Icons.star_border, color: sun, size: 32))]),
                  TextField(controller: say, decoration: const InputDecoration(labelText: 'Nhận xét (không bắt buộc)')),
                  const SizedBox(height: 10),
                  BusyButton('Gửi đánh giá', () async { if (await attempt(context, () => ApiScope.read(context).post('/orders/${widget.id}/rate', {'stars': stars, 'review': say.text}), 'Cảm ơn bạn đã đánh giá.')) await reload(); }),
                ])),
              ...roadOf(o, pins: true),
              if (photos.isNotEmpty) ...[const Heading('Ảnh lấy và giao hàng'), Wrap(spacing: 8, runSpacing: 8, children: [for (final f in photos) Shot(f)])],
              const SizedBox(height: 12),
              Box(child: Column(children: billOf(o))),
              if (early) ...[Attachments('goods:${o['id']}', label: 'Thêm ảnh hàng', gallery: true), const SizedBox(height: 12)],
              BusyButton('Báo vấn đề', () async { await report(context, orderId: widget.id); }, quiet: true),
              if (early)
                TextButton(
                  onPressed: () async {
                    final fee = o['cancelCost'] as num? ?? 0;
                    final why = await pickFrom(context, fee > 0 ? 'Hủy đơn, phí ${dong(fee)}' : 'Hủy đơn, không mất phí', const ['Đặt nhầm địa chỉ', 'Không cần giao nữa', 'Chờ lâu quá', 'Muốn đổi loại xe'], (x) => '$x');
                    if (why != null && context.mounted && await attempt(context, () => ApiScope.read(context).post('/orders/${widget.id}/cancel', {'reason': why}), 'Đã hủy đơn.')) await reload();
                  },
                  child: const Text('Hủy đơn', style: TextStyle(color: rust)),
                ),
            ]);
          },
        ),
      );
}

class CustomerProfile extends StatelessWidget {
  const CustomerProfile({super.key});
  @override
  Widget build(BuildContext context) => Loader(
        path: '/profile',
        builder: (context, r, reload) {
          final p = r['profile'] as Json;
          return Rows(children: [
            Box(child: Column(children: [Line('Tên', '${p['name']}', bold: true), Line('Số điện thoại', '${p['phone']}'), Line('Email', '${p['email']}'.isEmpty ? 'Chưa có' : '${p['email']}'), Line('Nhận tiền thu hộ về', '${p['bankAccount']}'.isEmpty ? 'Chưa có' : '${banks[p['bankBin']] ?? ''} ${p['bankAccount']}')])),
            BusyButton('Sửa thông tin', () async { await go(context, ProfileForm(p)); await reload(); }, quiet: true),
            const SizedBox(height: 12),
            const HelpBox(),
            const Text('Nhập nhiều đơn từ Excel và nối phần mềm bán hàng có trên trang web.', style: TextStyle(color: slate)),
          ]);
        },
      );
}

class ProfileForm extends StatefulWidget {
  const ProfileForm(this.p, {super.key});
  final Json p;
  @override
  State<ProfileForm> createState() => _ProfileFormState();
}

class _ProfileFormState extends State<ProfileForm> {
  static const names = {'name': 'Họ tên hoặc tên shop', 'email': 'Email', 'address': 'Địa chỉ', 'invoiceName': 'Tên trên hóa đơn', 'taxCode': 'Mã số thuế', 'bankAccount': 'Số tài khoản', 'bankHolder': 'Chủ tài khoản'};
  late final text = {for (final k in names.keys) k: TextEditingController(text: '${widget.p[k] ?? ''}')};
  late String? bank = banks.containsKey(widget.p['bankBin']) ? '${widget.p['bankBin']}' : null;
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Thông tin tài khoản')),
        body: Rows(children: [
          for (final k in names.keys) ...[
            if (k == 'bankAccount') ...[const Heading('Nhận tiền thu hộ'), Padding(padding: const EdgeInsets.only(bottom: 12), child: DropdownButtonFormField<String>(initialValue: bank, isExpanded: true, decoration: const InputDecoration(labelText: 'Ngân hàng'), items: [for (final b in banks.entries) DropdownMenuItem(value: b.key, child: Text(b.value))], onChanged: (v) => bank = v))],
            Padding(padding: const EdgeInsets.only(bottom: 12), child: TextField(controller: text[k], decoration: InputDecoration(labelText: names[k]))),
          ],
          BusyButton('Lưu', () async {
            if (await attempt(context, () => ApiScope.read(context).put('/profile', {for (final e in text.entries) e.key: e.value.text, 'bankBin': bank ?? ''}), 'Đã lưu.') && context.mounted) Navigator.pop(context);
          }),
        ]),
      );
}
