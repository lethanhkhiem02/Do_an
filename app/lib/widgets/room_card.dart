import 'package:flutter/material.dart';

import '../core/formatting.dart';
import '../core/localization.dart';
import '../models/models.dart';
import 'common.dart';

/// Thẻ phòng dùng chung cho màn tìm trọ, phòng của chủ trọ và phòng đã thuê.
class PhongCard extends StatelessWidget {
  const PhongCard({
    super.key,
    required this.phong,
    this.onTap,
    this.footer,
    this.hienKhoangCach = true,
    this.margin = const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
  });

  final Room phong;
  final VoidCallback? onTap;
  final Widget? footer;
  final bool hienKhoangCach;
  final EdgeInsetsGeometry margin;

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: margin,
      elevation: phong.isVip ? 2 : 0.8,
      color: Colors.white,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(
          color: phong.isVip ? NhaCai.mauVip.withValues(alpha: 0.75) : Colors.grey.shade200,
          width: phong.isVip ? 1.5 : 1,
        ),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(10, 10, 10, 0),
              child: Stack(
                children: [
                  _DanAnh(anh: phong.anh),
                  if (phong.isVip)
                    const Positioned(
                      top: 8,
                      left: 8,
                      child: _NhanVip(),
                    ),
                  Positioned(
                    top: 8,
                    right: 8,
                    child: NhanTrangThai(trangThai: phong.trangThai),
                  ),
                  if (phong.daTheoDoi)
                    Positioned(
                      bottom: 8,
                      left: 8,
                      child: Container(
                        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                        decoration: BoxDecoration(
                          color: Colors.black54,
                          borderRadius: BorderRadius.circular(20),
                        ),
                        child: Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Icon(Icons.favorite, size: 13, color: Colors.pink.shade300),
                            const SizedBox(width: 4),
                            Text(
                              context.t('Đang theo dõi'),
                              style: const TextStyle(
                                color: Colors.white,
                                fontSize: 11,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                ],
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(14, 12, 14, 14),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.center,
                    children: [
                      Expanded(
                        child: Text(
                          Fmt.tien(phong.gia),
                          style: const TextStyle(
                            fontSize: 19,
                            fontWeight: FontWeight.w800,
                            color: NhaCai.mauChuDao,
                          ),
                        ),
                      ),
                      if (phong.trungBinhSao > 0)
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 3),
                          decoration: BoxDecoration(
                            color: Colors.amber.shade50,
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: Text(
                            Fmt.sao(phong.trungBinhSao, phong.soDanhGia),
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w600,
                              color: Colors.orange.shade800,
                            ),
                          ),
                        ),
                    ],
                  ),
                  const SizedBox(height: 6),
                  Text(
                    phong.moTa,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: const TextStyle(
                      fontSize: 14.5,
                      fontWeight: FontWeight.w600,
                      height: 1.35,
                    ),
                  ),
                  const SizedBox(height: 6),
                  Row(
                    children: [
                      const Icon(Icons.location_on_outlined, size: 16, color: Colors.redAccent),
                      const SizedBox(width: 4),
                      Expanded(
                        child: Text(
                          phong.diaChi,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(fontSize: 13, color: Colors.blueGrey.shade600),
                        ),
                      ),
                      const SizedBox(width: 6),
                      if (hienKhoangCach)
                        NhanKhoangCachTuBan(
                          latitude: phong.latitude,
                          longitude: phong.longitude,
                          diaChi: phong.diaChi,
                        ),
                      if (hienKhoangCach && phong.khoangCach > 0) ...[
                        const SizedBox(width: 6),
                        Text(
                          Fmt.km(phong.khoangCach),
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(
                            fontSize: 12.5,
                            fontWeight: FontWeight.w700,
                            color: NhaCai.mauChuDao,
                          ),
                        ),
                      ],
                    ],
                  ),
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [
                      _Teu(
                        phong.laKyTucXa ? Icons.apartment_outlined : Icons.home_outlined,
                        phong.tenLoaiHinh,
                      ),
                      _Teu(Icons.people_outline, phong.nhanSucChua),
                      if (phong.dienTich != null) _Teu(Icons.straighten, '${Fmt.soThapPhan(phong.dienTich)} m²'),
                      if (phong.coNhaVeSinh) _Teu(Icons.bathtub_outlined, context.t('Vệ sinh riêng')),
                      if (phong.coBanCong) _Teu(Icons.balcony_outlined, context.t('Có ban công')),
                      if (phong.tenChuTro != null) _Teu(Icons.person_outline, phong.tenChuTro!),
                    ],
                  ),
                ],
              ),
            ),
            ?footer,
          ],
        ),
      ),
    );
  }
}

class _DanAnh extends StatefulWidget {
  const _DanAnh({required this.anh});

  final List<String> anh;

  @override
  State<_DanAnh> createState() => _DanAnhState();
}

class _DanAnhState extends State<_DanAnh> {
  final _controller = PageController();
  int _hienTai = 0;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final radius = BorderRadius.circular(12);
    if (widget.anh.isEmpty) {
      return AspectRatio(
        aspectRatio: 16 / 9,
        child: AnhPhongTro(duongDan: '', height: null, borderRadius: radius),
      );
    }
    return Column(
      children: [
        AspectRatio(
          aspectRatio: 16 / 9,
          child: PageView.builder(
            controller: _controller,
            itemCount: widget.anh.length,
            onPageChanged: (chiSo) => setState(() => _hienTai = chiSo),
            itemBuilder: (context, chiSo) => AnhPhongTro(
              duongDan: widget.anh[chiSo],
              height: null,
              borderRadius: radius,
            ),
          ),
        ),
        if (widget.anh.length > 1)
          Padding(
            padding: const EdgeInsets.only(top: 6),
            child: Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                for (var i = 0; i < widget.anh.length; i++)
                  Container(
                    margin: const EdgeInsets.symmetric(horizontal: 3),
                    width: i == _hienTai ? 18 : 7,
                    height: 6,
                    decoration: BoxDecoration(
                      color: i == _hienTai ? NhaCai.mauChuDao : Colors.grey.shade300,
                      borderRadius: BorderRadius.circular(4),
                    ),
                  ),
              ],
            ),
          ),
      ],
    );
  }
}

class _NhanVip extends StatelessWidget {
  const _NhanVip();

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
    decoration: BoxDecoration(color: NhaCai.mauVip, borderRadius: BorderRadius.circular(6)),
    child: const Text(
      'VIP',
      style: TextStyle(color: Colors.white, fontWeight: FontWeight.bold, fontSize: 12),
    ),
  );
}

class _Teu extends StatelessWidget {
  const _Teu(this.icon, this.chu);

  final IconData icon;
  final String chu;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
    decoration: BoxDecoration(
      color: Colors.blueGrey.shade50,
      borderRadius: BorderRadius.circular(6),
    ),
    child: Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 14, color: Colors.blueGrey.shade700),
        const SizedBox(width: 4),
        Text(chu, style: TextStyle(fontSize: 12, color: Colors.blueGrey.shade800)),
      ],
    ),
  );
}
