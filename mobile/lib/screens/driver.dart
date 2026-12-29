import 'dart:async';

import 'package:flutter/material.dart';

import '../api.dart';
import '../duty.dart';
import '../map.dart';
import '../ui.dart';
import 'shell.dart';
import 'wallet.dart';

/// Tóm tắt một chuyến trước khi nhận: tiền thực nhận đứng đầu.
class TripBrief extends StatelessWidget {
  const TripBrief(this.t, {super.key});
  final dynamic t;
  @override
  Widget build(BuildContext context) {
    final stops = t['stops'] as List, extras = t['extras'] as List;
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
        Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [const Text('Bạn thực nhận', style: TextStyle(color: slate)), FittedBox(child: Text(dong(t['net']), style: const TextStyle(fontSize: 34, fontWeight: FontWeight.w900, height: 1.1)))])),
        const SizedBox(width: 10),
        Column(crossAxisAlignment: CrossAxisAlignment.end, children: [Text(km(t['distanceM']), style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700)), if (t['km'] != null) Text('Tới lấy ${q(t['km'])} km', style: const TextStyle(color: slate))]),
      ]),
      const SizedBox(height: 14),
      for (final (i, s) in stops.take(5).indexed) Leg(number: '${t['orders'] > 1 ? i : s['seq']}', state: i == 0 ? 'next' : 'Pending', last: i == stops.length - 1 || i == 4, child: Text('${s['address']}', style: const TextStyle(fontSize: 15.5))),
      if (stops.length > 5) Padding(padding: const EdgeInsets.only(left: 44, top: 6), child: Text('và ${stops.length - 5} điểm nữa', style: const TextStyle(color: slate))),
      const SizedBox(height: 10),
      Text(['${serviceNames[t['service']]}', if (t['orders'] > 1) '${t['orders']} đơn gom', '${t['goods']}', if ((t['weightKg'] as num) > 0) '${q(t['weightKg'])} kg', ...extras.map((e) => '$e')].join(', ')),
      if ((t['cod'] as num) > 0) Text('Thu hộ ${dong(t['cod'])}', style: const TextStyle(fontWeight: FontWeight.w700)),
      if ((t['cash'] as num) > 0) Text('Khách trả tiền mặt ${dong(t['cash'])}'),
      Text('Ví cần có ${dong(t['need'])}, tiền này được giữ tới khi giao xong', style: const TextStyle(color: slate, fontSize: 13.5)),
    ]);
  }
}

/// Lời mời phủ kín màn hình, đếm ngược.
class OfferSheet extends StatefulWidget {
  const OfferSheet(this.offer, {super.key});
  final Json offer;
  @override
  State<OfferSheet> createState() => _OfferSheetState();
}

class _OfferSheetState extends State<OfferSheet> {
  late final int full = (widget.offer['seconds'] as num).toInt().clamp(1, 120);
  late int left = full;
  late final Timer tick;
  bool gone = false;

  @override
  void initState() {
    super.initState();
    tick = Timer.periodic(const Duration(seconds: 1), (_) {
      if (left > 0) setState(() => left--);
    });
  }

  @override
  void dispose() {
    tick.cancel();
    super.dispose();
  }

  Future<void> answer(String what, Duty duty) async {
    await attempt(context, () => ApiScope.read(context).post('/offers/${widget.offer['id']}/$what'));
    await duty.refresh();
    if (mounted) setState(() => gone = true);
  }

  @override
  Widget build(BuildContext context) {
    if (left == 0 || gone) return const SizedBox();
    final duty = DutyScope.of(context);
    return Material(
      color: const Color(0xE62F2833),
      child: SafeArea(
        child: Align(
          alignment: Alignment.bottomCenter,
          child: Container(
            color: Colors.white,
            child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              LinearProgressIndicator(value: left / full, minHeight: 8, color: left < 6 ? rust : hoa, backgroundColor: line),
              Flexible(child: SingleChildScrollView(padding: const EdgeInsets.fromLTRB(18, 16, 18, 8), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('Đơn mới, còn $left giây', style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700)), const SizedBox(height: 10), TripBrief(widget.offer['trip'])]))),
              Padding(padding: const EdgeInsets.fromLTRB(18, 8, 18, 18), child: Row(children: [Expanded(child: BusyButton('Bỏ qua', () => answer('decline', duty), quiet: true)), const SizedBox(width: 12), Expanded(flex: 2, child: BusyButton('Nhận đơn', () => answer('accept', duty)))])),
            ]),
          ),
        ),
      ),
    );
  }
}

