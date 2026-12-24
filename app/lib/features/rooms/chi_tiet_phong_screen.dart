import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/formatting.dart';
import '../../core/localization.dart';
import '../../core/session.dart';
import '../../core/thanh_toan.dart';
import '../../core/vi_tri_nguoi_dung.dart';
import '../../models/models.dart';
import '../../widgets/ban_do.dart';
import '../../widgets/common.dart';
import '../../widgets/room_card.dart';
import '../../widgets/tien_ich_xung_quanh.dart';
import '../chat/tro_chuyen_screen.dart';
import 'dang_phong_screen.dart';

class ChiTietPhongScreen extends StatefulWidget {
  const ChiTietPhongScreen({super.key, required this.phongId, this.tomTap});

  final int phongId;
  final Room? tomTap;

  @override
  State<ChiTietPhongScreen> createState() => _ChiTietPhongScreenState();
}

class _ChiTietPhongScreenState extends State<ChiTietPhongScreen> with SingleTickerProviderStateMixin {
  static const List<String> _lyDoBaoCao = [
    'Lừa đảo tiền cọc',
    'Phòng trọ không giống ảnh',
    'Chủ trọ có thái độ không tốt / đe dọa',
    'Địa chỉ giả mạo',
    'Thông tin của người đăng không chính xác',
    'Ảnh đại diện không chính xác',
    'Khác',
  ];

  RoomDetail? _phong;
  String? _loi;

  /// Lịch hẹn xem phòng trực tiếp của chính người đang xem (chỉ có sau khi đặt cọc).
  ViewingAppointment? _lichHen;

  /// Chặn bấm liên tục lúc đang gửi yêu cầu theo dõi, tránh ghi trùng bản ghi.
  bool _dangGuiTheoDoi = false;
  late final TabController _tab;

  @override
  void initState() {
    super.initState();
    _tab = TabController(length: 2, vsync: this);
    ViTriNguoiDung.capNhatNeuChua();
    _tai();
  }

  @override
  void dispose() {
    _tab.dispose();
    super.dispose();
  }

  Future<void> _tai() async {
    setState(() => _loi = null);
    try {
      final json = await context.read<Session>().api.get('api/phong-tro/${widget.phongId}');
      final phong = RoomDetail.fromJson(json);
      setState(() => _phong = phong);
      // Chỉ khi đã cọc xong mới có lịch hẹn để tải, tránh thêm một request vô ích.
      if (phong.daDatCoc) await _taiLichHen();
    } on ApiException catch (e) {
      if (mounted) setState(() => _loi = e.message);
    }
  }

  Future<void> _taiLichHen() async {
    ViewingAppointment? lich;
    try {
      final json = await context.read<Session>().api.get('api/lich-xem-phong/cua-toi');
      final cuaMinh = (json as List)
          .map(ViewingAppointment.fromJson)
          .where((l) => l.phongTroId == widget.phongId)
          .toList();
      final choDuyet = cuaMinh.where((l) => l.choXacNhan).toList();
      lich = choDuyet.isNotEmpty ? choDuyet.first : (cuaMinh.isNotEmpty ? cuaMinh.first : null);
    } on ApiException {
      lich = null;
    }
    if (mounted) setState(() => _lichHen = lich);
  }

  /// Mở màn chọn ngày giờ; trả về true nếu vừa gửi yêu cầu thành công.
  Future<bool> _datLichXemPhong() async {
    final phong = _phong;
    if (phong == null) return false;
    final lich = await showModalBottomSheet<ViewingAppointment>(
      context: context,
      isScrollControlled: true,
      builder: (_) => _DatLichXemPhongSheet(phong: phong),
    );
    if (lich == null) return false;
    if (!mounted) return false;
    setState(() => _lichHen = lich);
    bao(context: context, message: context.t('Đã gửi lịch hẹn xem phòng tới chủ trọ.'));
    return true;
  }

  Future<void> _thuePhong() async {
    final phong = _phong;
    if (phong == null) return;
    final duoc = await ThanhToan.chi(
      context,
      session: context.read<Session>(),
      endpoint: 'api/thanhtoan/thue-phong/${phong.id}',
      tenGiaoDich: '${context.t('thuê phòng')} ${Fmt.tien(phong.gia)}',
      phongId: phong.id,
      soNguoiTruoc: phong.soNguoiDangO,
    );
    if (!mounted) return;
    bao(
      context: context,
      message: duoc
          ? context.t('🎉 Thuê phòng thành công!')
          : context.t('Giao dịch chưa hoàn tất.'),
      loi: !duoc,
    );
    _tai();
  }

  Future<void> _datCoc() async {
    final phong = _phong;
    if (phong == null) return;
    final duoc = await ThanhToan.chi(
      context,
      session: context.read<Session>(),
      endpoint: 'api/thanhtoan/dat-coc/${phong.id}',
      tenGiaoDich: context.t('đặt cọc 500.000đ'),
      phongId: phong.id,
      laDatCoc: true,
    );
    if (!mounted) return;
    bao(
      context: context,
      message: duoc
          ? context.t('🎉 Đặt cọc thành công! Hệ thống đang giữ chỗ cho bạn.')
          : context.t('Đặt cọc chưa hoàn tất.'),
      loi: !duoc,
    );
    _tai();
  }

