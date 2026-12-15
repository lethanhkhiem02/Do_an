import 'package:flutter/material.dart';

import '../core/app_config.dart';
import '../core/formatting.dart';
import '../core/localization.dart';
import '../core/vi_tri_nguoi_dung.dart';

/// Các widget nhỏ dùng lại ở nhiều màn hình.
class NhaCai {
  static const Color mauChuDao = Color(0xFF1565C0);
  static const Color mauVip = Color(0xFFFFB300);
}

class AnhDaiDien extends StatelessWidget {
  const AnhDaiDien({
    super.key,
    this.tenFile,
    this.hoTen,
    this.kichThuoc = 44,
  });

  final String? tenFile;
  final String? hoTen;
  final double kichThuoc;

  @override
  Widget build(BuildContext context) {
    final url = AppConfig.avatar(tenFile);
    return CircleAvatar(
      radius: kichThuoc / 2,
      backgroundColor: Theme.of(context).colorScheme.primaryContainer,
      backgroundImage: url.isEmpty ? null : NetworkImage(url),
      child: url.isEmpty
          ? Text(
              Fmt.tenHoDem(hoTen ?? 'U'),
              style: TextStyle(
                fontSize: kichThuoc / 2.4,
                fontWeight: FontWeight.bold,
                color: Theme.of(context).colorScheme.onPrimaryContainer,
              ),
            )
          : null,
    );
  }
}

class AnhPhongTro extends StatelessWidget {
  const AnhPhongTro({
    super.key,
    required this.duongDan,
    this.height = 180,
    this.fit = BoxFit.cover,
    this.borderRadius,
  });

  final String duongDan;
  final double? height;
  final BoxFit fit;
  final BorderRadiusGeometry? borderRadius;

  @override
  Widget build(BuildContext context) {
    final url = AppConfig.media(duongDan);
    final radius = borderRadius ?? BorderRadius.circular(12);
    if (url.isEmpty) {
      return _RoomImagePlaceholder(height: height, borderRadius: radius);
    }
    return ClipRRect(
      borderRadius: radius,
      child: Image.network(
        url,
        height: height,
        width: double.infinity,
        fit: fit,
        loadingBuilder: (context, child, progress) => progress == null
            ? child
            : Container(
                height: height,
                width: double.infinity,
                alignment: Alignment.center,
                color: const Color(0xFFEEF1F5),
                child: const SizedBox(
                  width: 24,
                  height: 24,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
              ),
        errorBuilder: (context, error, stack) =>
            _RoomImagePlaceholder(height: height, borderRadius: radius),
      ),
    );
  }
}

class _RoomImagePlaceholder extends StatelessWidget {
  const _RoomImagePlaceholder({required this.height, required this.borderRadius});

  final double? height;
  final BorderRadiusGeometry borderRadius;

  @override
  Widget build(BuildContext context) {
    final compact = height != null && height! < 110;
    return ClipRRect(
      borderRadius: borderRadius,
      child: Container(
        height: height,
        width: double.infinity,
        decoration: BoxDecoration(
          color: const Color(0xFFEEF1F5),
          borderRadius: borderRadius,
          border: Border.all(color: Colors.grey.shade300),
        ),
        alignment: Alignment.center,
        padding: const EdgeInsets.all(8),
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              Icons.home_work_outlined,
              size: compact ? 26 : 44,
              color: Colors.blueGrey.shade500,
            ),
            if (!compact) ...[
              const SizedBox(height: 6),
              Text(
                context.t('Chưa có ảnh'),
                style: TextStyle(
                  fontSize: 12.5,
                  color: Colors.blueGrey.shade600,
                  fontWeight: FontWeight.w600,
                ),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class NangLuongView extends StatelessWidget {
  const NangLuongView({super.key});

  @override
  Widget build(BuildContext context) =>
      const Center(child: Padding(padding: EdgeInsets.all(24), child: CircularProgressIndicator()));
}

class LoiView extends StatelessWidget {
  const LoiView({super.key, required this.thongBao, this.tai});

  final String thongBao;
  final VoidCallback? tai;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(24),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(Icons.error_outline, size: 44, color: Colors.red.shade300),
          const SizedBox(height: 12),
          Text(thongBao, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodyLarge),
          if (tai != null) ...[
            const SizedBox(height: 16),
            FilledButton.tonal(onPressed: tai, child: Text(context.t('Thử lại'))),
          ],
        ],
      ),
    ),
  );
}

class TrongView extends StatelessWidget {
  const TrongView({super.key, required this.icon, required this.chuThich, this.hanhDong});