/// Trang chính: chuyến đang chạy, hoặc công tắc nhận đơn.
class DriverHome extends StatelessWidget {
  const DriverHome({super.key});
  @override
  Widget build(BuildContext context) {
    final duty = DutyScope.of(context), api = ApiScope.of(context);
    final d = api.me?['driver'] as Json? ?? {};
    if (duty.tripId != null) return Loader(key: ValueKey(duty.tripId), path: '/trips/${duty.tripId}', every: const Duration(seconds: 8), builder: (context, t, reload) => TripView(t, () async { await reload(); await duty.refresh(); }));
    if (d['status'] != 'Active') {
      return RefreshIndicator(
        onRefresh: api.loadMe,
        child: Rows(children: [
          Band('Hồ sơ: ${driverNames[d['status']]}', '${d['statusNote'] ?? ''}'.isNotEmpty ? '${d['statusNote']}' : d['status'] == 'Pending' ? 'Chụp đủ giấy tờ ở mục Hồ sơ. Bộ phận tài xế xem trong ngày làm việc.' : 'Liên hệ tổng đài ${api.me?['hotline'] ?? ''}.', state: '${d['status']}'),
          const Text('Kéo xuống để cập nhật trạng thái.', style: TextStyle(color: slate)),
        ]),
      );
    }
    final here = duty.at, expired = api.me?['expired'];
    return Column(children: [
      if (duty.error != null) Container(width: double.infinity, color: rust, padding: const EdgeInsets.all(10), child: Text('${duty.error} Đang thử lại.', style: const TextStyle(color: Colors.white))),
      Expanded(child: MapBox(markers: [if (here != null) carAt({'lat': here.lat, 'lng': here.lng}, d['vehicleType']?['icon'], busy: duty.online) else if (d['lat'] != null) carAt(d, d['vehicleType']?['icon'], busy: false)], fit: '${here != null}')),
      Container(
        width: double.infinity,
        color: Colors.white,
        padding: const EdgeInsets.fromLTRB(18, 16, 18, 18),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text(duty.online ? 'Đang tìm đơn gần bạn' : 'Bạn đang nghỉ', style: const TextStyle(fontSize: 22, fontWeight: FontWeight.w900)),
          Text(expired != null ? '$expired đã hết hạn. Cập nhật ở mục Hồ sơ.' : duty.online ? ((duty.state['open'] as num? ?? 0) > 0 ? 'Có ${duty.state['open']} đơn đang mở, xem ở mục Tự chọn.' : 'Tắt màn hình vẫn nghe chuông khi có đơn. Đừng vuốt tắt app.') : 'Bật nhận đơn để bắt đầu.', style: const TextStyle(color: slate)),
          const SizedBox(height: 14),
          duty.online ? BusyButton('Tắt nhận đơn', () => attempt(context, () => duty.turn(false)), quiet: true) : BusyButton('Bật nhận đơn', () => attempt(context, () => duty.turn(true))),
        ]),
      ),
    ]);
  }
}

typedef Task = ({Json order, Json stop, bool back});

/// Việc kế tiếp của chuyến theo thứ tự ghé.
List<Task> tasksOf(dynamic t) {
  final list = <Task>[];
  for (final o in (t['orders'] as List).cast<Json>()) {
    for (final s in (o['stops'] as List).cast<Json>()) {
      final open = s['status'] == 'Pending' || s['status'] == 'Arrived';
      if (open && (o['status'] == 'Delivering' ? s['seq'] > 0 : (o['status'] == 'Assigned' || o['status'] == 'AtPickup'))) list.add((order: o, stop: s, back: false));
    }
    if (o['status'] == 'Returning') list.add((order: o, stop: (o['stops'] as List).first as Json, back: true));
  }
  list.sort((a, b) => a.back != b.back ? (a.back ? 1 : -1) : (a.stop['tripSeq'] as int).compareTo(b.stop['tripSeq'] as int));
  return list;
}

