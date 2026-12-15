import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/localization.dart';
import '../../core/session.dart';
import '../../models/models.dart';
import '../../widgets/common.dart';
import '../../widgets/room_card.dart';
import 'chi_tiet_phong_screen.dart';

/// Màn "Bài đăng đang theo dõi" — vẫn hiện cả bài đang đầy slot, vì đó chính là
/// những bài sinh viên đang chờ có lại chỗ trống.
class DangTheoDoiScreen extends StatefulWidget {
  const DangTheoDoiScreen({super.key});

  @override
  State<DangTheoDoiScreen> createState() => _DangTheoDoiScreenState();
}

class _DangTheoDoiScreenState extends State<DangTheoDoiScreen> {
  late Future<List<Room>> _danhSach = _tai();

  Future<List<Room>> _tai() => context
      .read<Session>()
      .api
      .get('api/phong-tro/theo-doi')
      .then((json) => (json as List).map(Room.fromJson).toList());

  Future<void> _boTheoDoi(Room phong) async {
    String? loi;
    try {
      await context.read<Session>().api.delete('api/phong-tro/${phong.id}/theo-doi');
    } on ApiException catch (e) {
      loi = e.message;
    }
    if (!mounted) return;
    if (loi != null) {
      bao(context: context, message: loi, loi: true);
      return;
    }
    bao(context: context, message: context.t('Bạn đã bỏ theo dõi bài đăng.'));
    setState(() => _danhSach = _tai());
  }

  @override
  Widget build(BuildContext context) {
    Future<void> napLai() async => setState(() => _danhSach = _tai());

    return Scaffold(
      appBar: AppBar(
        title: Text(context.t('Bài đăng đang theo dõi')),
        actions: [
          IconButton(onPressed: napLai, icon: const Icon(Icons.refresh)),
        ],
      ),
      body: FutureBuilder<List<Room>>(
        future: _danhSach,
        builder: (context, snapshot) {
          if (snapshot.hasError) {
            return LoiView(
              thongBao: snapshot.error is ApiException
                  ? (snapshot.error as ApiException).message
                  : context.t('Không tải được danh sách bài đăng đang theo dõi.'),
              tai: napLai,
            );
          }
          if (!snapshot.hasData) return const NangLuongView();

          final danhSach = snapshot.data!;
          if (danhSach.isEmpty) {
            return TrongView(
              icon: Icons.favorite_border,
              chuThich: context.t(
                'Bạn chưa theo dõi bài đăng nào. Hãy mở một phòng rồi bấm Theo dõi để nhận thông báo khi phòng còn slot trống.',
              ),
            );
          }

          return ListView.builder(
            padding: const EdgeInsets.symmetric(vertical: 8),
            itemCount: danhSach.length,
            itemBuilder: (context, chiSo) {
              final phong = danhSach[chiSo];
              return PhongCard(
                phong: phong,
                onTap: () => Navigator.push(
                  context,
                  MaterialPageRoute(builder: (_) => ChiTietPhongScreen(phongId: phong.id)),
                ),
                footer: Padding(
                  padding: const EdgeInsets.fromLTRB(12, 0, 12, 10),
                  child: Align(
                    alignment: Alignment.centerRight,
                    child: TextButton.icon(
                      onPressed: () => _boTheoDoi(phong),
                      icon: Icon(Icons.favorite, color: Colors.red.shade700, size: 18),
                      label: Text(context.t('Bỏ theo dõi')),
                    ),
                  ),
                ),
              );
            },
          );
        },
      ),
    );
  }
}
