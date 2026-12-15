import 'dart:math' as math;

import 'package:flutter/foundation.dart';
import 'package:geolocator/geolocator.dart';

typedef MocViTri = ({double lat, double lng, bool laMacDinhHutech});

/// Lưu tọa độ GPS hiện tại (hoặc mốc mặc định ĐH HUTECH Điện Biên Phủ) để tính
/// khoảng cách đường chim bay tới các phòng trọ trên cả Mobile và Web.
class ViTriNguoiDung {
  static const double hutechLat = 10.8018;
  static const double hutechLng = 106.7144;

  static final ValueNotifier<MocViTri> viTri = ValueNotifier((
    lat: hutechLat,
    lng: hutechLng,
    laMacDinhHutech: true,
  ));

  static bool _dangThu = false;
  static bool _daThu = false;
  static int _soLanThatBei = 0;

  /// GPS tắt hoặc từ chối quyền không phải trạng thái vĩnh viễn — người dùng có
  /// thể bật định vị rồi mở lại màn hình, nên chỉ ngừng thử sau vài lần thất bại.
  static const int _maxLanThu = 3;

  static const List<(String, double, double)> _khuVucToaDo = [
    ('ung van khiem', 10.8055, 106.7145),
    ('dien bien phu', 10.8018, 106.7115),
    ('xo viet nghe tinh', 10.8035, 106.7112),
    ('dinh bo linh', 10.8118, 106.7081),
    ('vo van ngan', 10.8505, 106.7720),
    ('nguyen van bao', 10.8225, 106.6875),
    ('khu cong nghe cao', 10.8411, 106.8099),
    ('duong d1', 10.8411, 106.8099),
    ('lang dai hoc', 10.8700, 106.7984),
    ('binh thanh', 10.8045, 106.7095),
    ('thu duc', 10.8495, 106.7717),
    ('go vap', 10.8290, 106.6780),
    ('phu nhuan', 10.7992, 106.6803),
    ('tan binh', 10.8015, 106.6528),
    ('tan phu', 10.7905, 106.6282),
    ('binh tan', 10.7652, 106.6038),
    ('quan 12', 10.8671, 106.6413),
    ('q12', 10.8671, 106.6413),
    ('quan 10', 10.7746, 106.6674),
    ('q10', 10.7746, 106.6674),
    ('quan 9', 10.8428, 106.8090),
    ('q9', 10.8428, 106.8090),
    ('quan 7', 10.7340, 106.7216),
    ('q7', 10.7340, 106.7216),
    ('quan 5', 10.7540, 106.6634),
    ('q5', 10.7540, 106.6634),
    ('quan 4', 10.7578, 106.7013),
    ('q4', 10.7578, 106.7013),
    ('quan 3', 10.7844, 106.6844),
    ('q3', 10.7844, 106.6844),
    ('quan 2', 10.7873, 106.7498),
    ('q2', 10.7873, 106.7498),
    ('quan 1', 10.7757, 106.7004),
    ('q1', 10.7757, 106.7004),
  ];