class TripView extends StatelessWidget {
  const TripView(this.t, this.reload, {super.key});
  final dynamic t;
  final Future<void> Function() reload;
  @override
  Widget build(BuildContext context) {
    final trip = t['trip'] as Json, orders = (t['orders'] as List).cast<Json>(), tasks = tasksOf(t), duty = DutyScope.of(context), here = duty.at;
    final many = orders.length > 1;
    final next = tasks.firstOrNull;
    final all = [for (final o in orders) if (o['status'] != 'Cancelled') for (final s in (o['stops'] as List).cast<Json>()) (order: o, stop: s)]..sort((a, b) => (a.stop['tripSeq'] as int).compareTo(b.stop['tripSeq'] as int));
    final icon = orders.first['vehicle']['icon'];
    return Rows(children: [
      SizedBox(height: 230, child: MapBox(markers: [for (final (i, x) in all.indexed) mocAt(x.stop, '${many ? i : x.stop['seq']}', x.stop['id'] == next?.stop['id'] ? 'next' : '${x.stop['status']}'), if (here != null) carAt({'lat': here.lat, 'lng': here.lng}, icon)], line: decode('${trip['line'] ?? ''}'), dashed: orders.first['estimated'] == true, fit: '${next?.stop['id']}')),
      const SizedBox(height: 12),
      if (next != null) TaskCard(next, reload, key: ValueKey('${next.stop['id']}-${next.stop['status']}-${next.order['status']}')),
      Box(
        child: Column(children: [
          Line(many ? 'Thực nhận cả ${orders.length} đơn' : 'Thực nhận', dong(trip['net']), bold: true),
          if ((trip['cash'] as num) > 0) Line('Khách trả tiền mặt', dong(trip['cash'])),
          if ((trip['cod'] as num) > 0) Line('Đã thu hộ', dong(trip['cod'])),
          if ((trip['held'] as num) > 0) Line('Ví đang giữ', dong(trip['held'])),
        ]),
      ),
      Heading('Đường đi, ${km(trip['distanceM'])}'),
      for (final (i, x) in all.indexed)
        Leg(
          number: '${many ? i : x.stop['seq']}',
          state: x.stop['id'] == next?.stop['id'] ? 'next' : '${x.stop['status']}',
          last: i == all.length - 1,
          onTap: tasks.any((k) => k.stop['id'] == x.stop['id']) && x.stop['id'] != next?.stop['id'] ? () => go(context, Scaffold(appBar: AppBar(title: Text('${x.stop['name']}')), body: DutyScope(duty: duty, child: Rows(children: [TaskCard(tasks.firstWhere((k) => k.stop['id'] == x.stop['id']), () async { await reload(); if (context.mounted) Navigator.pop(context); })])))) : null,
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${x.stop['seq'] == 0 ? 'Lấy' : 'Giao'}: ${x.stop['name']}', style: const TextStyle(fontWeight: FontWeight.w700)), Text('${x.stop['address']}'), if ((x.stop['cod'] as num) > 0) Text('Thu hộ ${dong(x.stop['cod'])}'), if ('${x.stop['failReason']}'.isNotEmpty) Text('${x.stop['failReason']}', style: const TextStyle(color: rust))]),
        ),
      const SizedBox(height: 14),
      if (orders.every((o) => o['status'] == 'Assigned' || o['status'] == 'AtPickup' || o['status'] == 'Cancelled'))
        BusyButton('Trả chuyến', () async {
          final why = await ask(context, 'Trả chuyến này?', 'Lý do', 'Trả chuyến');
          if (why != null && why.isNotEmpty && context.mounted && await attempt(context, () => ApiScope.read(context).post('/trips/${trip['id']}/leave', {'reason': why}), 'Đã trả chuyến.')) await duty.refresh();
        }, quiet: true),
    ]);
  }
}

/// Thẻ việc: một nút chính cho đúng bước đang làm.
class TaskCard extends StatefulWidget {
  const TaskCard(this.task, this.reload, {super.key});
  final Task task;
  final Future<void> Function() reload;
  @override
  State<TaskCard> createState() => _TaskCardState();
}

class _TaskCardState extends State<TaskCard> {
  final who = TextEditingController(), pin = TextEditingController();

