import 'package:flutter/material.dart';
import 'package:qr_flutter/qr_flutter.dart';

import '../api.dart';
import '../ui.dart';

/// Ví của tài xế hoặc khách; khách có thêm sổ tiền thu hộ.
class WalletPage extends StatelessWidget {
  const WalletPage({super.key});

  Future<void> topUp(BuildContext c, Future<void> Function() reload) async {
    final v = await ask(c, 'Nạp ví', 'Số tiền', 'Lấy mã chuyển khoản', money: true);
    if (v == null || !c.mounted) return;
    dynamic t;
    if (!await attempt(c, () async => t = await ApiScope.read(c).post('/wallet/topup', {'amount': parseMoney(v)})) || !c.mounted) return;
    await showDialog<void>(
      context: c,
      builder: (d) => AlertDialog(
        title: const Text('Quét mã để chuyển khoản'),
        content: SizedBox(width: 280, child: SingleChildScrollView(child: Column(mainAxisSize: MainAxisSize.min, children: [if (t['qr'] != null) SizedBox.square(dimension: 210, child: QrImageView(data: '${t['qr']}', backgroundColor: Colors.white)), Line('Số tài khoản', '${t['bankAccount']}'), Line('Chủ tài khoản', '${t['bankHolder']}'), Line('Số tiền', dong(t['amount'])), Line('Nội dung', '${t['code']}'), const Text('Ví cộng tiền sau khi kế toán nhận được chuyển khoản.', style: TextStyle(color: slate, fontSize: 13.5))]))),
        actions: [
          if (t['payhub'] == true)
            TextButton(
              onPressed: () => attempt(d, () async {
                final r = await ApiScope.read(c).post('/wallet/topup/${t['id']}/payhub');
                if (d.mounted) await launch(d, '${r['url']}');
              }),
              child: const Text('Trả bằng ví PayHub'),
            ),
          TextButton(onPressed: () => Navigator.pop(d), child: const Text('Xong')),
        ],
      ),
    );
    await reload();
  }

  Future<void> withdraw(BuildContext c, num free, Future<void> Function() reload, {bool cod = false}) async {
    final v = await ask(c, cod ? 'Nhận tiền thu hộ' : 'Rút về ngân hàng', 'Số tiền', 'Gửi lệnh rút', money: true, first: money(free < 0 ? 0 : free));
    if (v == null || !c.mounted) return;
    if (await attempt(c, () => ApiScope.read(c).post('/wallet/withdraw${cod ? '?cod=true' : ''}', {'amount': parseMoney(v)}), 'Đã gửi. Kế toán sẽ chuyển khoản cho bạn.')) await reload();
  }

  @override
  Widget build(BuildContext context) => Loader(
        path: '/wallet',
        builder: (context, w, reload) {
          final a = w['wallet'] as Json, cod = w['cod'] as Json?;
          final held = a['held'] as num;
          Widget purse(String name, Json p, String note, List<Widget> acts) => Box(child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [Text(name, style: const TextStyle(color: slate)), FittedBox(alignment: Alignment.centerLeft, fit: BoxFit.scaleDown, child: Text(dong(p['free']), style: TextStyle(fontSize: 32, fontWeight: FontWeight.w900, color: (p['free'] as num) < 0 ? rust : ink))), if (note.isNotEmpty) Text(note, style: const TextStyle(color: slate)), const SizedBox(height: 12), Row(children: [for (final (i, x) in acts.indexed) ...[if (i > 0) const SizedBox(width: 10), Expanded(child: x)]])]));
          return Rows(children: [
            purse('Dùng được', a, held > 0 ? 'Đang giữ ${dong(held)} cho đơn chưa xong hoặc lệnh rút.' : '', [BusyButton('Nạp ví', () => topUp(context, reload)), BusyButton('Rút tiền', () => withdraw(context, a['free'] as num, reload), quiet: true)]),
            if (cod != null) purse('Tiền thu hộ', cod, (w['codComing'] as num) > 0 ? 'Còn ${dong(w['codComing'])} đang trên đường giao.' : 'Cộng ngay khi tài xế giao xong.', [BusyButton('Nhận về ngân hàng', (cod['free'] as num) > 0 ? () => withdraw(context, cod['free'] as num, reload, cod: true) : null)]),
            if ((w['requests'] as List).any((r) => r['status'] == 'Waiting')) const Heading('Đang chờ'),
            for (final r in (w['requests'] as List).where((r) => r['status'] == 'Waiting')) Box(child: Line('${cashNames[r['kind']]} ${r['code']}', dong(r['amount']), note: when(r['at']))),
            const Heading('Sổ giao dịch'),
            if ((w['entries']['items'] as List).isEmpty) const Text('Chưa có giao dịch nào.', style: TextStyle(color: slate)),
            for (final e in w['entries']['items'] as List) Line('${e['label']}', '${(e['amount'] as num) > 0 ? '+' : ''}${money(e['amount'])}', note: '${when(e['at'])}${'${e['orderCode']}'.isEmpty ? '' : ', ${e['orderCode']}'}${cod != null && e['account'] == 'Cod' ? ', sổ thu hộ' : ''}', color: (e['amount'] as num) > 0 ? leaf : null),
          ]);
        },
      );
}

