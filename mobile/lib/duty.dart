import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:geolocator/geolocator.dart';

import 'alerts.dart';
import 'api.dart';
import 'ui.dart';

/// Lấy vị trí; tách riêng để kiểm thử không cần máy thật.
class Gps {
  Future<({double lat, double lng})> now() async {
    if (!await Geolocator.isLocationServiceEnabled()) throw ApiException('Hãy bật định vị trên điện thoại.');
    var p = await Geolocator.checkPermission();
    if (p == LocationPermission.denied) p = await Geolocator.requestPermission();
    if (p == LocationPermission.denied || p == LocationPermission.deniedForever) throw ApiException('App cần quyền vị trí. Hãy cho phép trong Cài đặt.');
    try {
      final x = await Geolocator.getCurrentPosition(locationSettings: const LocationSettings(accuracy: LocationAccuracy.high, timeLimit: Duration(seconds: 15)));
      return (lat: x.latitude, lng: x.longitude);
    } on TimeoutException {
      final x = await Geolocator.getLastKnownPosition();
      if (x == null) throw ApiException('Chưa bắt được vị trí. Hãy ra chỗ thoáng rồi thử lại.');
      return (lat: x.latitude, lng: x.longitude);
    }
  }

  /// Vẫn chạy khi tắt màn hình nhờ thông báo thường trực của Android.
  Stream<({double lat, double lng, double heading})> follow() => Geolocator.getPositionStream(
        locationSettings: defaultTargetPlatform == TargetPlatform.android
            ? AndroidSettings(accuracy: LocationAccuracy.high, distanceFilter: 15, intervalDuration: const Duration(seconds: 5), foregroundNotificationConfig: const ForegroundNotificationConfig(notificationTitle: 'ShipHub đang bật nhận đơn', notificationText: 'Vị trí được gửi để tìm đơn gần bạn.', enableWakeLock: true))
            : const LocationSettings(accuracy: LocationAccuracy.high, distanceFilter: 15),
      ).map((x) => (lat: x.latitude, lng: x.longitude, heading: x.heading));
}

/// Ca chạy của tài xế: gửi vị trí, nhận lời mời, biết chuyến đang chạy.
class Duty extends ChangeNotifier {
  Duty(this.api, {Gps? gps}) : gps = gps ?? Gps();
  final Api api;
  final Gps gps;
  Json state = {};
  String? error;
  ({double lat, double lng, double heading})? at;
  Timer? _beat;
  StreamSubscription<Object?>? _way;
  bool _sending = false, _closed = false;
  Object? _rang, _told;
  bool _primed = false;

  /// Tin mới nhất chưa đọc đến khi app đang mở, để màn hình hiện dòng nhắc.
  final ValueNotifier<Json?> fresh = ValueNotifier(null);

  bool get online => state['online'] == true;
  int? get tripId => state['tripId'] as int?;
  Json? get offer => state['offer'] as Json?;
  int get unread => state['unread'] as int? ?? 0;

  Future<void> start() async {
    await refresh();
    _beat = Timer.periodic(const Duration(seconds: 4), (_) => refresh());
    if (online || tripId != null) _follow();
  }

  void _follow() {
    _way ??= gps.follow().listen((x) => at = x, onError: (_) {});
  }

  void _rest() {
    _way?.cancel();
    _way = null;
  }

  Future<void> refresh() async {
    if (_sending || _closed || api.token == null) return;
    _sending = true;
    try {
      final here = at;
      final sends = here != null && (online || tripId != null);
      _take(sends ? await api.post('/ping', {'lat': here.lat, 'lng': here.lng, 'heading': here.heading.isNaN ? 0 : here.heading}) : await api.get('/state'));
      error = null;
    } on ApiException catch (e) {
      error = e.message;
    }
    _sending = false;
    if (!_closed) notifyListeners();
  }

  void _take(dynamic s) {
    state = (s as Json?) ?? {};
    final id = offer?['id'];
    if (id != null && id != _rang) {
      _rang = id;
      if (Alerts.away) {
        final t = offer!['trip'], stops = t['stops'] as List;
        Alerts.ring('Đơn mới, bạn nhận ${dong(t['net'])}', 'Cách bạn ${q(t['km'])} km. ${stops.first['address']} đến ${stops.last['address']}', (offer!['seconds'] as num).toInt());
      } else {
        HapticFeedback.heavyImpact();
        SystemSound.play(SystemSoundType.alert);
      }
    } else if (id == null && _rang != null) {
      _rang = null;
      Alerts.hush();
    }
    final news = state['news'] as Json?;
    if (news != null && news['id'] != _told) {
      _told = news['id'];
      // Tin có từ trước khi mở app thì chỉ hiện số ở chuông.
      if (_primed) Alerts.away ? Alerts.show(news) : fresh.value = news;
    }
    _primed = true;
  }

  Future<void> turn(bool on) async {
    if (on) {
      final p = await gps.now();
      at = (lat: p.lat, lng: p.lng, heading: 0);
      _take(await api.post('/online', {'online': true, 'lat': p.lat, 'lng': p.lng}));
      _follow();
    } else {
      _take(await api.post('/online', {'online': false}));
      if (tripId == null) _rest();
    }
    notifyListeners();
  }

  @override
  void dispose() {
    _closed = true;
    _beat?.cancel();
    _rest();
    fresh.dispose();
    super.dispose();
  }
}