  Future<void> act(String path, [Object? body, String? ok]) async {
    if (await attempt(context, () => ApiScope.read(context).post('/orders/${widget.task.order['id']}/$path', body), ok)) await widget.reload();
  }

  Future<void> fail(int stop) async {
    const whys = ['Người nhận không nghe máy', 'Người nhận hẹn ngày khác', 'Người nhận từ chối nhận hàng', 'Sai địa chỉ'];
    final why = await pickFrom(context, 'Vì sao chưa giao được?', whys, (x) => '$x');
    if (why != null) await act('stops/$stop/fail', {'reason': why}, 'Đã ghi. Mang hàng trả lại người gửi sau khi xong các điểm khác.');
  }

  Future<void> toll() async {
    const names = ['Phí cầu đường', 'Phí gửi xe', 'Phí vào cổng', 'Chờ quá giờ'];
    final name = await pickFrom(context, 'Khai phí phát sinh', names, (x) => '$x');
    if (name == null || !mounted) return;
    final v = await ask(context, '$name', 'Số tiền', 'Gửi khách duyệt', money: true);
    if (v == null || parseMoney(v) <= 0 || !mounted) return;
    await act('tolls', {'name': name, 'amount': parseMoney(v)}, 'Đã gửi. Khách duyệt thì tiền được cộng.');
  }

  @override
  Widget build(BuildContext context) {
    final o = widget.task.order, s = widget.task.stop, back = widget.task.back, pickup = s['seq'] == 0, arrived = s['status'] == 'Arrived', id = s['id'] as int, duty = DutyScope.of(context);
    final due = (o['due'] as num? ?? 0), cash = back ? 0 : pickup ? 0 : (s['cod'] as num) + (o['payBy'] == 'ReceiverCash' ? due : 0);
    final title = back ? 'Trả hàng cho người gửi' : pickup ? (arrived ? 'Nhận hàng' : 'Tới lấy hàng') : (arrived ? 'Giao hàng' : 'Tới giao hàng');
    return Box(
      border: ink,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text(title, style: const TextStyle(fontSize: 21, fontWeight: FontWeight.w900)),
        Text('${o['code']}, ${o['goods']}${(o['weightKg'] as num) > 0 ? ', ${q(o['weightKg'])} kg' : ''}', style: const TextStyle(color: slate)),
        const SizedBox(height: 10),
        Text('${s['name']}', style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w700)),
        Text('${s['address']}${'${s['detail']}'.isEmpty ? '' : ', ${s['detail']}'}', style: const TextStyle(fontSize: 16)),
        if ('${s['note']}'.isNotEmpty) Text('Dặn: ${s['note']}'),
        if ('${o['note']}'.isNotEmpty) Text('Dặn: ${o['note']}'),
        const SizedBox(height: 10),
        Row(children: [
          Expanded(child: OutlinedButton.icon(onPressed: () => call(context, s['phone']), icon: const Icon(Icons.call_outlined), label: const Text('Gọi'))),
          const SizedBox(width: 10),
          Expanded(child: OutlinedButton.icon(onPressed: () => launch(context, 'https://www.google.com/maps/dir/?api=1&destination=${s['lat']},${s['lng']}'), icon: const Icon(Icons.directions_outlined), label: const Text('Chỉ đường'))),
        ]),
        const SizedBox(height: 12),
        if (pickup && !back && o['payBy'] == 'SenderCash' && arrived) Band('Thu người gửi ${dong(due)}', 'Tiền cước, thu lúc này hoặc khi xong đơn', state: 'Searching'),
        if (cash > 0) Band('Thu ${dong(cash)}', [if ((s['cod'] as num) > 0) 'Thu hộ ${dong(s['cod'])}', if (o['payBy'] == 'ReceiverCash') 'Cước ${dong(due)}'].join(', '), state: 'Searching'),
        if (back) ...[
          if ((o['fare']?['returnFee'] as num? ?? 0) > 0) Padding(padding: const EdgeInsets.only(bottom: 10), child: Text('Cước tính cả phí hoàn: ${dong(due)}')),
          Attachments('return:${o['id']}', label: 'Chụp lúc trả hàng'),
          const SizedBox(height: 12),
          BusyButton('Đã trả hàng', () => act('return', null, 'Xong đơn.'), color: leaf),
        ] else if (pickup && !arrived)
          BusyButton('Đã tới điểm lấy', () => act('arrive'))
        else if (pickup) ...[
          Attachments('stop:$id', label: 'Chụp hàng'),
          const SizedBox(height: 12),
          BusyButton('Đã nhận hàng', () => act('pickup'), color: leaf),
        ] else if (!arrived)
          BusyButton('Đã tới điểm giao', () => act('stops/$id/arrive'))
        else ...[
          Attachments('stop:$id', label: 'Chụp lúc giao'),
          const SizedBox(height: 12),
          if (o['needPin'] == true) Padding(padding: const EdgeInsets.only(bottom: 10), child: TextField(key: const Key('pin'), controller: pin, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Mã nhận hàng', helperText: 'Hỏi người nhận, mã nằm trong liên kết theo dõi'))),
          TextField(controller: who, decoration: InputDecoration(labelText: 'Người nhận thay (nếu khác ${s['name']})')),
          const SizedBox(height: 12),
          BusyButton('Đã giao', () => act('stops/$id/deliver', {'receiver': who.text, 'pin': pin.text, 'lat': duty.at?.lat, 'lng': duty.at?.lng}, 'Đã giao xong điểm này.'), color: leaf),
          TextButton(onPressed: () => fail(id), child: const Text('Không giao được', style: TextStyle(color: rust))),
        ],
        for (final f in (o['tollFees'] as List? ?? [])) Line('${f['name']}', '${dong(f['amount'])}, ${{'Pending': 'chờ duyệt', 'Approved': 'đã duyệt', 'Rejected': 'bị từ chối'}[f['status']]}'),
        if (o['status'] != 'Assigned') Align(alignment: Alignment.centerLeft, child: TextButton.icon(onPressed: toll, icon: const Icon(Icons.add), label: const Text('Khai cầu đường, phí chờ'))),
      ]),
    );
  }
}