  Future<void> _thanhToanPhanConLai() async {
    final phong = _phong;
    if (phong == null) return;
    final duoc = await ThanhToan.chi(
      context,
      session: context.read<Session>(),
      endpoint: 'api/thanhtoan/phan-con-lai/${phong.id}',
      tenGiaoDich: context.t('phần còn lại'),
      phongId: phong.id,
      soNguoiTruoc: phong.soNguoiDangO,
    );
    if (!mounted) return;
    bao(
      context: context,
      message: duoc
          ? context.t('Đã thanh toán đủ, chúc bạn ở mới vui vẻ!')
          : context.t('Giao dịch chưa hoàn tất.'),
      loi: !duoc,
    );
    _tai();
  }

  Future<void> _huyCoc() async {
    final phong = _phong;
    if (phong == null) return;
    final chac = await xacNhan(
      context,
      hoi: context.t(
        'Hủy cọc phòng này? Bạn chỉ được hoàn 50% (250.000đ) về ví. '
        '50% còn lại nền tảng giữ và trả cho chủ trọ sau 7 ngày, '
        'trừ khi bạn báo cáo phòng không giống tin đăng và admin xác nhận.',
      ),
      yes: context.t('Hủy cọc'),
    );
    if (!chac) return;
    try {
      final json = await context.read<Session>().api.post('api/thanhtoan/huy-coc/${phong.id}');
      final thongBao = json is Map
          ? (json['message'] ?? context.t('Đã hủy cọc.'))
          : context.t('Đã hủy cọc.');
      bao(context: context, message: '$thongBao');
    } on ApiException catch (e) {
      bao(context: context, message: e.message, loi: true);
    }
    _tai();
  }

