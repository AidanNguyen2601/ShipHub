import 'package:flutter/material.dart';

import '../api.dart';
import '../map.dart';
import '../ui.dart';
import 'customer.dart';

/// Chuyến chờ tài xế hoặc đang chạy.
class TripsPage extends StatelessWidget {
  const TripsPage({super.key, this.running = false});
  final bool running;
  @override
  Widget build(BuildContext context) => Loader(
        path: '/live',
        every: const Duration(seconds: 5),
        builder: (context, r, reload) {
          final list = (r['trips'] as List).where((t) => t['status'] == (running ? 'Active' : 'Searching')).toList();
          return Rows(empty: running ? 'Không có chuyến nào đang chạy.' : 'Không có chuyến nào đang chờ tài xế.', children: [
            for (final t in list)
              Box(
                color: !running && t['alertAt'] != null ? const Color(0xFFF8DACE) : null,
                onTap: () async {
                  await go(context, StaffTripPage(t as Json));
                  await reload();
                },
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Icon(vehicleIcon(t['icon']), size: 28),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                      Text('${(t['stops'] as List).first['address']}', style: const TextStyle(fontWeight: FontWeight.w700)),
                      Text('tới ${(t['stops'] as List).last['address']}'),
                      Text([(t['orders'] as List).length > 1 ? '${(t['orders'] as List).length} đơn gom' : '${(t['orders'] as List).firstOrNull?['code']}', if (t['driver'] != null) '${t['driver']}' else if (t['offer'] != null) 'đang mời ${t['offer']['fullName']}' else if (t['openAt'] != null) 'mở tự chọn'].join(', '), style: const TextStyle(color: slate, fontSize: 14)),
                    ]),
                  ),
                  const SizedBox(width: 8),
                  Text(ago(running ? t['assignedAt'] : t['searchAt']), style: const TextStyle(fontWeight: FontWeight.w700)),
                ]),
              ),
          ]);
        },
      );
}

class StaffTripPage extends StatelessWidget {
  const StaffTripPage(this.t, {super.key});
  final Json t;
  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context), crew = api.can(['Operations', 'Dispatcher']), stops = (t['stops'] as List).cast<Json>(), many = (t['orders'] as List).length > 1;
    final waiting = t['status'] == 'Searching';
    final head = <Widget>[
      SizedBox(height: 210, child: MapBox(markers: [for (final (i, s) in stops.indexed) mocAt(s, '${many ? i : s['seq']}', '${s['status']}')], line: decode('${t['line'] ?? ''}'), fit: '${t['id']}')),
      const SizedBox(height: 12),
      for (final o in t['orders'] as List) Box(onTap: () => go(context, StaffOrderPage(o['id'] as int)), child: Line('${o['code']}', '${orderNames[o['status']]}', note: '${o['customer']}, ${o['goods']}')),
    ];
    return Scaffold(
      appBar: AppBar(title: Text(waiting ? 'Gán tài xế' : 'Chuyến đang chạy')),
      body: !waiting || !crew
          ? Rows(children: [
              ...head,
              if (!waiting) ...[
                Line('Tài xế', '${t['driver']}, ${t['plate']}'),
                const SizedBox(height: 10),
                if (crew)
                  BusyButton('Đổi tài xế', () async {
                    final why = await ask(context, 'Đổi tài xế?', 'Lý do', 'Đổi tài xế');
                    if (why != null && why.isNotEmpty && context.mounted && await attempt(context, () => api.post('/trips/${t['id']}/leave', {'reason': why}), 'Đã rút chuyến.') && context.mounted) Navigator.pop(context);
                  }, quiet: true),
              ],
            ])
          : Loader(
              path: '/trips/${t['id']}/candidates',
              every: const Duration(seconds: 10),
              builder: (context, r, reload) => Rows(children: [
                ...head,
                Text('Chờ ${ago(t['searchAt'])}. Ví tài xế cần có ${dong(r['need'])}.', style: const TextStyle(color: slate)),
                const Heading('Tài xế gần nhất'),
                if ((r['list'] as List).isEmpty) const Text('Không có tài xế đúng loại xe đang bật máy trong 30 km.'),
                for (final d in r['list'] as List)
                  Box(
                    child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                      Line('${d['fullName']}', '${q(d['km'])} km', bold: true, note: '${d['plate']}, ${q(d['rating'])} sao'),
                      if (d['busy'] == true || d['short_'] == true || d['refused'] == true) Text([if (d['busy'] == true) 'Đang chạy chuyến khác', if (d['short_'] == true) 'Ví còn ${dong(d['free'])}', if (d['refused'] == true) 'Đã từ chối chuyến này'].join('. '), style: const TextStyle(color: rust)),
                      const SizedBox(height: 8),
                      Row(children: [
                        Expanded(child: BusyButton('Gọi', () => call(context, d['phone']), quiet: true)),
                        const SizedBox(width: 10),
                        Expanded(child: BusyButton('Gán', d['busy'] == true || d['short_'] == true ? null : () async {
                          if (await attempt(context, () => api.post('/trips/${t['id']}/assign', {'driverId': d['id']}), 'Đã gán ${d['fullName']}.') && context.mounted) Navigator.pop(context);
                        })),
                      ]),
                    ]),
                  ),
              ]),
            ),
    );
  }
}

