import 'package:flutter/material.dart';

import '../alerts.dart';
import '../api.dart';
import '../ui.dart';

const noticeIcons = {'Order': Icons.receipt_long_outlined, 'Trip': Icons.two_wheeler_outlined, 'Money': Icons.account_balance_wallet_outlined, 'Ticket': Icons.support_agent_outlined, 'Account': Icons.badge_outlined, 'Message': Icons.campaign_outlined};

/// Nút chuông ở góc trên, có số tin chưa đọc.
class Bell extends StatelessWidget {
  const Bell(this.unread, this.open, {super.key});
  final int unread;
  final VoidCallback open;
  @override
  Widget build(BuildContext context) => IconButton(tooltip: unread > 0 ? 'Thông báo, $unread chưa đọc' : 'Thông báo', onPressed: open, icon: Badge(isLabelVisible: unread > 0, backgroundColor: hoa, label: Text(unread > 99 ? '99+' : '$unread'), child: const Icon(Icons.notifications_none)));
}

/// Hộp thông báo của khách và tài xế.
class NoticesPage extends StatefulWidget {
  const NoticesPage({super.key, required this.open});
  final void Function(Json data) open;
  @override
  State<NoticesPage> createState() => _NoticesPageState();
}

class _NoticesPageState extends State<NoticesPage> {
  int pages = 1;
  bool? quiet;

  Future<void> tap(Json n, Future<void> Function() reload) async {
    if (n['read'] != true) await attempt(context, () => ApiScope.read(context).post('/notices/read', {'id': n['id']}));
    final data = {'kind': n['kind'], if (n['orderId'] != null) 'order': '${n['orderId']}', if (n['tripId'] != null) 'trip': '${n['tripId']}', if (n['ticketId'] != null) 'ticket': '${n['ticketId']}'};
    if (n['kind'] == 'Message') return reload();
    if (mounted) Navigator.pop(context);
    widget.open(data);
  }

  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context), driver = api.kind == 'driver';
    return Scaffold(
      appBar: AppBar(title: const Text('Thông báo')),
      body: Loader(
        path: '/notices?page=$pages',
        builder: (context, r, reload) {
          final list = r['list']['items'] as List, total = r['list']['total'] as int;
          return Rows(children: [
            if ((r['unread'] as int) > 0)
              Padding(padding: const EdgeInsets.only(bottom: 10), child: BusyButton('Đánh dấu đã đọc hết', () async {
                await attempt(context, () => api.post('/notices/read', {}));
                await reload();
              }, quiet: true)),
            if (list.isEmpty) const Padding(padding: EdgeInsets.all(30), child: Text('Chưa có thông báo nào.', textAlign: TextAlign.center, style: TextStyle(color: slate, fontSize: 16))),
            for (final n in list)
              Box(
                onTap: () => tap(n as Json, reload),
                border: n['read'] == true ? null : hoa,
                child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Icon(noticeIcons[n['kind']] ?? Icons.notifications_none, color: n['read'] == true ? slate : hoa),
                  const SizedBox(width: 12),
                  Expanded(child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [Text('${n['title']}', style: TextStyle(fontSize: 16, fontWeight: n['read'] == true ? FontWeight.w400 : FontWeight.w700)), Text('${n['body']}'), Text(when(n['at']), style: const TextStyle(color: slate, fontSize: 13.5))])),
                ]),
              ),
            if (total > 30)
              Row(children: [
                Expanded(child: OutlinedButton(onPressed: pages > 1 ? () => setState(() => pages--) : null, child: const Text('Mới hơn'))),
                const SizedBox(width: 10),
                Expanded(child: OutlinedButton(onPressed: pages * 30 < total ? () => setState(() => pages++) : null, child: const Text('Cũ hơn'))),
              ]),
            const Heading('Cách nhận tin'),
            if (driver) ...[
              const Text('Máy im lặng khi có đơn? Thử chuông, rồi mở cài đặt để bật thông báo và cho app chạy nền không giới hạn pin.', style: TextStyle(color: slate)),
              const SizedBox(height: 10),
              BusyButton('Thử chuông báo đơn', () async {
                await Alerts.ring('Thử chuông báo đơn', 'Chuông tự tắt sau 8 giây.', 8);
                final ok = await Alerts.allowed();
                if (context.mounted) toast(context, ok ? 'Đang đổ chuông. Không nghe thấy thì kiểm tra âm lượng chuông.' : 'Thông báo đang bị tắt. Hãy mở cài đặt để bật.');
              }),
            ] else
              Box(padding: EdgeInsets.zero, child: SwitchListTile(
                title: const Text('Chỉ báo việc cần tôi xử lý'),
                subtitle: const Text('Tài xế tới lấy hàng, giao không được, duyệt phí, tiền về. Tin khác vẫn nằm ở đây.'),
                value: quiet ?? api.me?['profile']?['quietPush'] == true,
                onChanged: (v) async {
                  setState(() => quiet = v);
                  final ok = await attempt(context, () => api.put('/quiet', {'quiet': v}));
                  if (!ok && mounted) setState(() => quiet = !v);
                },
              )),
            const SizedBox(height: 10),
            BusyButton('Mở cài đặt của máy', Alerts.settings, quiet: true),
          ]);
        },
      ),
    );
  }
}