/// Các chuyến mở cho tài xế tự chọn quanh đây.
class OpenPage extends StatelessWidget {
  const OpenPage({super.key});
  @override
  Widget build(BuildContext context) {
    final duty = DutyScope.of(context);
    if (!duty.online) return const Rows(empty: 'Bật nhận đơn để xem các đơn đang mở quanh bạn.', children: []);
    if (duty.tripId != null) return const Rows(empty: 'Bạn đang chạy một chuyến. Xong chuyến rồi chọn đơn mới.', children: []);
    return Loader(
      path: '/open',
      every: const Duration(seconds: 6),
      builder: (context, list, reload) => Rows(empty: 'Chưa có đơn nào đang mở quanh đây.', children: [
        for (final t in list as List)
          Box(
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              TripBrief(t),
              const SizedBox(height: 12),
              BusyButton('Nhận chuyến này', () async {
                final ok = await attempt(context, () => ApiScope.read(context).post('/trips/${t['id']}/take'), 'Bạn đã nhận chuyến. Mở mục Nhận đơn để chạy.');
                ok ? await duty.refresh() : await reload();
              }),
            ]),
          ),
      ]),
    );
  }
}

class DriverProfile extends StatelessWidget {
  const DriverProfile({super.key});
  @override
  Widget build(BuildContext context) => Loader(
        path: '/profile',
        builder: (context, p, reload) {
          final d = p['driver'] as Json, docs = p['docs'] as List, edit = d['status'] != 'Active';
          return Rows(children: [
            Band('${d['fullName']}', '${d['code']}, ${driverNames[d['status']]}${'${d['statusNote']}'.isEmpty ? '' : '. ${d['statusNote']}'}', state: '${d['status']}'),
            Pairs([Figure(q(d['rating']), 'Sao, ${d['ratingCount']} lượt'), Figure(p['acceptPercent'] == null ? '…' : '${q(p['acceptPercent'])}%', 'Nhận lời mời 30 ngày')]),
            Box(onTap: () => go(context, const EarningsPage()), child: const Line('Thu nhập', 'Xem theo tuần, tháng')),
            Box(onTap: () => go(context, const HistoryPage()), child: const Line('Chuyến đã chạy', 'Xem')),
            const HelpBox(),
            Heading('Giấy tờ', trailing: Text('${docs.map((f) => f['owner']).toSet().length} trên ${(p['needDocs'] as List).length}')),
            Box(
              child: Column(children: [
                Line('Xe', '${d['vehicleType']['name']}, ${d['plate']}'),
                Line('Số căn cước', '${d['citizenId']}'.isEmpty ? 'Chưa có' : '${d['citizenId']}'),
                Line('Giấy phép lái xe', d['licenseExpiry'] == null ? 'Chưa có' : 'đến ${date(d['licenseExpiry'])}'),
                Line('Bảo hiểm xe', d['insuranceExpiry'] == null ? 'Chưa có' : 'đến ${date(d['insuranceExpiry'])}'),
                if (d['vehicleType']['icon'] != 'moto') Line('Đăng kiểm', d['inspectionExpiry'] == null ? 'Chưa có' : 'đến ${date(d['inspectionExpiry'])}'),
                Line('Nhận tiền về', '${d['bankAccount']}'.isEmpty ? 'Chưa có' : '${banks[d['bankBin']] ?? ''} ${d['bankAccount']}'),
                const SizedBox(height: 8),
                BusyButton(edit ? 'Điền hồ sơ' : 'Sửa tài khoản nhận tiền', () async {
                  await go(context, DocForm(d));
                  await reload();
                }, quiet: true),
              ]),
            ),
            if (edit) for (final k in p['needDocs'] as List) Box(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${docNames[k]}', style: const TextStyle(fontWeight: FontWeight.w700)), const SizedBox(height: 8), Attachments('doc-$k:${d['id']}')])),
          ]);
        },
      );
}

/// Điền số giấy tờ và hạn; đã duyệt thì chỉ sửa tài khoản ngân hàng.
class DocForm extends StatefulWidget {
  const DocForm(this.d, {super.key});
  final Json d;
  @override
  State<DocForm> createState() => _DocFormState();
}

class _DocFormState extends State<DocForm> {
  static const names = {'fullName': 'Họ và tên', 'citizenId': 'Số căn cước', 'taxCode': 'Mã số thuế (nếu khác số căn cước)', 'licenseNo': 'Số giấy phép lái xe', 'plate': 'Biển số', 'vehicleName': 'Hiệu xe', 'address': 'Địa chỉ', 'bankAccount': 'Số tài khoản', 'bankHolder': 'Chủ tài khoản'};
  static const dates = {'licenseExpiry': 'Giấy phép lái xe có giá trị đến', 'insuranceExpiry': 'Bảo hiểm xe đến', 'inspectionExpiry': 'Đăng kiểm đến'};
  late final text = {for (final k in names.keys) k: TextEditingController(text: '${widget.d[k] ?? ''}')};
  late final Map<String, String?> day = {for (final k in dates.keys) k: widget.d[k] as String?};
  late String? bank = '${widget.d['bankBin']}'.isEmpty ? null : '${widget.d['bankBin']}';