  Future<void> _baoCao() async {
    String lyDo = _lyDoBaoCao.first;
    final chiTiet = TextEditingController();

    final gui = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => StatefulBuilder(
        builder: (context, rebuild) => AlertDialog(
          title: Text(context.t('Báo cáo phòng trọ')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              DropdownButtonFormField<String>(
                initialValue: lyDo,
                decoration: InputDecoration(
                  labelText: context.t('Lý do'),
                  border: const OutlineInputBorder(),
                ),
                items: [
                  for (final reason in _lyDoBaoCao)
                    DropdownMenuItem(value: reason, child: Text(context.t(reason)))
                ],
                onChanged: (value) => rebuild(() => lyDo = value ?? lyDo),
              ),
              const SizedBox(height: 12),
              TextField(
                controller: chiTiet,
                maxLines: 3,
                decoration: InputDecoration(
                  labelText: context.t('Mô tả thêm (không bắt buộc)'),
                  border: const OutlineInputBorder(),
                ),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialogContext, false),
              child: Text(context.t('Hủy')),
            ),
            FilledButton(
              style: FilledButton.styleFrom(backgroundColor: Colors.red.shade700),
              onPressed: () => Navigator.pop(dialogContext, true),
              child: Text(context.t('Gửi Admin')),
            ),
          ],
        ),
      ),
    );
    if (gui != true) return;

    try {
      await context.read<Session>().api.post(
        'api/phong-tro/${widget.phongId}/bao-cao',
        body: {'lyDo': lyDo, 'chiTiet': chiTiet.text.trim()},
      );
      if (mounted) bao(context: context, message: context.t('🚩 Cảm ơn bạn! Admin sẽ kiểm tra và xử lý ngay.'));
    } on ApiException catch (e) {
      if (mounted) bao(context: context, message: e.message, loi: true);
    }
    chiTiet.dispose();
  }

  Future<void> _danhGia() async {
    int sao = 5;
    final noiDung = TextEditingController();

    final gui = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => StatefulBuilder(
        builder: (context, rebuild) => AlertDialog(
          title: Text(context.t('Đánh giá phòng trọ')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              StatefulBuilder(
                builder: (context, rebuildSao) => Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    for (var i = 1; i <= 5; i++)
                      IconButton(
                        onPressed: () => rebuildSao(() => sao = i),
                        icon: Icon(i <= sao ? Icons.star : Icons.star_border, color: Colors.amber, size: 30),
                      ),
                  ],
                ),
              ),
              TextField(
                controller: noiDung,
                maxLines: 4,
                decoration: InputDecoration(
                  labelText: context.t('Cảm nhận của bạn'),
                  border: const OutlineInputBorder(),
                ),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialogContext, false),
              child: Text(context.t('Hủy')),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialogContext, noiDung.text.trim().isNotEmpty),
              child: Text(context.t('Gửi đánh giá')),
            ),
          ],
        ),
      ),
    );

    if (gui == true) {
      try {
        await context.read<Session>().api.post(
          'api/phong-tro/${widget.phongId}/danh-gia',
          body: {'sao': sao, 'noiDung': noiDung.text.trim()},
        );
        if (mounted) bao(context: context, message: context.t('🎉 Cảm ơn bạn đã để lại đánh giá!'));
        _tai();
      } on ApiException catch (e) {
        if (mounted) bao(context: context, message: e.message, loi: true);
      }
    }
    noiDung.dispose();
  }

  @override
  Widget build(BuildContext context) {
    if (_loi != null) return Scaffold(appBar: AppBar(), body: LoiView(thongBao: _loi!, tai: _tai));
    final phong = _phong;
    if (phong == null) return const Scaffold(body: NangLuongView());

    final session = context.watch<Session>();

    return Scaffold(
      appBar: AppBar(
        title: Text('${context.t('Phòng trọ')} #${phong.id}'),
        actions: [
          if (session.laChuTro && session.user?.id == phong.chuTroId)
            IconButton(
              onPressed: () async {
                final daSua = await Navigator.push<bool>(
                  context,
                  MaterialPageRoute(
                    builder: (_) => DangPhongScreen(phongCanSua: phong),
                  ),
                );
                if (daSua == true && mounted) {
                  _tai();
                }
              },
              tooltip: context.t('Chỉnh sửa'),
              icon: const Icon(Icons.edit_outlined),
            )
          else
            IconButton(
              onPressed: _baoCao,
              tooltip: context.t('Báo cáo lừa đảo'),
              icon: const Icon(Icons.flag_outlined),
            ),
        ],
        bottom: TabBar(
          controller: _tab,
          tabs: [
            Tab(text: context.t('Thông tin')),
            Tab(text: context.t('Tiện ích xung quanh')),
          ],
        ),
      ),
      bottomNavigationBar: _thanhHanhDongDuoi(session, phong),
      body: TabBarView(
        controller: _tab,
        children: [
          _tabThongTin(session, phong),
          Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 1040),
              child: TienIchXungQuanh(phong: phong, duocQuet: _duocQuetTienIch(session, phong)),
            ),
          ),
        ],
      ),
    );
  }

  Widget? _thanhHanhDongDuoi(Session session, RoomDetail phong) {
    final nuts = _nutHanhdDong(session, phong);
    if (nuts.isEmpty) return null;
    return DecoratedBox(
      decoration: BoxDecoration(
        color: Theme.of(context).colorScheme.surface,
        border: Border(top: BorderSide(color: Colors.grey.shade200)),
        boxShadow: const [
          BoxShadow(color: Color(0x12000000), blurRadius: 10, offset: Offset(0, -2)),
        ],
      ),
      child: SafeArea(
        top: false,
        child: Center(
          heightFactor: 1,
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 1040),
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 10),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  for (var i = 0; i < nuts.length; i++) ...[
                    if (i > 0) const SizedBox(height: 8),
                    nuts[i],
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }

  Widget _tabThongTin(Session session, RoomDetail phong) {
    Widget buildGiaVaThongSo() => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                Fmt.tien(phong.gia),
                style: const TextStyle(
                  fontSize: 24,
                  fontWeight: FontWeight.w800,
                  color: NhaCai.mauChuDao,
                ),
              ),
            ),
            NhanTrangThai(trangThai: phong.trangThai),
          ],
        ),
        if (phong.coGiaDien || phong.coGiaNuoc) ...[
          const SizedBox(height: 8),
          Wrap(
            spacing: 12,
            runSpacing: 4,
            children: [
              if (phong.coGiaDien)
                Text(
                  '⚡ ${context.t('Điện')}: ${Fmt.tien(phong.giaDien)}/${context.t('kWh')}',
                  style: const TextStyle(fontWeight: FontWeight.w600),
                ),
              if (phong.coGiaNuoc)
                Text(
                  '💧 ${context.t('Nước')}: ${Fmt.tien(phong.giaNuoc)}/${context.t('m³')}',
                  style: const TextStyle(fontWeight: FontWeight.w600),
                ),
            ],
          ),
        ],
        const SizedBox(height: 8),
        Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Padding(
              padding: EdgeInsets.only(top: 2),
              child: Icon(Icons.location_on_outlined, size: 18, color: Colors.redAccent),
            ),
            const SizedBox(width: 6),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(phong.diaChi, style: Theme.of(context).textTheme.titleMedium),
                  const SizedBox(height: 4),
                  NhanKhoangCachTuBan(
                    latitude: phong.latitude,
                    longitude: phong.longitude,
                    diaChi: phong.diaChi,
                  ),
                ],
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            _TeuMau(
              icon: phong.laKyTucXa ? Icons.apartment_outlined : Icons.home_outlined,
              chu: phong.tenLoaiHinh,
              mau: phong.laKyTucXa ? Colors.indigo : Colors.blueGrey,
            ),
            _TeuMau(
              icon: Icons.people_outline,
              chu: phong.nhanSucChua,
              mau: phong.daDay ? Colors.red : Colors.teal,
            ),
            if (phong.isVip)
              _TeuMau(icon: Icons.workspace_premium, chu: context.t('Tin VIP'), mau: Colors.amber),
            if (phong.dienTich != null)
              _TeuMau(icon: Icons.straighten, chu: '${Fmt.soThapPhan(phong.dienTich)} m²', mau: Colors.blueGrey),
            if (phong.coNhaVeSinh)
              _TeuMau(icon: Icons.bathtub_outlined, chu: context.t('Vệ sinh riêng'), mau: Colors.teal),
            if (phong.coBanCong)
              _TeuMau(icon: Icons.balcony_outlined, chu: context.t('Có ban công'), mau: Colors.teal),
            _TeuMau(
              icon: Icons.event_available_outlined,
              chu: demConLai(Fmt.ngayConLai(phong.ngayHetHan), 'ngày hiển thị'),
              mau: Colors.indigo,
            ),
            if (phong.soNgayGiuPhong != null)
              _TeuMau(
                icon: Icons.hourglass_bottom,
                chu: '${context.t('Giữ chỗ')} ${dem(phong.soNgayGiuPhong!, 'ngày')}',
                mau: Colors.orange,
              ),
          ],
        ),
      ],
    );

    Widget buildMoTa() => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(context.t('Mô tả'), style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold)),
        const SizedBox(height: 6),
        Text(phong.moTa, style: const TextStyle(height: 1.45)),
      ],
    );

    Widget buildBanDo() => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(context.t('Vị trí trên bản đồ'), style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold)),
        const SizedBox(height: 8),
        BanDo(
          diem: [DiemDo(phong: phong, viDo: phong.latitude!, kinhDo: phong.longitude!)],
          height: 220,
          zoom: 15,
        ),
      ],
    );

    Widget buildDanhGia() => Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                context.t('Đánh giá'),
                style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
              ),
            ),
            Text(
              Fmt.sao(phong.trungBinhSao, phong.soDanhGia),
              style: const TextStyle(color: Colors.orange, fontWeight: FontWeight.w600),
            ),
          ],
        ),
        const SizedBox(height: 8),
        if (phong.duocDanhGia) ...[
          OutlinedButton.icon(
            onPressed: _danhGia,
            icon: const Icon(Icons.rate_review_outlined),
            label: Text(context.t('Viết đánh giá cho phòng này')),
          ),
          const SizedBox(height: 12),
        ],
        if (phong.danhGia.isEmpty)
          Text(context.t('Chưa có đánh giá nào cho phòng này.'))
        else
          for (final danhGia in phong.danhGia) _DanhGiaCard(danhGia: danhGia),
      ],
    );

    return Center(
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 1040),
        child: LayoutBuilder(
          builder: (context, constraints) {
            final manHinhRong = constraints.maxWidth >= 768;
            if (!manHinhRong) {
              return ListView(
                padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
                children: [
                  _ThuAnh(anh: phong.anh),
                  const SizedBox(height: 16),
                  buildGiaVaThongSo(),
                  const SizedBox(height: 16),
                  buildMoTa(),
                  const SizedBox(height: 16),
                  _ChuTro(phong: phong, daDangNhap: session.daDangNhap),
                  if (phong.latitude != null && phong.longitude != null) ...[
                    const SizedBox(height: 16),
                    buildBanDo(),
                  ],
                  const SizedBox(height: 16),
                  buildDanhGia(),
                ],
              );
            }

            return SingleChildScrollView(
              padding: const EdgeInsets.all(20),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(
                    flex: 6,
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        _ThuAnh(anh: phong.anh),
                        const SizedBox(height: 18),
                        Card(
                          margin: EdgeInsets.zero,
                          color: Colors.white,
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(14),
                            side: BorderSide(color: Colors.grey.shade200),
                          ),
                          child: Padding(
                            padding: const EdgeInsets.all(16),
                            child: buildMoTa(),
                          ),
                        ),
                        if (phong.latitude != null && phong.longitude != null) ...[
                          const SizedBox(height: 16),
                          buildBanDo(),
                        ],
                        const SizedBox(height: 16),
                        buildDanhGia(),
                      ],
                    ),
                  ),
                  const SizedBox(width: 20),
                  Expanded(
                    flex: 5,
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Card(
                          margin: EdgeInsets.zero,
                          color: Colors.white,
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(14),
                            side: BorderSide(color: Colors.grey.shade200),
                          ),
                          child: Padding(
                            padding: const EdgeInsets.all(16),
                            child: buildGiaVaThongSo(),
                          ),
                        ),
                        const SizedBox(height: 16),
                        _ChuTro(phong: phong, daDangNhap: session.daDangNhap),
                      ],
                    ),
                  ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }

  bool _duocQuetTienIch(Session session, RoomDetail phong) =>
      session.daDangNhap &&
      (session.laAdmin || (session.laChuTro && session.user?.id == phong.chuTroId));

  Future<void> _doiTheoDoi(RoomDetail phong) async {
    if (_dangGuiTheoDoi) return;
    setState(() => _dangGuiTheoDoi = true);

    String? loi;
    try {
      final api = context.read<Session>().api;
      if (phong.daTheoDoi) {
        await api.delete('api/phong-tro/${phong.id}/theo-doi');
      } else {
        await api.post('api/phong-tro/${phong.id}/theo-doi');
      }
    } on ApiException catch (e) {
      loi = e.message;
    }

    if (!mounted) return;
    setState(() => _dangGuiTheoDoi = false);
    if (loi != null) {
      bao(context: context, message: loi, loi: true);
      return;
    }
    await _tai();
  }

  List<Widget> _nutHanhdDong(Session session, RoomDetail phong) {
    if (!session.daDangNhap) {
      return [
        SizedBox(
          width: double.infinity,
          child: Text(
            context.t('Đăng nhập để đặt cọc hoặc thuê phòng này.'),
            textAlign: TextAlign.center,
          ),
        ),
      ];
    }
    if (!session.laSinhVien) return const [];

    final nuts = <Widget>[];

    if (phong.daThue) {
      nuts.add(
        SizedBox(
          width: double.infinity,
          child: FilledButton.tonal(
            onPressed: null,
            child: Text(context.t('Bạn đã thuê phòng này 🎉')),
          ),
        ),
      );
    } else if (phong.daDatCoc) {
      nuts.add(
        Row(
          children: [
            Expanded(
              child: FilledButton.icon(
                onPressed: _thanhToanPhanConLai,
                icon: const Icon(Icons.payments_outlined),
                label: Text(context.t('Thanh toán phần còn lại')),
              ),
            ),
            const SizedBox(width: 8),
            OutlinedButton(
              onPressed: _huyCoc,
              style: OutlinedButton.styleFrom(foregroundColor: Colors.red.shade700),
              child: Text(context.t('Hủy cọc')),
            ),
          ],
        ),
      );
      nuts.add(_NutDatLichHen(lich: _lichHen, onDat: _datLichXemPhong));
    } else if (!phong.conTrong) {
      nuts.add(
        SizedBox(
          width: double.infinity,
          child: FilledButton.tonal(
            onPressed: null,
            child: Text(
              phong.daDay
                  ? context.t('Phòng đã đủ người thuê')
                  : phong.dangDuocGiU
                  ? context.t('Phòng đang được người khác giữ chỗ')
                  : context.t('Tin đăng đã hết hạn hiển thị'),
            ),
          ),
        ),
      );
    } else {
      final coCocKhacDangHoatDong =
          (phong.nguoiDatCocId ?? '').isNotEmpty &&
          phong.nguoiDatCocId != session.user?.id &&
          phong.hanDatCoc != null &&
          phong.hanDatCoc!.isAfter(DateTime.now());
      if (coCocKhacDangHoatDong) {
        nuts.add(
          Text(
            context.t('Đang có 1 chỗ được đặt cọc tạm giữ; bạn vẫn có thể chọn Thuê ngay cho các chỗ còn trống.'),
            textAlign: TextAlign.center,
            style: TextStyle(fontSize: 12, color: Colors.orange.shade800),
          ),
        );
      }
      nuts.add(
        Row(
          children: [
            if (!coCocKhacDangHoatDong) ...[
              Expanded(
                child: OutlinedButton.icon(
                  onPressed: _datCoc,
                  icon: const Icon(Icons.lock_clock),
                  label: Text(context.t('Đặt cọc 500.000đ')),
                ),
              ),
              const SizedBox(width: 8),
            ],
            Expanded(
              child: FilledButton.icon(
                onPressed: _thuePhong,
                icon: const Icon(Icons.key_outlined),
                label: Text(context.t('Thuê ngay')),
              ),
            ),
          ],
        ),
      );
    }

    // Nút theo dõi hiện cả khi bài đã đầy slot: đợi có lại chỗ trống chính là lý do theo dõi.
    if (session.user?.id != null && session.user!.id != phong.chuTroId) {
      nuts.add(
        SizedBox(
          width: double.infinity,
          child: OutlinedButton.icon(
            onPressed: _dangGuiTheoDoi ? null : () => _doiTheoDoi(phong),
            icon: Icon(
              phong.daTheoDoi ? Icons.favorite : Icons.favorite_border,
              color: phong.daTheoDoi ? Colors.red.shade700 : null,
            ),
            label: Text(phong.daTheoDoi ? context.t('Đang theo dõi') : context.t('Theo dõi bài đăng')),
          ),
        ),
      );
      nuts.add(
        Text(
          context.t('Nhận thông báo ngay khi bài đăng này còn lại slot trống.'),
          textAlign: TextAlign.center,
          style: const TextStyle(fontSize: 12, color: Colors.grey),
        ),
      );
    }

    return nuts;
  }
}