  final IconData icon;
  final String chuThich;
  final Widget? hanhDong;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(24),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: [
          Icon(icon, size: 48, color: Colors.blueGrey.shade300),
          const SizedBox(height: 12),
          Text(chuThich, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodyLarge),
          if (hanhDong != null) ...[const SizedBox(height: 16), hanhDong!],
        ],
      ),
    ),
  );
}

/// Huy hiệu hiển thị khoảng cách từ vị trí GPS hiện tại (hoặc mốc HUTECH) tới phòng trọ.
class NhanKhoangCachTuBan extends StatelessWidget {
  const NhanKhoangCachTuBan({
    super.key,
    required this.latitude,
    required this.longitude,
    this.diaChi,
  });

  final double? latitude;
  final double? longitude;
  final String? diaChi;

  @override
  Widget build(BuildContext context) {
    return ValueListenableBuilder<MocViTri>(
      valueListenable: ViTriNguoiDung.viTri,
      builder: (context, _, _) {
        final kq = ViTriNguoiDung.khoangCach(latitude, longitude, diaChi: diaChi);
        if (kq == null) return const SizedBox.shrink();
        final nhan = kq.laMacDinhHutech ? context.t('Cách HUTECH') : context.t('Cách bạn');
        // Toạ độ suy từ tên quận chỉ đúng tới vài km; ghi rõ kẻo người xem tưởng
        // đây là khoảng cách đo từ vị trí thật của mình.
        final uocLuong = kq.laUocLuong ? ' (${context.t('ước lượng')})' : '';
        return Container(
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
          decoration: BoxDecoration(
            color: NhaCai.mauChuDao.withValues(alpha: 0.09),
            borderRadius: BorderRadius.circular(12),
            border: Border.all(color: NhaCai.mauChuDao.withValues(alpha: 0.25)),
          ),
          child: Text(
            '📍 $nhan ~${kq.km.toStringAsFixed(1)} km$uocLuong',
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(
              fontSize: 11.5,
              fontWeight: FontWeight.w600,
              color: NhaCai.mauChuDao,
            ),
          ),
        );
      },
    );
  }
}

/// Nhãn trạng thái slot của bài đăng — lấy đúng chữ web đang dùng (SharedResource:
/// SlotStatus*) để cùng một trạng thái không hiện hai cách nói trên hai nền tảng.
class NhanTrangThai extends StatelessWidget {
  const NhanTrangThai({super.key, required this.trangThai});

  final String trangThai;

  @override
  Widget build(BuildContext context) {
    final (mau, chu) = switch (trangThai) {
      'DaChoThue' => (Colors.red.shade400, context.t('Hết slot (đã có người thuê)')),
      'DangGiuCho' => (Colors.orange, context.t('Đang giữ chỗ (đã đặt cọc)')),
      'HetHienThi' => (Colors.blueGrey, context.t('Đã ẩn (hết hạn hiển thị)')),
      _ => (NhaCai.mauChuDao, context.t('Còn slot trống')),
    };
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(color: mau.withValues(alpha: .12), borderRadius: BorderRadius.circular(20)),
      child: Text(chu, style: TextStyle(color: mau, fontWeight: FontWeight.w600, fontSize: 12)),
    );
  }
}

void bao({required BuildContext context, required String message, bool loi = false}) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(
      SnackBar(
        content: Text(message),
        behavior: SnackBarBehavior.floating,
        backgroundColor: loi ? Colors.red.shade700 : null,
      ),
    );
}

Future<bool> xacNhan(BuildContext context, {required String hoi, String yes = 'Đồng ý', String no = 'Hủy'}) async {
  final ketQua = await showDialog<bool>(
    context: context,
    builder: (context) => AlertDialog(
      title: Text(hoi),
      actions: [
        TextButton(onPressed: () => Navigator.pop(context, false), child: Text(context.t(no))),
        FilledButton(onPressed: () => Navigator.pop(context, true), child: Text(context.t(yes))),
      ],
    ),
  );
  return ketQua ?? false;
}