class LiveMapPage extends StatelessWidget {
  const LiveMapPage({super.key});
  @override
  Widget build(BuildContext context) => Loader(
        path: '/live',
        every: const Duration(seconds: 5),
        builder: (context, r, reload) {
          final drivers = r['drivers'] as List, wait = (r['trips'] as List).where((t) => t['status'] == 'Searching').toList();
          final busy = drivers.where((d) => d['tripId'] != null).length;
          return Column(children: [
            Expanded(child: MapBox(markers: [for (final d in drivers) carAt(d, d['icon'], busy: d['tripId'] != null), for (final t in wait) mocAt((t['stops'] as List).first, '0', t['alertAt'] == null ? 'next' : 'Failed')], center: spot((ApiScope.of(context).catalog['regions'] as List).first))),
            Container(width: double.infinity, color: Colors.white, padding: const EdgeInsets.fromLTRB(16, 13, 16, 10), child: Text('Rảnh ${drivers.length - busy}, đang chạy $busy, chờ tài xế ${wait.length}', style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16))),
          ]);
        },
      );
}

class StaffOrdersPage extends StatefulWidget {
  const StaffOrdersPage({super.key});
  @override
  State<StaffOrdersPage> createState() => _StaffOrdersPageState();
}

class _StaffOrdersPageState extends State<StaffOrdersPage> {
  String find = '';
  @override
  Widget build(BuildContext context) => Column(children: [
        Padding(padding: const EdgeInsets.fromLTRB(14, 14, 14, 0), child: TextField(autocorrect: false, textInputAction: TextInputAction.search, onSubmitted: (v) => setState(() => find = v.trim()), decoration: const InputDecoration(prefixIcon: Icon(Icons.search), labelText: 'Mã đơn, điện thoại, tên'))),
        Expanded(child: OrderList('/orders?tab=${find.isEmpty ? 'open' : 'all'}&q=${Uri.encodeQueryComponent(find)}&size=50', staff: true, open: (id) => StaffOrderPage(id))),
      ]);
}