class _ThuAnh extends StatefulWidget {
  const _ThuAnh({required this.anh});

  final List<String> anh;

  @override
  State<_ThuAnh> createState() => _ThuAnhState();
}

class _ThuAnhState extends State<_ThuAnh> {
  final PageController _pageCtrl = PageController();
  int _hienTai = 0;

  @override
  void dispose() {
    _pageCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final radius = BorderRadius.circular(14);
    if (widget.anh.isEmpty) {
      return AspectRatio(
        aspectRatio: 16 / 9,
        child: AnhPhongTro(duongDan: '', height: null, borderRadius: radius),
      );
    }

    return Column(
      children: [
        Stack(
          children: [
            AspectRatio(
              aspectRatio: 16 / 9,
              child: PageView.builder(
                controller: _pageCtrl,
                itemCount: widget.anh.length,
                onPageChanged: (chiSo) => setState(() => _hienTai = chiSo),
                itemBuilder: (context, chiSo) => AnhPhongTro(
                  duongDan: widget.anh[chiSo],
                  height: null,
                  borderRadius: radius,
                ),
              ),
            ),
            Positioned(
              right: 10,
              bottom: 10,
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                decoration: BoxDecoration(
                  color: Colors.black54,
                  borderRadius: BorderRadius.circular(20),
                ),
                child: Text(
                  '${_hienTai + 1}/${widget.anh.length}',
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 12,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
            ),
          ],
        ),
        if (widget.anh.length > 1) ...[
          const SizedBox(height: 8),
          SizedBox(
            height: 62,
            child: ListView.separated(
              scrollDirection: Axis.horizontal,
              itemCount: widget.anh.length,
              separatorBuilder: (_, _) => const SizedBox(width: 8),
              itemBuilder: (context, chiSo) => GestureDetector(
                onTap: () {
                  setState(() => _hienTai = chiSo);
                  _pageCtrl.animateToPage(
                    chiSo,
                    duration: const Duration(milliseconds: 220),
                    curve: Curves.easeOut,
                  );
                },
                child: SizedBox(
                  width: 84,
                  child: Stack(
                    fit: StackFit.expand,
                    children: [
                      AnhPhongTro(
                        duongDan: widget.anh[chiSo],
                        height: 62,
                        borderRadius: BorderRadius.circular(8),
                      ),
                      if (_hienTai == chiSo)
                        DecoratedBox(
                          decoration: BoxDecoration(
                            borderRadius: BorderRadius.circular(8),
                            border: Border.all(color: NhaCai.mauChuDao, width: 2.5),
                          ),
                        ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ],
      ],
    );
  }
}

class _ChuTro extends StatelessWidget {
  const _ChuTro({required this.phong, required this.daDangNhap});

  final RoomDetail phong;
  final bool daDangNhap;

  @override
  Widget build(BuildContext context) {
    final session = context.read<Session>();
    final coTheChat =
        daDangNhap && phong.chuTroId != null && session.laSinhVien && session.user?.id != phong.chuTroId;

    return Card(
      margin: EdgeInsets.zero,
      color: Colors.white,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(color: Colors.grey.shade200),
      ),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          children: [
            Row(
              children: [
                AnhDaiDien(tenFile: phong.avatarChuTro, hoTen: phong.tenChuTro, kichThuoc: 52),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          Flexible(
                            child: Text(
                              phong.tenChuTro ?? context.t('Chủ trọ'),
                              style: const TextStyle(fontWeight: FontWeight.bold, fontSize: 16),
                              overflow: TextOverflow.ellipsis,
                            ),
                          ),
                        ],
                      ),
                      if (phong.chuTroDienThoai != null && phong.chuTroDienThoai!.isNotEmpty)
                        Text('${context.t('SĐT:')} ${phong.chuTroDienThoai}',
                            style: Theme.of(context).textTheme.bodySmall),
                      if (phong.chuTroDiaChi != null && phong.chuTroDiaChi!.isNotEmpty)
                        Text(phong.chuTroDiaChi!, style: Theme.of(context).textTheme.bodySmall),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            Row(
              children: [
                if (phong.chuTroId != null)
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () => Navigator.push(
                        context,
                        MaterialPageRoute(
                          builder: (_) => _DanhSachPhongChuTroScreen(
                            chuTroId: phong.chuTroId!,
                            coTheChat: coTheChat,
                            tenChuTroMacDinh: phong.tenChuTro ?? context.t('Chủ trọ'),
                          ),
                        ),
                      ),
                      icon: const Icon(Icons.person_search_outlined, size: 18),
                      label: Text(context.t('Xem chủ trọ & phòng')),
                    ),
                  ),
                if (coTheChat) ...[
                  const SizedBox(width: 8),
                  Expanded(
                    child: FilledButton.icon(
                      onPressed: () => Navigator.push(
                        context,
                        MaterialPageRoute(
                          builder: (_) => TroChuyenScreen(
                            nguoiKhacId: phong.chuTroId!,
                            tenNguoiKhac: phong.tenChuTro ?? context.t('Chủ trọ'),
                          ),
                        ),
                      ),
                      icon: const Icon(Icons.chat_bubble_outline, size: 18),
                      label: Text(context.t('Chat')),
                    ),
                  ),
                ],
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _DanhSachPhongChuTroScreen extends StatefulWidget {
  const _DanhSachPhongChuTroScreen({
    required this.chuTroId,
    this.coTheChat = false,
    this.tenChuTroMacDinh = 'Chủ trọ',
  });

  final String chuTroId;
  final bool coTheChat;
  final String tenChuTroMacDinh;

  @override
  State<_DanhSachPhongChuTroScreen> createState() => _DanhSachPhongChuTroScreenState();
}

class _DanhSachPhongChuTroScreenState extends State<_DanhSachPhongChuTroScreen> {
  late Future<dynamic> _duLieu; 

  @override
  void initState() {
    super.initState();
    _duLieu = _tai();
  }

  Future<dynamic> _tai() async {
    final json = await context.read<Session>().api.get('api/phong-tro/chu-tro/${widget.chuTroId}');
    final map = json is Map<String, dynamic> ? json : <String, dynamic>{};
    final chuTro = map['chuTro'] is Map<String, dynamic>
        ? map['chuTro'] as Map<String, dynamic>
        : <String, dynamic>{};
    final danhSachRaw = (map['danhSachPhong'] as List?) ?? const [];
    final danhSachPhong = danhSachRaw.map(Room.fromJson).toList();
    return {'chuTro': chuTro, 'danhSachPhong': danhSachPhong};
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(context.t('Thông tin chủ trọ'))),
      body: FutureBuilder<dynamic>(
        future: _duLieu,
        builder: (context, snapshot) {
          if (snapshot.hasError) {
            return LoiView(
              thongBao: context.t('Không tải được thông tin chủ trọ.'),
              tai: () => setState(() {
                _duLieu = _tai();
              }),
            );
          }
          if (!snapshot.hasData) return const NangLuongView();

          final chuTro = (snapshot.data!['chuTro'] as Map<String, dynamic>?) ?? const {};
          final danhSachPhong = (snapshot.data!['danhSachPhong'] as List<Room>?) ?? const <Room>[];

          final hoTen = (chuTro['hoTen'] as String?)?.trim();
          final tenHienThi = (hoTen != null && hoTen.isNotEmpty) ? hoTen : widget.tenChuTroMacDinh;
          final email = (chuTro['email'] as String?)?.trim();
          final avatar = chuTro['avatar'] as String?;
          final sdt = (chuTro['soDienThoai'] as String?)?.trim();
          final diaChi = (chuTro['diaChi'] as String?)?.trim();
          final ngaySinhRaw = chuTro['ngaySinh'] as String?;
          final ngaySinh = ngaySinhRaw != null ? DateTime.tryParse(ngaySinhRaw) : null;
          final soLuongPhong = (chuTro['soLuongPhong'] as num?)?.toInt() ?? danhSachPhong.length;
          final soPhongDangChoThue =
              (chuTro['soPhongDangChoThue'] as num?)?.toInt() ?? danhSachPhong.where((p) => !p.daChoThue).length;
          final trungBinhSao = (chuTro['trungBinhSao'] as num?)?.toDouble() ?? 0;
          final soDanhGia = (chuTro['soDanhGia'] as num?)?.toInt() ?? 0;

          return Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 1040),
              child: ListView(
                padding: const EdgeInsets.all(16),
            children: [
              Card(
                margin: EdgeInsets.zero,
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          AnhDaiDien(tenFile: avatar, hoTen: tenHienThi, kichThuoc: 60),
                          const SizedBox(width: 12),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  children: [
                                    Flexible(
                                      child: Text(
                                        tenHienThi,
                                        style: const TextStyle(fontSize: 18, fontWeight: FontWeight.bold),
                                        overflow: TextOverflow.ellipsis,
                                      ),
                                    ),
                                  ],
                                ),
                              ],
                            ),
                          ),
                        ],
                      ),
                      const Divider(height: 20),
                      if (sdt != null && sdt.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 6),
                          child: Text('${context.t('Số điện thoại')}: $sdt'),
                        ),
                      if (email != null && email.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 6),
                          child: Text('${context.t('Email')}: $email'),
                        ),
                      if (diaChi != null && diaChi.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 6),
                          child: Text('${context.t('Địa chỉ')}: $diaChi'),
                        ),
                      if (ngaySinh != null)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 6),
                          child: Text('${context.t('Ngày sinh')}: ${Fmt.ngay(ngaySinh, gio: false)}'),
                        ),
                      const SizedBox(height: 8),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          _TeuMau(
                            icon: Icons.home_work_outlined,
                            chu: '${context.t('Tổng phòng')}: $soLuongPhong',
                            mau: Colors.blueGrey,
                          ),
                          _TeuMau(
                            icon: Icons.meeting_room_outlined,
                            chu: '${context.t('Đang cho thuê')}: $soPhongDangChoThue',
                            mau: Colors.teal,
                          ),
                          _TeuMau(
                            icon: Icons.star_outline,
                            chu: Fmt.sao(trungBinhSao, soDanhGia),
                            mau: Colors.orange,
                          ),
                        ],
                      ),
                      if (widget.coTheChat) ...[
                        const SizedBox(height: 12),
                        SizedBox(
                          width: double.infinity,
                          child: FilledButton.icon(
                            onPressed: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => TroChuyenScreen(
                                  nguoiKhacId: widget.chuTroId,
                                  tenNguoiKhac: tenHienThi,
                                ),
                              ),
                            ),
                            icon: const Icon(Icons.chat_bubble_outline, size: 18),
                            label: Text(context.t('Nhắn tin với chủ trọ')),
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
              ),
              const SizedBox(height: 16),
              Text(
                '${context.t('Danh sách phòng của chủ trọ')} (${danhSachPhong.length})',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              const SizedBox(height: 8),
              if (danhSachPhong.isEmpty)
                TrongView(
                  icon: Icons.house_siding_outlined,
                  chuThich: context.t('Chủ trọ chưa có phòng nào đang hiển thị.'),
                )
              else
                for (final phong in danhSachPhong)
                  PhongCard(
                    phong: phong,
                    onTap: () => Navigator.push(
                      context,
                      MaterialPageRoute(builder: (_) => ChiTietPhongScreen(phongId: phong.id)),
                    ),
                  ),
            ],
              ),
            ),
          );
        },
      ),
    );
  }
}