  @override
  Widget build(BuildContext context) {
    final approved = widget.d['status'] == 'Active', moto = widget.d['vehicleType']['icon'] == 'moto';
    return Scaffold(
      appBar: AppBar(title: Text(approved ? 'Tài khoản nhận tiền' : 'Hồ sơ tài xế')),
      body: Rows(children: [
        if (!approved) ...[
          for (final k in names.keys.take(7)) Padding(padding: const EdgeInsets.only(bottom: 12), child: TextField(controller: text[k], decoration: InputDecoration(labelText: names[k]))),
          for (final k in dates.keys)
            if (k != 'inspectionExpiry' || !moto)
              Box(
                onTap: () async {
                  final now = DateTime.now();
                  final v = await showDatePicker(context: context, firstDate: now, lastDate: DateTime(now.year + 30), initialDate: DateTime.tryParse(day[k] ?? '')?.isAfter(now) == true ? DateTime.parse(day[k]!) : now);
                  if (v != null) setState(() => day[k] = isoDate(v));
                },
                child: Line(dates[k]!, day[k] == null ? 'Chọn ngày' : date(day[k])),
              ),
        ],
        const Heading('Tài khoản ngân hàng'),
        Padding(padding: const EdgeInsets.only(bottom: 12), child: DropdownButtonFormField<String>(initialValue: banks.containsKey(bank) ? bank : null, isExpanded: true, decoration: const InputDecoration(labelText: 'Ngân hàng'), items: [for (final b in banks.entries) DropdownMenuItem(value: b.key, child: Text(b.value))], onChanged: (v) => bank = v)),
        for (final k in names.keys.skip(7)) Padding(padding: const EdgeInsets.only(bottom: 12), child: TextField(controller: text[k], decoration: InputDecoration(labelText: names[k]))),
        BusyButton('Lưu', () async {
          final body = {for (final e in text.entries) e.key: e.value.text, ...day, 'bankBin': bank ?? ''};
          if (await attempt(context, () => ApiScope.read(context).put('/profile', body), 'Đã lưu.') && context.mounted) Navigator.pop(context);
        }),
      ]),
    );
  }
}

class EarningsPage extends StatefulWidget {
  const EarningsPage({super.key});
  @override
  State<EarningsPage> createState() => _EarningsPageState();
}

class _EarningsPageState extends State<EarningsPage> {
  int days = 7;
  @override
  Widget build(BuildContext context) {
    final now = DateTime.now(), from = now.subtract(Duration(days: days - 1));
    return Scaffold(
      appBar: AppBar(title: const Text('Thu nhập')),
      body: Column(children: [
        Padding(padding: const EdgeInsets.fromLTRB(14, 14, 14, 0), child: SegmentedButton<int>(segments: const [ButtonSegment(value: 1, label: Text('Hôm nay')), ButtonSegment(value: 7, label: Text('7 ngày')), ButtonSegment(value: 30, label: Text('30 ngày'))], selected: {days}, showSelectedIcon: false, onSelectionChanged: (v) => setState(() => days = v.first))),
        Expanded(
          child: Loader(
            path: '/earnings?from=${isoDate(from)}&to=${isoDate(now)}',
            builder: (context, r, reload) {
              final t = r['total'] as Json, list = r['days'] as List;
              final most = list.fold<num>(1, (a, d) => (d['net'] as num) > a ? d['net'] as num : a);
              return Rows(children: [
                Box(child: Column(children: [Line('Thực nhận', dong(t['net']), bold: true), Line('Cước ${t['orders']} đơn, ${q(t['km'])} km', dong(t['gross'])), if ((t['tolls'] as num) > 0) Line('Cầu đường, phí chờ', dong(t['tolls'])), Line('Chiết khấu ShipHub', '-${dong(t['commission'])}'), Line('Thuế GTGT khấu trừ', '-${dong(t['vat'])}'), Line('Thuế TNCN khấu trừ', '-${dong(t['pit'])}')])),
                for (final d in list.reversed) Padding(padding: const EdgeInsets.symmetric(vertical: 4), child: Row(children: [SizedBox(width: 52, child: Text(dm(d['date']))), Expanded(child: Align(alignment: Alignment.centerLeft, child: FractionallySizedBox(widthFactor: ((d['net'] as num) / most).clamp(0.02, 1).toDouble(), child: Container(height: 16, color: hoa)))), const SizedBox(width: 10), Text(money(d['net']), style: const TextStyle(fontFeatures: [FontFeature.tabularFigures()]))])),
              ]);
            },
          ),
        ),
      ]),
    );
  }
}

class HistoryPage extends StatelessWidget {
  const HistoryPage({super.key});
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Chuyến đã chạy')),
        body: Loader(
          path: '/history',
          builder: (context, r, reload) => Rows(empty: 'Bạn chưa chạy chuyến nào.', children: [
            for (final t in r['items'] as List)
              Box(child: Row(children: [
                Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${t['to']}', style: const TextStyle(fontWeight: FontWeight.w600)), Text('${when(t['doneAt'])}, ${km(t['distanceM'])}${t['orders'] > 1 ? ', ${t['orders']} đơn gom' : ''}${t['stars'] == null ? '' : ', ${t['stars']} sao'}', style: const TextStyle(color: slate, fontSize: 14))])),
                const SizedBox(width: 10),
                Text(t['status'] == 'Cancelled' ? 'Đã hủy' : dong(t['net']), style: const TextStyle(fontWeight: FontWeight.w700)),
              ])),
          ]),
        ),
      );
}
