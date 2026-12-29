import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:http/http.dart' as http;

typedef Json = Map<String, dynamic>;

class ApiException implements Exception {
  final String message;

  final int? status;
  ApiException(this.message, [this.status]);
  @override
  String toString() => message;
}

/// Phiên đăng nhập và mọi lời gọi máy chủ.
class Api extends ChangeNotifier {
  Api({http.Client? client, FlutterSecureStorage? storage})
      : _http = client ?? http.Client(),
        _storage = storage ?? const FlutterSecureStorage();

  final http.Client _http;
  final FlutterSecureStorage _storage;

  /// Máy ảo Android truy cập máy tính qua 10.0.2.2; điện thoại thật dùng địa chỉ máy chủ.
  String server = 'http://10.0.2.2:8230';
  String? token;

  /// staff, customer hoặc driver: quyết định màn hình và nhánh địa chỉ của máy chủ.
  String kind = 'customer';

  /// Người đang đăng nhập: hồ sơ nhân viên, khách hoặc tài xế.
  Json? me;

  /// Khu vực, loại xe, dịch vụ thêm, bảng giá.
  Json catalog = {};
  Json tiles = {};
  bool ready = false;

  bool get signedIn => me != null;
  String get root => switch (kind) { 'driver' => '/driver', 'customer' => '/me', _ => '' };
  String get role => kind == 'staff' ? '${me?['user']?['role'] ?? ''}' : '';
  bool can(List<String> roles) => role == 'Admin' || role == 'Owner' || roles.contains(role);
  List<dynamic> get vehicles => catalog['vehicles'] as List? ?? [];
  Json vehicle(Object? id) => vehicles.firstWhere((v) => v['id'] == id, orElse: () => <String, dynamic>{}) as Json;

  Future<void> start() async {
    try {
      server = await _storage.read(key: 'server') ?? server;
      token = await _storage.read(key: 'token');
      kind = await _storage.read(key: 'kind') ?? kind;
      if (token != null) await loadMe();
    } catch (_) {
      // Không đọc được phiên cũ hoặc mất mạng: về màn hình đăng nhập.
      me = null;
    }
    ready = true;
    notifyListeners();
  }

  void aim(String address) {
    var s = address.trim();
    if (!s.startsWith('http')) s = 'http://$s';
    server = s.replaceAll(RegExp(r'/+$'), '');
    token = null;
  }

  Future<void> login(String address, String who, String name, String password) async {
    aim(address);
    final r = await open('POST', '/login', {'userName': name, 'password': password, 'as': who});
    await _enter(r['token'], who);
  }

  /// Khách hoặc tài xế tự đăng ký; xong là vào luôn.
  Future<void> signUp(String address, String who, Json body) async {
    aim(address);
    final r = await open('POST', who == 'driver' ? '/driver-signup' : '/signup', body);
    await _enter(r['token'], who);
  }

  Future<void> _enter(String t, String who) async {
    kind = who;
    await _keep(t);
    await _storage.write(key: 'kind', value: who);
    await _storage.write(key: 'server', value: server);
    await loadMe();
  }

  Future<void> changePassword(String current, String next) async {
    final r = await post(kind == 'staff' ? '/auth/change-password' : '/change-password', {'current': current, 'new': next});
    await _keep(r['token']);
    await loadMe();
  }

  Future<void> _keep(String t) async {
    token = t;
    await _storage.write(key: 'token', value: t);
  }

  Future<void> loadMe() async {
    if (catalog.isEmpty) await loadCatalog();
    me = await get(kind == 'staff' ? '/auth/me' : '/profile');
    notifyListeners();
  }

  Future<void> loadCatalog() async {
    catalog = await open('GET', '/catalog') ?? <String, dynamic>{};
    tiles = await open('GET', '/map') ?? <String, dynamic>{};
  }

  Future<void> logout() async {
    token = null;
    me = null;
    notifyListeners();
    await _storage.delete(key: 'token');
  }

  Map<String, String> get headers => {if (token != null) 'Authorization': 'Bearer $token', 'X-App': '1'};

  /// Phần công khai: không kèm phiên đăng nhập.
  Future<dynamic> open(String method, String path, [Object? body]) => _send(method, '/public$path', body);
  Future<dynamic> get(String path) => _send('GET', '$root$path');
  Future<dynamic> post(String path, [Object? body]) => _send('POST', '$root$path', body);
  Future<dynamic> delete(String path) => _send('DELETE', '$root$path');
  Future<dynamic> put(String path, Object body) => _send('PUT', '$root$path', body);

  Future<dynamic> _send(String method, String path, [Object? body]) => _guard(() async {
        final req = http.Request(method, Uri.parse('$server/api$path'))..headers.addAll(headers);
        if (body != null) {
          req.headers['Content-Type'] = 'application/json';
          req.body = jsonEncode(body);
        }
        return _http.send(req);
      });

  Future<void> upload(String owner, String filePath) => _guard(() async {
        final req = http.MultipartRequest('POST', Uri.parse('$server/api$root/files?owner=$owner'))..headers.addAll(headers);
        req.files.add(await http.MultipartFile.fromPath('file', filePath));
        return _http.send(req);
      });

  String photoUrl(Object id) => '$server/api$root/files/$id';

  Future<dynamic> _guard(Future<http.StreamedResponse> Function() call) async {
    final http.Response res;
    final sent = token;
    try {
      res = await http.Response.fromStream(await call().timeout(const Duration(seconds: 60)));
    } catch (_) {
      throw ApiException('Không kết nối được máy chủ.');
    }
    final text = utf8.decode(res.bodyBytes);
    dynamic data;
    try {
      data = text.isEmpty ? null : jsonDecode(text);
    } catch (_) {
      throw ApiException('Địa chỉ máy chủ chưa đúng.');
    }
    if (res.statusCode < 300) return data;
    if (res.statusCode == 401 && sent != null && sent == token) await logout();
    throw ApiException(data is Map && data['message'] != null
        ? data['message']
        : res.statusCode == 401
            ? 'Phiên đăng nhập đã hết hạn.'
            : 'Có lỗi xảy ra, vui lòng thử lại.', res.statusCode);
  }
}