  static Future<void> capNhatNeuChua() async {
    if (_daThu || _dangThu || _soLanThatBei >= _maxLanThu) return;
    if (!viTri.value.laMacDinhHutech) return;
    _dangThu = true;
    var thanhCong = false;
    try {
      final serviceEnabled = await Geolocator.isLocationServiceEnabled();
      if (!serviceEnabled) return;

      var permission = await Geolocator.checkPermission();
      if (permission == LocationPermission.denied) {
        permission = await Geolocator.requestPermission();
      }
      if (permission == LocationPermission.denied ||
          permission == LocationPermission.deniedForever) {
        return;
      }

      final pos = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.low,
          timeLimit: Duration(seconds: 6),
        ),
      );
      viTri.value = (
        lat: pos.latitude,
        lng: pos.longitude,
        laMacDinhHutech: false,
      );
      thanhCong = true;
    } catch (_) {
      // Từ chối quyền hoặc lỗi/timeout: giữ nguyên mốc mặc định ĐH HUTECH.
    } finally {
      _dangThu = false;
      if (thanhCong) {
        _daThu = true;
      } else {
        _soLanThatBei++;
      }
    }
  }

  /// Trả về tọa độ phòng; nếu thiếu hoặc bằng 0 thì ước lượng theo khu vực trong [diaChi].
  /// Cờ [laUocLuong] báo toạ độ chỉ là tâm quận suy ra từ địa chỉ, không phải vị trí
  /// chủ trọ đã ghim — khoảng cách tính từ đó chỉ đúng tới vài km.
  static ({double lat, double lng, bool laUocLuong})? resolveRoomCoords(
    double? roomLat,
    double? roomLng,
    String? diaChi,
  ) {
    if (roomLat != null && roomLng != null && roomLat != 0 && roomLng != 0) {
      return (lat: roomLat, lng: roomLng, laUocLuong: false);
    }
    if (diaChi == null || diaChi.trim().isEmpty) return null;

    final norm = _boDau(diaChi);
    for (final (kw, lat, lng) in _khuVucToaDo) {
      if (RegExp('(?<![a-z0-9])${RegExp.escape(kw)}(?![a-z0-9])').hasMatch(norm)) {
        return (lat: lat, lng: lng, laUocLuong: true);
      }
    }
    return null;
  }

  /// Tính khoảng cách Haversine (km) từ vị trí hiện tại (hoặc mốc HUTECH) tới phòng.
  static ({double km, bool laMacDinhHutech, bool laUocLuong})? khoangCach(
    double? roomLat,
    double? roomLng, {
    String? diaChi,
  }) {
    final coords = resolveRoomCoords(roomLat, roomLng, diaChi);
    if (coords == null) return null;

    final user = viTri.value;
    const earthRadiusKm = 6371.0;
    final dLat = _toRad(coords.lat - user.lat);
    final dLng = _toRad(coords.lng - user.lng);
    final a = math.sin(dLat / 2) * math.sin(dLat / 2) +
        math.cos(_toRad(user.lat)) *
            math.cos(_toRad(coords.lat)) *
            math.sin(dLng / 2) *
            math.sin(dLng / 2);
    final km = 2 * earthRadiusKm * math.atan2(math.sqrt(a), math.sqrt(1 - a));
    return (
      km: km,
      laMacDinhHutech: user.laMacDinhHutech,
      laUocLuong: coords.laUocLuong,
    );
  }

  static double _toRad(double deg) => deg * math.pi / 180.0;

  static String _boDau(String input) {
    const map = <String, String>{
      'á': 'a', 'à': 'a', 'ả': 'a', 'ã': 'a', 'ạ': 'a',
      'ă': 'a', 'ắ': 'a', 'ằ': 'a', 'ẳ': 'a', 'ẵ': 'a', 'ặ': 'a',
      'â': 'a', 'ấ': 'a', 'ầ': 'a', 'ẩ': 'a', 'ẫ': 'a', 'ậ': 'a',
      'é': 'e', 'è': 'e', 'ẻ': 'e', 'ẽ': 'e', 'ẹ': 'e',
      'ê': 'e', 'ế': 'e', 'ề': 'e', 'ể': 'e', 'ễ': 'e', 'ệ': 'e',
      'í': 'i', 'ì': 'i', 'ỉ': 'i', 'ĩ': 'i', 'ị': 'i',
      'ó': 'o', 'ò': 'o', 'ỏ': 'o', 'õ': 'o', 'ọ': 'o',
      'ô': 'o', 'ố': 'o', 'ồ': 'o', 'ổ': 'o', 'ỗ': 'o', 'ộ': 'o',
      'ơ': 'o', 'ớ': 'o', 'ờ': 'o', 'ở': 'o', 'ỡ': 'o', 'ợ': 'o',
      'ú': 'u', 'ù': 'u', 'ủ': 'u', 'ũ': 'u', 'ụ': 'u',
      'ư': 'u', 'ứ': 'u', 'ừ': 'u', 'ử': 'u', 'ữ': 'u', 'ự': 'u',
      'ý': 'y', 'ỳ': 'y', 'ỷ': 'y', 'ỹ': 'y', 'ỵ': 'y',
      'đ': 'd',
    };
    final lower = input.toLowerCase();
    final sb = StringBuffer();
    for (var i = 0; i < lower.length; i++) {
      final ch = lower[i];
      sb.write(map[ch] ?? ch);
    }
    return sb
        .toString()
        .replaceAll(RegExp(r'[^a-z0-9\s]'), ' ')
        .replaceAll(RegExp(r'\s+'), ' ')
        .trim();
  }
}