class _DanhGiaCard extends StatelessWidget {
  const _DanhGiaCard({required this.danhGia});

  final Review danhGia;

  @override
  Widget build(BuildContext context) => Card(
    margin: const EdgeInsets.only(bottom: 8),
    child: ListTile(
      leading: AnhDaiDien(hoTen: danhGia.tenNguoiDanhGia, kichThuoc: 40),
      title: Row(
        children: [
          Expanded(child: Text(danhGia.tenNguoiDanhGia ?? context.t('Người dùng'))),
          for (var i = 1; i <= 5; i++)
            Icon(
              i <= danhGia.sao ? Icons.star : Icons.star_border,
              size: 16,
              color: Colors.amber.shade700,
            ),
        ],
      ),
      subtitle: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(danhGia.noiDung),
          Text(Fmt.tuNho(danhGia.ngayTao), style: Theme.of(context).textTheme.bodySmall),
        ],
      ),
      isThreeLine: true,
    ),
  );
}

class _TeuMau extends StatelessWidget {
  const _TeuMau({required this.icon, required this.chu, required this.mau});

  final IconData icon;
  final String chu;
  final Color mau;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
    decoration: BoxDecoration(color: mau.withValues(alpha: .12), borderRadius: BorderRadius.circular(8)),
    child: Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 16, color: mau),
        const SizedBox(width: 6),
        Text(chu, style: TextStyle(color: mau, fontWeight: FontWeight.w600, fontSize: 12.5)),
      ],
    ),
  );
}