class StaffOrderPage extends StatelessWidget {
  const StaffOrderPage(this.id, {super.key});
  final int id;
  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context), help = api.can(['Operations', 'Dispatcher', 'Support']);
    return Scaffold(
      appBar: AppBar(title: const Text('Đơn hàng')),
      body: Loader(
        path: '/orders/$id',
        every: const Duration(seconds: 8),
        builder: (context, r, reload) {
          final o = r['order'] as Json, d = o['driver'] as Json?, open = o['status'] != 'Completed' && o['status'] != 'Cancelled';
          return Rows(children: [
            mapOf(o),
            const SizedBox(height: 12),
            Band('${o['code']}, ${low(orderNames[o['status']])}', '${o['cancelReason']}', state: '${o['status']}'),
            Row(children: [Expanded(child: BusyButton('Gọi khách', () => call(context, o['customer']['phone']), quiet: true)), if (d != null) ...[const SizedBox(width: 10), Expanded(child: BusyButton('Gọi tài xế', () => call(context, d['phone']), quiet: true))]]),
            const SizedBox(height: 14),
            ...roadOf(o, pins: true),
            for (final f in (o['tollFees'] as List).where((f) => f['status'] == 'Pending')) Box(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [Text('Chờ duyệt ${f['name']} ${dong(f['amount'])}', style: const TextStyle(fontWeight: FontWeight.w700)), if (help) BusyButton('Duyệt thay khách', () async { if (await attempt(context, () => api.post('/orders/$id/tolls/${f['id']}?yes=true'))) await reload(); })])),
            const SizedBox(height: 12),
            Box(child: Column(children: [Line('Khách', '${o['customer']['name']}'), if (d != null) Line('Tài xế', '${d['fullName']}, ${d['plate']}'), ...billOf(o), Line('Tài xế thực nhận', dong(o['net']))])),
            const Heading('Diễn biến'),
            for (final e in (r['events'] as List).reversed) Line('${e['text']}', when(e['at']), note: '${e['who']}'),
            if (help && open)
              TextButton(
                onPressed: () async {
                  final why = await ask(context, 'Hủy đơn này?', 'Lý do', 'Hủy đơn');
                  if (why != null && why.isNotEmpty && context.mounted && await attempt(context, () => api.post('/orders/$id/cancel', {'reason': why}), 'Đã hủy đơn.')) await reload();
                },
                child: const Text('Hủy đơn', style: TextStyle(color: rust)),
              ),
          ]);
        },
      ),
    );
  }
}

class TodayPage extends StatelessWidget {
  const TodayPage({super.key});
  @override
  Widget build(BuildContext context) => Loader(
        path: '/dashboard',
        every: const Duration(seconds: 20),
        builder: (context, r, reload) {
          final t = r['today'] as Json, m = r['money'] as Json?, days = r['days'] as List;
          final most = days.fold<num>(1, (a, d) => (d['orders'] as num) > a ? d['orders'] as num : a);
          return Rows(children: [
            if ((r['alerts'] as num) > 0) Band('${r['alerts']} chuyến chờ quá lâu', 'Mở mục Chờ tài xế để gán tay', state: 'Returning'),
            Pairs([Figure('${t['orders']}', 'Đơn hôm nay'), Figure('${t['done']}', 'Đã xong'), Figure('${t['searching']}', 'Đang tìm tài xế'), Figure('${t['running']}', 'Đang giao'), Figure('${r['online']}', 'Tài xế bật máy, ${r['busy']} bận'), Figure('${t['cancelled']}', 'Đã hủy'), if (m != null) ...[Figure(short(m['gross'] as num), 'Cước đơn xong'), Figure(short(m['commission'] as num), 'Chiết khấu')]]),
            Box(child: Column(children: [Line('Khiếu nại chưa đóng', '${r['tickets']}'), Line('Hồ sơ tài xế chờ duyệt', '${r['pendingDrivers']}'), Line('Lệnh nạp, rút chờ kế toán', '${r['cash']}'), Line('Phí phát sinh chờ duyệt', '${r['tolls']}')])),
            const Heading('Đơn 14 ngày'),
            for (final d in days.reversed) Padding(padding: const EdgeInsets.symmetric(vertical: 3), child: Row(children: [SizedBox(width: 52, child: Text(dm(d['date']))), Expanded(child: Align(alignment: Alignment.centerLeft, child: FractionallySizedBox(widthFactor: ((d['orders'] as num) / most).clamp(0.01, 1).toDouble(), child: Container(height: 14, color: hoa)))), const SizedBox(width: 10), SizedBox(width: 34, child: Text('${d['orders']}', textAlign: TextAlign.right))])),
          ]);
        },
      );
}
