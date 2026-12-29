import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';

import 'ui.dart';

LatLng spot(dynamic p) => LatLng((p['lat'] as num).toDouble(), (p['lng'] as num).toDouble());

/// Đường vẽ dạng polyline 5 số lẻ.
List<LatLng> decode(String s) {
  final out = <LatLng>[];
  var i = 0, la = 0, ln = 0;
  int next() {
    var r = 0, shift = 0, b = 0;
    do {
      b = s.codeUnitAt(i++) - 63;
      r |= (b & 31) << shift;
      shift += 5;
    } while (b >= 32 && i < s.length);
    return (r & 1) != 0 ? ~(r >> 1) : r >> 1;
  }

  while (i < s.length) {
    la += next();
    if (i >= s.length) break;
    ln += next();
    out.add(LatLng(la / 1e5, ln / 1e5));
  }
  return out;
}

Marker mocAt(dynamic s, String number, String state) => Marker(point: spot(s), width: 32, height: 40, alignment: Alignment.topCenter, child: Moc(number, state));
Marker carAt(dynamic p, Object? icon, {bool busy = true}) => Marker(point: spot(p), width: 38, height: 38, child: DecoratedBox(decoration: BoxDecoration(shape: BoxShape.circle, color: busy ? ink : Colors.white, border: Border.all(color: ink, width: 2)), child: Icon(vehicleIcon(icon), color: busy ? Colors.white : ink, size: 21)));

/// Bản đồ dùng chung; [fit] đổi thì ôm lại các điểm.
class MapBox extends StatefulWidget {
  const MapBox({super.key, this.markers = const [], this.line = const [], this.dashed = false, this.center, this.fit = '', this.onTap, this.onMoved});
  final List<Marker> markers;
  final List<LatLng> line;
  final bool dashed;
  final LatLng? center;
  final String fit;
  final ValueChanged<LatLng>? onTap, onMoved;

  /// Kiểm thử không tải nền bản đồ.
  static bool tiles = true;
  @override
  State<MapBox> createState() => _MapBoxState();
}

class _MapBoxState extends State<MapBox> {
  final control = MapController();
  bool ready = false;

  @override
  void didUpdateWidget(MapBox old) {
    super.didUpdateWidget(old);
    if (old.fit != widget.fit) WidgetsBinding.instance.addPostFrameCallback((_) => frame());
  }

  void frame() {
    if (!ready || !mounted) return;
    final all = [...widget.markers.map((m) => m.point), ...widget.line];
    if (all.isEmpty) return;
    if (all.length == 1 || all.every((p) => p == all.first)) {
      control.move(all.first, 15);
    } else {
      control.fitCamera(CameraFit.bounds(bounds: LatLngBounds.fromPoints(all), padding: const EdgeInsets.all(46), maxZoom: 16));
    }
  }

  @override
  Widget build(BuildContext context) {
    final api = ApiScope.of(context);
    final region = (api.catalog['regions'] as List? ?? []).firstOrNull;
    final start = widget.center ?? widget.markers.firstOrNull?.point ?? (region == null ? const LatLng(10.7769, 106.7009) : spot(region));
    return FlutterMap(
      mapController: control,
      options: MapOptions(
        initialCenter: start,
        initialZoom: 14,
        backgroundColor: const Color(0xFFE3E6E2),
        interactionOptions: const InteractionOptions(flags: InteractiveFlag.all & ~InteractiveFlag.rotate),
        onTap: widget.onTap == null ? null : (_, p) => widget.onTap!(p),
        onPositionChanged: (camera, byHand) {
          if (byHand) widget.onMoved?.call(camera.center);
        },
        onMapReady: () {
          ready = true;
          WidgetsBinding.instance.addPostFrameCallback((_) => frame());
        },
      ),
      children: [
        if (MapBox.tiles) TileLayer(urlTemplate: api.tiles['tiles'] as String? ?? 'https://tile.openstreetmap.org/{z}/{x}/{y}.png', userAgentPackageName: 'vn.congty.shiphub'),
        if (widget.line.length > 1) PolylineLayer(polylines: [Polyline(points: widget.line, color: hoa, strokeWidth: 5, pattern: widget.dashed ? StrokePattern.dashed(segments: const [12, 8]) : const StrokePattern.solid())]),
        MarkerLayer(markers: widget.markers),
        // Nền Goong chỉ có dạng vector nên app vẫn dùng nền OpenStreetMap.
        Align(alignment: Alignment.bottomLeft, child: Container(color: Colors.white70, padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2), child: Text(api.tiles['provider'] == 'google' ? '© Google' : '© OpenStreetMap', style: const TextStyle(fontSize: 11)))),
      ],
    );
  }
}