/// Nút đặt lịch xem phòng trực tiếp, chỉ hiện sau khi sinh viên đặt cọc thành công.
/// Đã gửi rồi thì thay bằng dòng trạng thái để biết chủ trọ xác nhận hay từ chối.
class _NutDatLichHen extends StatelessWidget {
  const _NutDatLichHen({required this.lich, required this.onDat});

  final ViewingAppointment? lich;
  final Future<void> Function() onDat;

  @override
  Widget build(BuildContext context) {
    if (lich == null || lich!.daTuChoi) {
      return SizedBox(
        width: double.infinity,
        child: OutlinedButton.icon(
          onPressed: onDat,
          icon: const Icon(Icons.calendar_month_outlined),
          label: Text(
            lich == null
                ? context.t('Đặt lịch xem phòng trực tiếp')
                : context.t('Đặt lại lịch xem phòng trực tiếp'),
          ),
        ),
      );
    }

    final mau = lich!.daXacNhan ? Colors.green.shade700 : Colors.orange.shade800;
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: mau.withValues(alpha: .12),
        borderRadius: BorderRadius.circular(8),
      ),
      child: Row(
        children: [
          Icon(lich!.daXacNhan ? Icons.event_available : Icons.hourglass_bottom, color: mau, size: 20),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              '${context.t('Lịch xem phòng')}: ${Fmt.ngay(lich!.ngayHen)} · ${lich!.trangThaiHienThi}',
              style: TextStyle(color: mau, fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ),
    );
  }
}

