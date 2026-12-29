import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/services.dart';
import 'package:flutter/widgets.dart';

import 'api.dart';

/// Chuông, thông báo của máy và Firebase. App chưa nối Firebase vẫn báo được khi còn chạy nền.
class Alerts {
  Alerts._();
  static const channel = MethodChannel('shiphub/alert');
  static void Function(Json data)? _open;
  static void Function()? _changed;
  static Api? _api;
  static Future<bool>? _link;
  static String? _id;

  /// App đang bị che hoặc tắt màn hình.
  static bool get away {
    final s = WidgetsBinding.instance.lifecycleState;
    return s != null && s != AppLifecycleState.resumed;
  }

  static Future<T?> _native<T>(String method, [Object? args]) async {
    try {
      return await channel.invokeMethod<T>(method, args);
    } on MissingPluginException {
      return null;
    } on PlatformException {
      return null;
    }
  }

  /// [open] mở đúng trang khi người dùng bấm thông báo; [changed] chạy khi có tin đẩy lúc app đang mở.
  static Future<void> start(Api api, {required void Function(Json data) open, required void Function() changed}) async {
    _api = api;
    _open = open;
    _changed = changed;
    channel.setMethodCallHandler((c) async {
      if (c.method == 'open') _open?.call(Json.from(c.arguments as Map));
    });
    final first = await _native<Map<Object?, Object?>>('first');
    if (first != null) _open?.call(Json.from(first));
    await _native<void>('ask');
    if (await (_link ??= _connect())) {
      if (_id != null) await _register();
      try {
        // Mã máy trả về qua onRegistered.
        await FirebaseMessaging.instance.register();
      } catch (_) {
        // Máy không có dịch vụ Google: vẫn báo được khi app chạy nền.
      }
    }
  }

  static Future<bool> _connect() async {
    try {
      await Firebase.initializeApp();
      final m = FirebaseMessaging.instance;
      m.onRegistered.listen((id) {
        _id = id;
        _register();
      }, onError: (_) {});
      FirebaseMessaging.onMessage.listen((_) => _changed?.call());
      FirebaseMessaging.onMessageOpenedApp.listen((x) => _open?.call(x.data));
      final first = await m.getInitialMessage();
      if (first != null) _open?.call(first.data);
      return true;
    } catch (_) {
      return false; // chưa có cấu hình Firebase
    }
  }

  static Future<void> _register() async {
    final api = _api, id = _id;
    if (api?.token == null || id == null) return;
    try {
      await api!.post('/device', {'token': id, 'platform': 'android'});
    } on ApiException {
      // Lần mở app sau sẽ gửi lại.
    }
  }

  /// Gọi trước khi đăng xuất, để máy này không nhận tin của người cũ.
  static Future<void> leave(Api api) async {
    _api = null;
    _open = null;
    _changed = null;
    if (_id == null) return;
    try {
      await api.post('/device/forget', {'token': _id});
    } on ApiException {
      // Người đăng nhập sau trên máy này sẽ thay thế.
    }
  }

  /// Chuông lặp tới khi hết giờ, bấm vào, hoặc lời mời không còn.
  static Future<void> ring(String title, String body, int seconds) => _native<void>('show', {'tag': 'offer', 'title': title, 'body': body, 'seconds': seconds < 1 ? 1 : seconds, 'data': {'kind': 'Offer'}});
  static Future<void> hush() => _native<void>('cancel', 'offer');

  /// Cùng nhãn với tin gửi qua Firebase nên một tin không hiện hai lần.
  static Future<void> show(Json n) => _native<void>('show', {
        'tag': 'n${n['id']}', 'title': '${n['title']}', 'body': '${n['body']}', 'seconds': 0,
        'data': {'id': '${n['id']}', 'kind': '${n['kind']}', if (n['orderId'] != null) 'order': '${n['orderId']}', if (n['tripId'] != null) 'trip': '${n['tripId']}', if (n['ticketId'] != null) 'ticket': '${n['ticketId']}'},
      });
  static Future<bool> allowed() async => await _native<bool>('allowed') ?? true;
  static Future<void> settings() => _native<void>('settings');
}