/// Lối vào hỗ trợ: gọi tổng đài và khiếu nại.
class HelpBox extends StatelessWidget {
  const HelpBox({super.key});
  @override
  Widget build(BuildContext context) => Box(onTap: () => go(context, const HelpPage()), child: Line('Hỗ trợ, khiếu nại', 'Tổng đài ${ApiScope.of(context).catalog['hotline'] ?? ''}'));
}

class HelpPage extends StatelessWidget {
  const HelpPage({super.key});
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Hỗ trợ')),
        body: Loader(
          path: '/tickets',
          builder: (context, list, reload) => Rows(children: [
            BusyButton('Gọi tổng đài', () => call(context, '${ApiScope.read(context).catalog['hotline'] ?? ''}'.replaceAll(' ', ''))),
            const SizedBox(height: 10),
            BusyButton('Gửi yêu cầu', () async {
              if (await report(context)) await reload();
            }, quiet: true),
            const SizedBox(height: 8),
            for (final t in list as List) Box(onTap: () => go(context, TicketPage(t['id'])), child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Row(children: [Expanded(child: Text('${ticketNames[t['kind']]}', style: const TextStyle(fontWeight: FontWeight.w700))), Tag({'Open': 'Mới', 'Working': 'Đang xử lý', 'Closed': 'Đã đóng'}['${t['status']}'] ?? '', '${t['status']}')]), Text('${t['last']}', maxLines: 2, overflow: TextOverflow.ellipsis), Text('${t['code']}, ${when(t['at'])}', style: const TextStyle(color: slate, fontSize: 13.5))])),
          ]),
        ),
      );
}

/// Báo vấn đề, có thể gắn với một đơn.
Future<bool> report(BuildContext c, {int? orderId}) async {
  final kind = await pickFrom(c, 'Bạn gặp chuyện gì?', ticketNames.keys.toList(), (k) => '${ticketNames[k]}');
  if (kind == null || !c.mounted) return false;
  final text = await ask(c, '${ticketNames[kind]}', 'Kể ngắn gọn', 'Gửi');
  if (text == null || text.isEmpty || !c.mounted) return false;
  return attempt(c, () => ApiScope.read(c).post('/tickets', {'kind': kind, 'text': text, 'orderId': orderId}), 'Đã gửi. Theo dõi ở mục Hỗ trợ.');
}

class TicketPage extends StatefulWidget {
  const TicketPage(this.id, {super.key});
  final Object? id;
  @override
  State<TicketPage> createState() => _TicketPageState();
}

class _TicketPageState extends State<TicketPage> {
  final text = TextEditingController();
  @override
  Widget build(BuildContext context) => Scaffold(
        appBar: AppBar(title: const Text('Yêu cầu hỗ trợ')),
        body: Loader(
          path: '/tickets/${widget.id}',
          builder: (context, t, reload) => Rows(children: [
            if ((t['refund'] as num) > 0) Band('Đã hoàn ${dong(t['refund'])}', 'Tiền đã vào ví của bạn', state: 'Done'),
            for (final n in t['notes'] as List) Box(color: n['by'] == 'Staff' ? blush : null, child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${n['who']}, ${when(n['at'])}', style: const TextStyle(color: slate, fontSize: 13)), Text('${n['text']}')])),
            Attachments('ticket:${widget.id}', canAdd: t['status'] != 'Closed'),
            const SizedBox(height: 12),
            TextField(controller: text, maxLines: 3, decoration: const InputDecoration(labelText: 'Bổ sung thông tin')),
            const SizedBox(height: 10),
            BusyButton('Gửi thêm', () async {
              if (text.text.trim().isEmpty) return;
              if (await attempt(context, () => ApiScope.read(context).post('/tickets/${widget.id}/notes', {'text': text.text}))) {
                text.clear();
                await reload();
              }
            }),
          ]),
        ),
      );
}