/// Màn chọn ngày giờ hẹn xem phòng và ghi chú gửi kèm cho chủ trọ.
class _DatLichXemPhongSheet extends StatefulWidget {
  const _DatLichXemPhongSheet({required this.phong});

  final RoomDetail phong;

  @override
  State<_DatLichXemPhongSheet> createState() => _DatLichXemPhongSheetState();
}

class _DatLichXemPhongSheetState extends State<_DatLichXemPhongSheet> {
  DateTime _ngay = DateTime.now().add(const Duration(days: 1));
  TimeOfDay _gio = const TimeOfDay(hour: 9, minute: 0);
  final _ghiChu = TextEditingController();
  bool _dangGui = false;

  @override
  void dispose() {
    _ghiChu.dispose();
    super.dispose();
  }

  DateTime get _ngayHen => DateTime(_ngay.year, _ngay.month, _ngay.day, _gio.hour, _gio.minute);

  Future<void> _chonNgay() async {
    final ngay = await showDatePicker(
      context: context,
      initialDate: _ngay,
      firstDate: DateTime.now(),
      lastDate: DateTime.now().add(const Duration(days: 30)),
    );
    if (ngay != null) setState(() => _ngay = ngay);
  }

  Future<void> _chonGio() async {
    final gio = await showTimePicker(context: context, initialTime: _gio);
    if (gio != null) setState(() => _gio = gio);
  }

  Future<void> _gui() async {
    if (_dangGui) return;
    final session = context.read<Session>();
    setState(() => _dangGui = true);
    try {
      final json = await session.api.post(
        'api/lich-xem-phong',
        body: {
          'phongTroId': widget.phong.id,
          'ngayHen': _ngayHen.toIso8601String(),
          if (_ghiChu.text.trim().isNotEmpty) 'ghiChu': _ghiChu.text.trim(),
        },
      );
      if (mounted) Navigator.pop(context, ViewingAppointment.fromJson(json));
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _dangGui = false);
      bao(context: context, message: e.message, loi: true);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.only(
        left: 16,
        right: 16,
        top: 16,
        bottom: MediaQuery.viewInsetsOf(context).bottom + 16,
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(context.t('Đặt lịch xem phòng trực tiếp'), style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 4),
          Text(
            '${context.t('Địa chỉ')}: ${widget.phong.diaChi}',
            style: Theme.of(context).textTheme.bodySmall,
          ),
          const SizedBox(height: 16),
          Row(
            children: [
              Expanded(
                child: OutlinedButton.icon(
                  onPressed: _chonNgay,
                  icon: const Icon(Icons.event_outlined),
                  label: Text(Fmt.ngay(_ngayHen, gio: false)),
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: OutlinedButton.icon(
                  onPressed: _chonGio,
                  icon: const Icon(Icons.schedule_outlined),
                  label: Text(_gio.format(context)),
                ),
              ),
            ],
          ),
          const SizedBox(height: 16),
          TextField(
            controller: _ghiChu,
            maxLines: 3,
            decoration: InputDecoration(
              labelText: context.t('Ghi chú cho chủ trọ (không bắt buộc)'),
              border: const OutlineInputBorder(),
            ),
          ),
          const SizedBox(height: 16),
          SizedBox(
            width: double.infinity,
            child: FilledButton(
              onPressed: _dangGui ? null : _gui,
              child: Text(_dangGui ? context.t('Đang gửi...') : context.t('Gửi lịch hẹn cho chủ trọ')),
            ),
          ),
        ],
      ),
    );
  }
}