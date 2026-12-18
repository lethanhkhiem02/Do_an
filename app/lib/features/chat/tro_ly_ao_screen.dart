import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/api_client.dart';
import '../../core/dich.dart';
import '../../core/formatting.dart';
import '../../core/localization.dart';
import '../../core/session.dart';
import '../../models/models.dart';
import '../../widgets/common.dart';
import '../rooms/chi_tiet_phong_screen.dart';

const Color _nenChat = Color(0xFFF4F6FA);
const Color _vienNhat = Color(0xFFE2E8F0);
const Color _vienBubble = Color(0xFFE5E7EB);
const Color _xanhDam = Color(0xFF1E3A8A);
const Color _xanhChinh = Color(0xFF2563EB);
const Color _xamDam = Color(0xFF1E293B);
const Color _vangDiu = Color(0xFFFEF3C7);
const Color _vangVien = Color(0xFFF59E0B);
const Color _vangChu = Color(0xFF92400E);

const String _loiChaoKey =
    '👋 Xin chào! Mình là Trợ lý tìm phòng AI của RoomFinder. Hãy mô tả khu vực, mức giá hoặc tiện ích bạn cần (VD: Phòng gần HUTECH dưới 3 triệu), hoặc bấm "Gợi ý" để chọn nhanh.';
const String _traLoiChaoHoiKey =
    'Chào bạn 👋! Bạn hãy mô tả phòng trọ muốn tìm (khu vực, gần trường, tầm giá, tiện ích) hoặc chọn một gợi ý nhanh bên dưới để mình lọc giúp nhé.';
const String _traLoiMoHoKey =
    'Bạn có thể cho tôi biết khu vực, loại phòng hoặc mức giá mà bạn muốn tìm không?';
const String _traLoiHuongDanKey =
    'Bạn chỉ cần nhập tự nhiên nhu cầu gồm: khu vực/trường học, mức giá, loại phòng hoặc tiện ích (VD: Phòng gần HUTECH dưới 3 triệu, vệ sinh riêng).\nHoặc bấm nút "Gợi ý" bên trái ô nhập để chọn nhanh nhé.';
const String _traLoiChiTietKey =
    'Khi trợ lý gợi ý phòng, bạn bấm nút trắng "Xem chi tiết" trên thẻ phòng để mở trang thông tin đầy đủ (ảnh, giá điện nước, bản đồ, đánh giá và liên hệ chủ trọ).';
const String _traLoiNgonNguKey =
    'Bạn có thể đổi ngôn ngữ VI / EN trong mục Cá nhân trên ứng dụng. Khi bật tiếng Anh, các gợi ý bạn chọn vẫn được AI tìm chính xác.';
const String _loiKetNoiKey =
    'Không thể kết nối tới máy chủ. Vui lòng kiểm tra mạng hoặc server rồi thử lại.';

class _TabGoiY {
  const _TabGoiY({required this.nhan, required this.cau});

  final String nhan;
  final List<String> cau;
}

const List<_TabGoiY> _cacTabGoiY = [
  _TabGoiY(
    nhan: 'Tìm phòng',
    cau: [
      'Phòng phù hợp với tôi',
      'Phòng gần HUTECH dưới 3 triệu',
      'Ký túc xá giá rẻ gần trường',
      'Phòng riêng có vệ sinh riêng',
    ],
  ),
  _TabGoiY(
    nhan: 'Giá & Khu vực',
    cau: [
      'Phòng dưới 4 triệu Bình Thạnh',
      'Phòng trống gần Thủ Đức',
      'Phòng có ban công giá mềm',
      'Phòng studio full nội thất',
    ],
  ),
  _TabGoiY(
    nhan: 'Hỏi đáp nhanh',
    cau: [
      'Cách tìm phòng hiệu quả',
      'Tôi muốn tìm phòng',
      'Cách xem chi tiết phòng',
      'Đổi ngôn ngữ ở đâu',
    ],
  ),
];

/// Lưu lịch sử chat Mini AI theo phiên đăng nhập hiện tại để mở lại không mất dữ liệu.
class _KhoLichSuChatAi extends ChangeNotifier {
  String? chuPhien;
  final List<_TinChat> tinNhan = [_TinChat.loiChao()];
  List<int> lastRoomIds = const [];
  String? lastTruongKey;
  List<String>? lastKhuVuc;
  bool dangGui = false;
  int phienYeuCau = 0;

  bool get daCoTinNguoiDung => tinNhan.any((t) => t.laNguoiDung);

  static String? _khoaPhien(Session session) {
    if (!session.daDangNhap) return null;
    final id = session.user?.id.trim() ?? '';
    if (id.isNotEmpty) return id;
    final email = session.user?.email.trim() ?? '';
    if (email.isNotEmpty) return email;
    return session.api.token;
  }

  void dongBoPhien(Session session) {
    final khoa = _khoaPhien(session);
    if (khoa == null || khoa != chuPhien) {
      chuPhien = khoa;
      datLai(thongBao: false);
    }
  }

  void datLai({bool thongBao = true}) {
    tinNhan
      ..clear()
      ..add(_TinChat.loiChao());
    lastRoomIds = const [];
    lastTruongKey = null;
    lastKhuVuc = null;
    dangGui = false;
    phienYeuCau++;
    if (thongBao) notifyListeners();
  }
}

final _khoLichSu = _KhoLichSuChatAi();

/// Mở Mini Chat AI (`Trợ lý tìm phòng`) dưới dạng bottom sheet trên toàn app.
Future<void> moTroLyRoomFinderSheet(BuildContext context) {
  return showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    enableDrag: true,
    useSafeArea: true,
    backgroundColor: Colors.white,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
    ),
    clipBehavior: Clip.antiAlias,
    builder: (_) => const TroLyRoomFinderSheet(),
  );
}

/// Mini Chat AI tìm phòng theo mô tả tự nhiên qua `POST /api/rooms/ai-search`.
class TroLyRoomFinderSheet extends StatefulWidget {
  const TroLyRoomFinderSheet({super.key});

  @override
  State<TroLyRoomFinderSheet> createState() => _TroLyRoomFinderSheetState();
}

class _TroLyRoomFinderSheetState extends State<TroLyRoomFinderSheet> {
  static const Set<String> _tuChaoHoi = {
    'hi',
    'hello',
    'hey',
    'alo',
    'chào',
    'xin chào',
    'chào bạn',
    'chào trợ lý',
  };

  static const Set<String> _cumMoHo = {
    'tìm phòng',
    'tôi muốn tìm phòng',
    'muốn tìm phòng',
    'cần thuê trọ',
    'cần tìm trọ',
    'tìm trọ',
    'i want to find a room',
    'find a room',
    'find room',
  };

  static const List<String> _cumHoiCachDung = [
    'tìm sao',
    'tìm thế nào',
    'tìm như thế nào',
    'cách tìm',
    'cách dùng',
    'cách sử dụng',
    'hướng dẫn',
    'dùng sao',
    'sài sao',
    'xài sao',
    'help',
    'how to use',
    'how to search',
    'cách tìm phòng hiệu quả',
    'how to search effectively',
  ];

  static final RegExp _coTieuChiPhong = RegExp(
    r'(\d|\b(hutech|quận|q\.?\s*\d|thủ đức|bình thạnh|gò vấp|tân bình|tân phú|phú nhuận|triệu|tr|củ|giá|dưới|trên|ký túc xá|ktx|phòng riêng|phòng trống|mới đăng|vệ sinh|ban công|máy lạnh|gác|studio|nội thất|gần trường)\b)',
  );

  final _nhap = TextEditingController();
  final _scroll = ScrollController();
  bool _moBangGoiY = false;
  int _tabDangChon = 0;

  @override
  void initState() {
    super.initState();
    _khoLichSu.addListener(_khiKhoThayDoi);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _cuonXuoi(nhayThang: true);
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _khoLichSu.dongBoPhien(context.watch<Session>());
  }

  @override
  void dispose() {
    _khoLichSu.removeListener(_khiKhoThayDoi);
    _nhap.dispose();
    _scroll.dispose();
    super.dispose();
  }

  void _khiKhoThayDoi() {
    if (!mounted) return;
    setState(() {});
    _cuonXuoi();
  }

  static String _chuanHoaCau(String raw) {
    return raw
        .toLowerCase()
        .trim()
        .replaceAll(RegExp(r'[!?.,:;~…]+$'), '')
        .replaceAll(RegExp(r'\s+'), ' ')
        .trim();
  }

  static (String, String)? _phanHoiCucBo(String moTa) {
    final norm = _chuanHoaCau(moTa);
    if (norm.isEmpty) return null;
    if (_tuChaoHoi.contains(norm)) return (_traLoiChaoHoiKey, 'greet');
    return null;
  }

  static List<String> _taoGoiYNguCanh(
    String cauHoiVi,
    List<Room> phong, {
    required bool rongHoacLoi,
    required String loai,
  }) {
    final norm = _chuanHoaCau(cauHoiVi);
    final ungVien = <String>[];

    if (loai == 'greet' || loai == 'help' || loai == 'vague') {
      ungVien.addAll([
        'Phòng phù hợp với tôi',
        'Phòng gần HUTECH dưới 3 triệu',
        'Phòng dưới 4 triệu Bình Thạnh',
        'Ký túc xá giá rẻ gần trường',
      ]);
    } else if (rongHoacLoi || phong.isEmpty) {
      ungVien.addAll([
        'Phòng phù hợp với tôi',
        'Phòng gần HUTECH dưới 4 triệu',
        'Phòng dưới 4 triệu Bình Thạnh',
        'Phòng trống gần Thủ Đức',
      ]);
    } else {
      ungVien.addAll([
        if (phong.length >= 2) 'Cái nào rẻ nhất?',
        'Phòng đầu điện nước bao nhiêu?',
        'Có phòng nào rẻ hơn không?',
        'Phòng phù hợp với tôi',
      ]);
    }

    final ketQua = ungVien.where((c) => _chuanHoaCau(c) != norm).toList();
    const duPhong = [
      'Phòng phù hợp với tôi',
      'Phòng gần HUTECH dưới 3 triệu',
      'Phòng dưới 4 triệu Bình Thạnh',
      'Phòng riêng có vệ sinh riêng',
      'Ký túc xá giá rẻ gần trường',
    ];
    for (final muc in duPhong) {
      if (ketQua.length >= 4) break;
      if (!ketQua.contains(muc) && _chuanHoaCau(muc) != norm) {
        ketQua.add(muc);
      }
    }
    return ketQua.take(4).toList();
  }

  static List<Map<String, String>> _taoLichSuGuiLenApi() {
    final turns = <Map<String, String>>[];
    for (final tin in _khoLichSu.tinNhan) {
      if (tin.laLoiChao || tin.cauHoiLoi != null) continue;
      final txt = tin.noiDung.trim();
      if (txt.isEmpty) continue;
      turns.add({
        'role': tin.laNguoiDung ? 'user' : 'assistant',
        'text': txt.length > 220 ? txt.substring(0, 220) : txt,
      });
    }
    if (turns.length <= 6) return turns;
    return turns.sublist(turns.length - 6);
  }

  Future<void> _guiTuO() => _gui(_nhap.text.trim(), xoaO: true);

  Future<void> _gui(
    String cauHoiApi, {
    String? hienThi,
    bool xoaO = false,
    _TinChat? thayTheLoi,
  }) async {
    final moTa = cauHoiApi.trim();
    if (moTa.isEmpty || _khoLichSu.dangGui) return;

    FocusScope.of(context).unfocus();
    if (_moBangGoiY) setState(() => _moBangGoiY = false);

    final session = context.read<Session>();
    _khoLichSu.dongBoPhien(session);

    final lichSuPayload = _taoLichSuGuiLenApi();

    if (thayTheLoi != null) {
      _khoLichSu.tinNhan.remove(thayTheLoi);
    } else {
      _khoLichSu.tinNhan.add(_TinChat.nguoiDung(hienThi ?? moTa));
    }
    if (xoaO) _nhap.clear();

    final cucBo = _phanHoiCucBo(moTa);
    if (cucBo != null) {
      final (noiDungKey, loai) = cucBo;
      _khoLichSu.tinNhan.add(
        _TinChat.phanHoiCucBo(
          noiDungKey,
          goiY: _taoGoiYNguCanh(moTa, const [], rongHoacLoi: false, loai: loai),
        ),
      );
      _khoLichSu.notifyListeners();
      return;
    }

    final chuYeuCau = _khoLichSu.chuPhien;
    final maYeuCau = _khoLichSu.phienYeuCau;
    _khoLichSu.dangGui = true;
    _khoLichSu.notifyListeners();

    try {
      final body = <String, dynamic>{
        'moTa': moTa,
        if (lichSuPayload.isNotEmpty) 'lichSu': lichSuPayload,
        if (_khoLichSu.lastRoomIds.isNotEmpty) 'lastRoomIds': _khoLichSu.lastRoomIds,
        if (_khoLichSu.lastTruongKey != null && _khoLichSu.lastTruongKey!.isNotEmpty)
          'lastTruongKey': _khoLichSu.lastTruongKey,
        if (_khoLichSu.lastKhuVuc != null && _khoLichSu.lastKhuVuc!.isNotEmpty)
          'lastKhuVuc': _khoLichSu.lastKhuVuc,
      };
      final json = await session.api.post(
        'api/rooms/ai-search',
        body: body,
        timeout: const Duration(seconds: 30),
      );
      if (maYeuCau != _khoLichSu.phienYeuCau || chuYeuCau != _khoLichSu.chuPhien) return;

      final map = json is Map ? json : const <String, dynamic>{};
      final ketQua = AiSearchResult.fromJson(json);
      final thongBaoTrim = ketQua.thongBao.trim();
      final intent = '${map['intent'] ?? 'search'}';
      final lyDoCaNhanHoa = '${map['lyDoCaNhanHoa'] ?? ''}'.trim();
      final backendGoiY = (map['goiY'] as List?)
              ?.map((e) => '$e'.trim())
              .where((e) => e.isNotEmpty)
              .take(4)
              .toList() ??
          const <String>[];

      if (ketQua.danhSachPhong.isEmpty &&
          thongBaoTrim == 'Không thể hoàn tất tìm kiếm AI lúc này, vui lòng thử lại sau.') {
        _khoLichSu.tinNhan.add(
          _TinChat.loi(
            noiDung: thongBaoTrim,
            cauHoiLoi: moTa,
            goiY: backendGoiY.isNotEmpty
                ? backendGoiY
                : _taoGoiYNguCanh(moTa, const [], rongHoacLoi: true, loai: 'search'),
          ),
        );
      } else {
        if (ketQua.danhSachPhong.isNotEmpty) {
          _khoLichSu.lastRoomIds = ketQua.danhSachPhong.map((r) => r.id).take(15).toList();
        }
        final truongMoi = '${map['lastTruongKey'] ?? ''}'.trim();
        if (truongMoi.isNotEmpty) _khoLichSu.lastTruongKey = truongMoi;
        final khuVucMoi = (map['lastKhuVuc'] as List?)
            ?.map((e) => '$e'.trim())
            .where((e) => e.isNotEmpty)
            .toList();
        if (khuVucMoi != null && khuVucMoi.isNotEmpty) {
          _khoLichSu.lastKhuVuc = khuVucMoi;
        }

        final daNoiLong =
            ketQua.cacTieuChi.contains('Đã nới lỏng tiêu chí') ||
            ketQua.thongBao.startsWith('Không có phòng khớp 100%');
        final boThongBaoTrung =
            daNoiLong && ketQua.thongBao.startsWith('Không có phòng khớp 100%');
        _khoLichSu.tinNhan.add(
          _TinChat.ketQuaAi(
            noiDung: boThongBaoTrung ? '' : thongBaoTrim,
            phong: ketQua.danhSachPhong,
            daNoiLong: daNoiLong && ketQua.danhSachPhong.isNotEmpty,
            intent: intent,
            lyDoCaNhanHoa: lyDoCaNhanHoa.isEmpty ? null : lyDoCaNhanHoa,
            goiY: backendGoiY.isNotEmpty
                ? backendGoiY
                : _taoGoiYNguCanh(
                    moTa,
                    ketQua.danhSachPhong,
                    rongHoacLoi: ketQua.danhSachPhong.isEmpty,
                    loai: intent,
                  ),
          ),
        );
      }
      _khoLichSu.dangGui = false;
      _khoLichSu.notifyListeners();
    } on ApiException catch (e) {
      if (maYeuCau != _khoLichSu.phienYeuCau || chuYeuCau != _khoLichSu.chuPhien) return;
      _khoLichSu.tinNhan.add(
        _TinChat.loi(
          noiDung: e.statusCode >= 500 ? _loiKetNoiKey : e.message,
          cauHoiLoi: moTa,
          goiY: _taoGoiYNguCanh(moTa, const [], rongHoacLoi: true, loai: 'search'),
        ),
      );
      _khoLichSu.dangGui = false;
      _khoLichSu.notifyListeners();
    } catch (_) {
      if (maYeuCau != _khoLichSu.phienYeuCau || chuYeuCau != _khoLichSu.chuPhien) return;
      _khoLichSu.tinNhan.add(
        _TinChat.loi(
          noiDung: _loiKetNoiKey,
          cauHoiLoi: moTa,
          goiY: _taoGoiYNguCanh(moTa, const [], rongHoacLoi: true, loai: 'search'),
        ),
      );
      _khoLichSu.dangGui = false;
      _khoLichSu.notifyListeners();
    }
  }

  void _cuonXuoi({bool nhayThang = false}) {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!_scroll.hasClients) return;
      final cuoi = _scroll.position.maxScrollExtent;
      if (nhayThang) {
        _scroll.jumpTo(cuoi);
      } else {
        _scroll.animateTo(cuoi, duration: const Duration(milliseconds: 220), curve: Curves.easeOut);
      }
    });
  }

  void _moChiTietPhong(Room phong) {
    final nav = Navigator.of(context);
    Navigator.pop(context);
    nav.push(
      MaterialPageRoute(
        builder: (_) => ChiTietPhongScreen(phongId: phong.id, tomTap: phong),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final media = MediaQuery.of(context);
    final chieuCaoMacDinh = media.size.height * 0.86;
    final chieuCaoKhaDung = media.size.height - media.viewInsets.bottom - media.padding.top - 12;
    final chieuCao = chieuCaoKhaDung < chieuCaoMacDinh
        ? (chieuCaoKhaDung > 260 ? chieuCaoKhaDung : 260.0)
        : chieuCaoMacDinh;
    final dangGui = _khoLichSu.dangGui;
    final tinNhan = _khoLichSu.tinNhan;
    final tabHienTai = _cacTabGoiY[_tabDangChon];

    return Padding(
      padding: EdgeInsets.only(bottom: media.viewInsets.bottom),
      child: SizedBox(
        height: chieuCao,
        child: Column(
          children: [
            Container(
              color: _xanhDam,
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  const SizedBox(height: 8),
                  Container(
                    width: 38,
                    height: 4,
                    decoration: BoxDecoration(
                      color: Colors.white.withValues(alpha: 0.35),
                      borderRadius: BorderRadius.circular(2),
                    ),
                  ),
                  Padding(
                    padding: const EdgeInsets.fromLTRB(16, 8, 8, 12),
                    child: Row(
                      children: [
                        Container(
                          width: 36,
                          height: 36,
                          decoration: const BoxDecoration(
                            color: _vangDiu,
                            shape: BoxShape.circle,
                          ),
                          child: const Icon(
                            Icons.auto_awesome,
                            size: 19,
                            color: _vangChu,
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Text(
                                context.t('Trợ lý tìm phòng'),
                                style: const TextStyle(
                                  fontSize: 15.5,
                                  fontWeight: FontWeight.w700,
                                  color: Colors.white,
                                ),
                              ),
                              const SizedBox(height: 2),
                              Text(
                                context.t('Tra cứu phòng và gợi ý nhanh theo nhu cầu.'),
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: TextStyle(
                                  fontSize: 12,
                                  color: Colors.white.withValues(alpha: 0.85),
                                ),
                              ),
                            ],
                          ),
                        ),
                        if (_khoLichSu.daCoTinNguoiDung)
                          IconButton(
                            tooltip: context.t('Cuộc trò chuyện mới'),
                            onPressed: () {
                              _khoLichSu.datLai();
                              _cuonXuoi(nhayThang: true);
                            },
                            visualDensity: VisualDensity.compact,
                            style: IconButton.styleFrom(
                              backgroundColor: Colors.white.withValues(alpha: 0.14),
                            ),
                            icon: const Icon(
                              Icons.refresh_rounded,
                              size: 20,
                              color: Colors.white,
                            ),
                          ),
                        const SizedBox(width: 4),
                        IconButton(
                          tooltip: context.t('Đóng'),
                          onPressed: () => Navigator.pop(context),
                          visualDensity: VisualDensity.compact,
                          style: IconButton.styleFrom(
                            backgroundColor: Colors.white.withValues(alpha: 0.14),
                          ),
                          icon: const Icon(Icons.close, size: 20, color: Colors.white),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            Expanded(
              child: ColoredBox(
                color: _nenChat,
                child: ListView.builder(
                  controller: _scroll,
                  padding: const EdgeInsets.fromLTRB(12, 12, 12, 10),
                  itemCount: tinNhan.length + (dangGui ? 1 : 0),
                  itemBuilder: (context, chiSo) {
                    if (chiSo >= tinNhan.length) {
                      return const _DangTimBubble();
                    }
                    final tin = tinNhan[chiSo];
                    if (tin.laNguoiDung) {
                      return _BongBongNguoiDung(noiDung: tin.noiDung);
                    }
                    return _TinBotView(
                      key: ValueKey(tin.id),
                      tin: tin,
                      dangGui: dangGui,
                      onChonPhong: _moChiTietPhong,
                      onChonGoiY: (cauVi) => _gui(cauVi, hienThi: context.t(cauVi)),
                      onXongHieuUng: () => _cuonXuoi(),
                      onThuLai: tin.cauHoiLoi == null
                          ? null
                          : () => _gui(tin.cauHoiLoi!, thayTheLoi: tin),
                    );
                  },
                ),
              ),
            ),
            Container(
              decoration: const BoxDecoration(
                color: Colors.white,
                border: Border(top: BorderSide(color: _vienNhat)),
              ),
              child: SafeArea(
                top: false,
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (_moBangGoiY)
                      Container(
                        width: double.infinity,
                        padding: const EdgeInsets.fromLTRB(12, 10, 12, 8),
                        decoration: const BoxDecoration(
                          color: Color(0xFFF8FAFC),
                          border: Border(bottom: BorderSide(color: _vienNhat)),
                        ),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            SingleChildScrollView(
                              scrollDirection: Axis.horizontal,
                              child: Row(
                                children: List.generate(_cacTabGoiY.length, (i) {
                                  final dangChon = i == _tabDangChon;
                                  return Padding(
                                    padding: const EdgeInsets.only(right: 6),
                                    child: InkWell(
                                      borderRadius: BorderRadius.circular(20),
                                      onTap: () => setState(() => _tabDangChon = i),
                                      child: Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 11,
                                          vertical: 5,
                                        ),
                                        decoration: BoxDecoration(
                                          color: dangChon ? _vangDiu : Colors.white,
                                          borderRadius: BorderRadius.circular(20),
                                          border: Border.all(
                                            color: dangChon ? _vangVien : const Color(0xFFCBD5E1),
                                          ),
                                        ),
                                        child: Text(
                                          context.t(_cacTabGoiY[i].nhan),
                                          style: TextStyle(
                                            fontSize: 12.5,
                                            fontWeight: FontWeight.w700,
                                            color: dangChon ? _vangChu : const Color(0xFF475569),
                                          ),
                                        ),
                                      ),
                                    ),
                                  );
                                }),
                              ),
                            ),
                            const SizedBox(height: 8),
                            ConstrainedBox(
                              constraints: const BoxConstraints(maxHeight: 168),
                              child: ListView.separated(
                                shrinkWrap: true,
                                itemCount: tabHienTai.cau.length,
                                separatorBuilder: (_, _) => const SizedBox(height: 5),
                                itemBuilder: (context, idx) {
                                  final cauVi = tabHienTai.cau[idx];
                                  return Material(
                                    color: Colors.white,
                                    shape: RoundedRectangleBorder(
                                      borderRadius: BorderRadius.circular(10),
                                      side: const BorderSide(color: _vienNhat),
                                    ),
                                    clipBehavior: Clip.antiAlias,
                                    child: InkWell(
                                      onTap: dangGui
                                          ? null
                                          : () => _gui(cauVi, hienThi: context.t(cauVi)),
                                      child: Padding(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 11,
                                          vertical: 8,
                                        ),
                                        child: Row(
                                          children: [
                                            Expanded(
                                              child: Text(
                                                context.t(cauVi),
                                                style: const TextStyle(
                                                  fontSize: 13,
                                                  fontWeight: FontWeight.w500,
                                                  color: _xamDam,
                                                ),
                                              ),
                                            ),
                                            const SizedBox(width: 6),
                                            const Icon(
                                              Icons.north_east_rounded,
                                              size: 15,
                                              color: Color(0xFF64748B),
                                            ),
                                          ],
                                        ),
                                      ),
                                    ),
                                  );
                                },
                              ),
                            ),
                          ],
                        ),
                      ),
                    Padding(
                      padding: const EdgeInsets.fromLTRB(10, 8, 10, 10),
                      child: Row(
                        children: [
                          InkWell(
                            borderRadius: BorderRadius.circular(20),
                            onTap: dangGui
                                ? null
                                : () => setState(() => _moBangGoiY = !_moBangGoiY),
                            child: Container(
                              height: 38,
                              padding: const EdgeInsets.symmetric(horizontal: 10),
                              decoration: BoxDecoration(
                                color: _moBangGoiY ? _vangVien : _vangDiu,
                                borderRadius: BorderRadius.circular(20),
                                border: Border.all(
                                  color: _moBangGoiY ? _vangVien : const Color(0xFFFCD34D),
                                ),
                              ),
                              child: Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Icon(
                                    Icons.lightbulb_outline_rounded,
                                    size: 16,
                                    color: _moBangGoiY ? Colors.white : _vangChu,
                                  ),
                                  const SizedBox(width: 4),
                                  Text(
                                    context.t('Gợi ý'),
                                    style: TextStyle(
                                      fontSize: 12.5,
                                      fontWeight: FontWeight.w700,
                                      color: _moBangGoiY ? Colors.white : _vangChu,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                          ),
                          const SizedBox(width: 6),
                          Expanded(
                            child: TextField(
                              controller: _nhap,
                              enabled: !dangGui,
                              minLines: 1,
                              maxLines: 1,
                              textInputAction: TextInputAction.send,
                              onSubmitted: (_) => _guiTuO(),
                              style: const TextStyle(fontSize: 13.5, color: _xamDam),
                              decoration: InputDecoration(
                                isDense: true,
                                filled: true,
                                fillColor: const Color(0xFFF1F5F9),
                                hintText: context.t('Ví dụ: Phòng dưới 3 triệu'),
                                hintStyle: const TextStyle(
                                  fontSize: 13,
                                  color: Color(0xFF64748B),
                                ),
                                border: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(22),
                                  borderSide: BorderSide.none,
                                ),
                                enabledBorder: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(22),
                                  borderSide: BorderSide.none,
                                ),
                                focusedBorder: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(22),
                                  borderSide: const BorderSide(color: _xanhChinh, width: 1.2),
                                ),
                                contentPadding: const EdgeInsets.symmetric(
                                  horizontal: 14,
                                  vertical: 9,
                                ),
                              ),
                            ),
                          ),
                          const SizedBox(width: 6),
                          FilledButton(
                            onPressed: dangGui ? null : _guiTuO,
                            style: FilledButton.styleFrom(
                              backgroundColor: _xanhChinh,
                              disabledBackgroundColor: const Color(0xFF93C5FD),
                              foregroundColor: Colors.white,
                              minimumSize: const Size(0, 38),
                              padding: const EdgeInsets.symmetric(horizontal: 14),
                              shape: const StadiumBorder(),
                            ),
                            child: Text(
                              context.t('Gửi'),
                              style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w700),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _TinChat {
  _TinChat._({
    required this.id,
    required this.laNguoiDung,
    this.laLoiChao = false,
    this.laPhanHoiCucBo = false,
    this.noiDung = '',
    this.phong = const [],
    this.daNoiLong = false,
    this.intent = 'search',
    this.lyDoCaNhanHoa,
    this.cauHoiLoi,
    this.goiY = const [],
    this.daChayChu = false,
  });

  static int _demId = 0;
  static String _taoId() => 'm_${++_demId}_${DateTime.now().microsecondsSinceEpoch}';

  factory _TinChat.loiChao() => _TinChat._(
    id: 'greet',
    laNguoiDung: false,
    laLoiChao: true,
    intent: 'faq',
    goiY: const [
      'Phòng phù hợp với tôi',
      'Phòng gần HUTECH dưới 3 triệu',
      'Phòng dưới 4 triệu Bình Thạnh',
      'Ký túc xá giá rẻ gần trường',
    ],
    daChayChu: true,
  );

  factory _TinChat.phanHoiCucBo(String noiDung, {List<String> goiY = const []}) => _TinChat._(
    id: _taoId(),
    laNguoiDung: false,
    laPhanHoiCucBo: true,
    intent: 'faq',
    noiDung: noiDung,
    goiY: goiY,
  );

  factory _TinChat.nguoiDung(String noiDung) => _TinChat._(
    id: _taoId(),
    laNguoiDung: true,
    noiDung: noiDung,
    daChayChu: true,
  );

  factory _TinChat.ketQuaAi({
    required String noiDung,
    required List<Room> phong,
    required bool daNoiLong,
    String intent = 'search',
    String? lyDoCaNhanHoa,
    List<String> goiY = const [],
  }) => _TinChat._(
    id: _taoId(),
    laNguoiDung: false,
    noiDung: noiDung,
    phong: phong,
    daNoiLong: daNoiLong,
    intent: intent,
    lyDoCaNhanHoa: lyDoCaNhanHoa,
    goiY: goiY,
  );

  factory _TinChat.loi({
    required String noiDung,
    required String cauHoiLoi,
    List<String> goiY = const [],
  }) => _TinChat._(
    id: _taoId(),
    laNguoiDung: false,
    intent: 'error',
    noiDung: noiDung,
    cauHoiLoi: cauHoiLoi,
    goiY: goiY,
  );

  final String id;
  final bool laNguoiDung;
  final bool laLoiChao;
  final bool laPhanHoiCucBo;
  final String noiDung;
  final List<Room> phong;
  final bool daNoiLong;
  final String intent;
  final String? lyDoCaNhanHoa;
  final String? cauHoiLoi;
  final List<String> goiY;
  bool daChayChu;
}

class _BotAvatarNho extends StatelessWidget {
  const _BotAvatarNho();

  @override
  Widget build(BuildContext context) {
    return Container(
      width: 26,
      height: 26,
      decoration: const BoxDecoration(color: _vangDiu, shape: BoxShape.circle),
      child: const Icon(Icons.smart_toy_outlined, size: 14, color: _vangChu),
    );
  }
}

class _BongBongNguoiDung extends StatelessWidget {
  const _BongBongNguoiDung({required this.noiDung});

  final String noiDung;

  @override
  Widget build(BuildContext context) {
    return Align(
      alignment: Alignment.centerRight,
      child: Container(
        margin: const EdgeInsets.symmetric(vertical: 4),
        padding: const EdgeInsets.symmetric(horizontal: 13, vertical: 9),
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.82),
        decoration: const BoxDecoration(
          color: _xanhChinh,
          borderRadius: BorderRadius.only(
            topLeft: Radius.circular(16),
            topRight: Radius.circular(16),
            bottomLeft: Radius.circular(16),
            bottomRight: Radius.circular(4),
          ),
        ),
        child: Text(noiDung, style: const TextStyle(fontSize: 14, color: Colors.white)),
      ),
    );
  }
}

class _DangTimBubble extends StatelessWidget {
  const _DangTimBubble();

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const _BotAvatarNho(),
          const SizedBox(width: 8),
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 13, vertical: 10),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: const BorderRadius.only(
                topLeft: Radius.circular(16),
                topRight: Radius.circular(16),
                bottomLeft: Radius.circular(4),
                bottomRight: Radius.circular(16),
              ),
              border: Border.all(color: _vienBubble),
              boxShadow: const [
                BoxShadow(color: Color(0x0A000000), blurRadius: 6, offset: Offset(0, 2)),
              ],
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                const SizedBox(
                  width: 15,
                  height: 15,
                  child: CircularProgressIndicator(strokeWidth: 2, color: _xanhChinh),
                ),
                const SizedBox(width: 8),
                Text(
                  context.t('Đang tìm phòng phù hợp...'),
                  style: const TextStyle(fontSize: 13.5, color: _xamDam),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _TinBotView extends StatefulWidget {
  const _TinBotView({
    super.key,
    required this.tin,
    required this.dangGui,
    required this.onChonPhong,
    required this.onChonGoiY,
    required this.onXongHieuUng,
    this.onThuLai,
  });

  final _TinChat tin;
  final bool dangGui;
  final ValueChanged<Room> onChonPhong;
  final ValueChanged<String> onChonGoiY;
  final VoidCallback onXongHieuUng;
  final VoidCallback? onThuLai;

  @override
  State<_TinBotView> createState() => _TinBotViewState();
}

class _TinBotViewState extends State<_TinBotView> {
  Timer? _timer;
  List<String> _tu = const [];
  int _soTuDaHien = 0;
  bool _xong = true;
  String _chuGoc = '';

  static String _dinhDangThongBao(BuildContext context, String raw) {
    final trimmed = raw.trim();
    if (trimmed.isEmpty) return '';
    final m = RegExp(r'^Tìm thấy (\d+) phòng phù hợp với mô tả của bạn\.$').firstMatch(trimmed);
    if (m != null) {
      final so = int.tryParse(m.group(1)!) ?? 0;
      return '${context.t('Tìm thấy')} ${dem(so, 'phòng')} ${context.t('phù hợp với mô tả của bạn.')}';
    }
    return context.t(trimmed);
  }

  String _layNoiDung(BuildContext context) {
    final tin = widget.tin;
    final laLoi = tin.cauHoiLoi != null;
    if (tin.laLoiChao) return context.t(_loiChaoKey);
    if (tin.laPhanHoiCucBo || laLoi) return context.t(tin.noiDung);
    return _dinhDangThongBao(context, tin.noiDung);
  }

  void _khoiTaoHieuUng(String fullText) {
    _timer?.cancel();
    _chuGoc = fullText;
    if (widget.tin.daChayChu || fullText.isEmpty) {
      widget.tin.daChayChu = true;
      _xong = true;
      _tu = const [];
      _soTuDaHien = 0;
      return;
    }

    final tach = RegExp(r'\S+\s*').allMatches(fullText).map((m) => m.group(0)!).toList();
    if (tach.length <= 1) {
      widget.tin.daChayChu = true;
      _xong = true;
      _tu = const [];
      _soTuDaHien = 0;
      return;
    }

    widget.tin.daChayChu = true;
    _tu = tach;
    _soTuDaHien = 1;
    _xong = false;
    final buoc = (tach.length / 24).ceil().clamp(1, 4);
    _timer = Timer.periodic(const Duration(milliseconds: 28), (t) {
      if (!mounted) {
        t.cancel();
        return;
      }
      final keTiep = (_soTuDaHien + buoc).clamp(0, _tu.length);
      setState(() {
        _soTuDaHien = keTiep;
        if (keTiep >= _tu.length) {
          _xong = true;
          t.cancel();
          widget.onXongHieuUng();
        }
      });
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final moi = _layNoiDung(context);
    if (_chuGoc != moi) {
      if (_xong && widget.tin.daChayChu) {
        _chuGoc = moi;
      } else {
        _khoiTaoHieuUng(moi);
      }
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final tin = widget.tin;
    final laLoi = tin.cauHoiLoi != null;
    final noiDungDayDu = _layNoiDung(context);
    final rongCanCanhBao = !tin.laLoiChao &&
        !tin.laPhanHoiCucBo &&
        !laLoi &&
        tin.phong.isEmpty &&
        tin.intent == 'empty' &&
        noiDungDayDu.isEmpty;
    final maxBubbleWidth = MediaQuery.sizeOf(context).width * 0.86 - 34;

    final noiDungDangHien = _xong || _tu.isEmpty
        ? noiDungDayDu
        : _tu.take(_soTuDaHien).join();

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const _BotAvatarNho(),
              const SizedBox(width: 8),
              Flexible(
                child: Container(
                  padding: const EdgeInsets.symmetric(horizontal: 13, vertical: 10),
                  constraints: BoxConstraints(
                    maxWidth: maxBubbleWidth > 200 ? maxBubbleWidth : 200,
                  ),
                  decoration: BoxDecoration(
                    color: laLoi ? const Color(0xFFFEF2F2) : Colors.white,
                    borderRadius: const BorderRadius.only(
                      topLeft: Radius.circular(16),
                      topRight: Radius.circular(16),
                      bottomLeft: Radius.circular(4),
                      bottomRight: Radius.circular(16),
                    ),
                    border: Border.all(
                      color: laLoi ? const Color(0xFFFECACA) : _vienBubble,
                    ),
                    boxShadow: const [
                      BoxShadow(color: Color(0x0A000000), blurRadius: 6, offset: Offset(0, 2)),
                    ],
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      if (tin.daNoiLong || rongCanCanhBao)
                        Container(
                          margin: EdgeInsets.only(bottom: noiDungDayDu.isNotEmpty ? 6 : 0),
                          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
                          decoration: BoxDecoration(
                            color: _vangDiu,
                            borderRadius: BorderRadius.circular(10),
                            border: Border.all(color: const Color(0xFFFCD34D)),
                          ),
                          child: Row(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              const Icon(Icons.info_outline, size: 16, color: _vangChu),
                              const SizedBox(width: 6),
                              Expanded(
                                child: Text(
                                  rongCanCanhBao
                                      ? context.t(
                                          'Không có phòng khớp 100% nhu cầu của bạn và hiện chưa có phòng gợi ý phù hợp.',
                                        )
                                      : context.t(
                                          'Không có phòng khớp 100% mọi tiêu chí, dưới đây là các phòng gợi ý gần nhất:',
                                        ),
                                  style: const TextStyle(
                                    fontSize: 12.5,
                                    fontWeight: FontWeight.w600,
                                    color: _vangChu,
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      if (noiDungDangHien.isNotEmpty)
                        Text(
                          noiDungDangHien,
                          style: TextStyle(
                            fontSize: 13.8,
                            height: 1.42,
                            color: laLoi ? Colors.red.shade900 : _xamDam,
                          ),
                        ),
                      if (_xong && widget.onThuLai != null) ...[
                        const SizedBox(height: 8),
                        FilledButton.tonalIcon(
                          onPressed: widget.onThuLai,
                          icon: const Icon(Icons.refresh, size: 17),
                          label: Text(context.t('Thử lại')),
                        ),
                      ],
                      if (_xong &&
                          tin.lyDoCaNhanHoa != null &&
                          tin.lyDoCaNhanHoa!.trim().isNotEmpty) ...[
                        const SizedBox(height: 7),
                        Container(
                          width: double.infinity,
                          padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 6),
                          decoration: BoxDecoration(
                            color: const Color(0xFFEFF6FF),
                            borderRadius: BorderRadius.circular(9),
                            border: Border.all(color: const Color(0xFFBFDBFE)),
                          ),
                          child: Row(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              const Icon(Icons.person_outline_rounded, size: 15, color: _xanhDam),
                              const SizedBox(width: 5),
                              Expanded(
                                child: Text(
                                  tin.lyDoCaNhanHoa!,
                                  style: const TextStyle(
                                    fontSize: 12,
                                    fontWeight: FontWeight.w600,
                                    color: _xanhDam,
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      ],
                      if (_xong && tin.phong.isNotEmpty) ...[
                        const SizedBox(height: 8),
                        for (var i = 0; i < tin.phong.length; i++) ...[
                          if (i > 0) const SizedBox(height: 7),
                          _ThePhongGon(
                            phong: tin.phong[i],
                            onXemChiTiet: () => widget.onChonPhong(tin.phong[i]),
                          ),
                        ],
                      ],
                    ],
                  ),
                ),
              ),
            ],
          ),
          if (_xong && tin.goiY.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(left: 34, top: 6),
              child: ConstrainedBox(
                constraints: BoxConstraints(
                  maxWidth: maxBubbleWidth > 200 ? maxBubbleWidth : 200,
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    for (var i = 0; i < tin.goiY.length && i < 4; i++) ...[
                      if (i > 0) const SizedBox(height: 5),
                      Material(
                        color: Colors.white,
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(10),
                          side: const BorderSide(color: Color(0xFFCBD5E1)),
                        ),
                        clipBehavior: Clip.antiAlias,
                        child: InkWell(
                          onTap: widget.dangGui ? null : () => widget.onChonGoiY(tin.goiY[i]),
                          child: Padding(
                            padding: const EdgeInsets.symmetric(horizontal: 11, vertical: 8),
                            child: Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    context.t(tin.goiY[i]),
                                    style: TextStyle(
                                      fontSize: 12.8,
                                      fontWeight: FontWeight.w600,
                                      color: widget.dangGui ? const Color(0xFF94A3B8) : _xamDam,
                                    ),
                                  ),
                                ),
                                const SizedBox(width: 6),
                                Icon(
                                  Icons.chevron_right_rounded,
                                  size: 18,
                                  color: widget.dangGui
                                      ? const Color(0xFF94A3B8)
                                      : const Color(0xFF64748B),
                                ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _ThePhongGon extends StatelessWidget {
  const _ThePhongGon({
    required this.phong,
    required this.onXemChiTiet,
  });

  final Room phong;
  final VoidCallback onXemChiTiet;

  @override
  Widget build(BuildContext context) {
    final tieuDe = phong.moTa.trim().isEmpty ? '#${phong.id}' : phong.moTa.trim();
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(9),
      decoration: BoxDecoration(
        color: const Color(0xFFF8FAFC),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: _vienNhat),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            tieuDe,
            maxLines: 2,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(
              fontSize: 13.2,
              fontWeight: FontWeight.w700,
              height: 1.3,
              color: _xamDam,
            ),
          ),
          const SizedBox(height: 5),
          Wrap(
            crossAxisAlignment: WrapCrossAlignment.center,
            spacing: 6,
            runSpacing: 4,
            children: [
              Text(
                '${Fmt.tien(phong.gia)}/${context.t('tháng')}',
                style: const TextStyle(
                  fontSize: 12.5,
                  fontWeight: FontWeight.w700,
                  color: Color(0xFFDC2626),
                ),
              ),
              NhanTrangThai(trangThai: phong.trangThai),
              if (phong.diaChi.trim().isNotEmpty)
                Text(
                  '· ${phong.diaChi.trim()}',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontSize: 12,
                    color: Color(0xFF64748B),
                  ),
                ),
            ],
          ),
          const SizedBox(height: 6),
          Row(
            children: [
              if (phong.khoangCach > 0)
                Expanded(
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      const Icon(Icons.location_on_outlined, size: 14, color: _xanhChinh),
                      const SizedBox(width: 3),
                      Flexible(
                        child: Text(
                          '${context.t('Cách trường')} ~${phong.khoangCach.toStringAsFixed(1)} km',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(
                            fontSize: 11.8,
                            fontWeight: FontWeight.w600,
                            color: _xanhChinh,
                          ),
                        ),
                      ),
                    ],
                  ),
                )
              else
                const Spacer(),
              const SizedBox(width: 8),
              OutlinedButton(
                onPressed: onXemChiTiet,
                style: OutlinedButton.styleFrom(
                  backgroundColor: Colors.white,
                  foregroundColor: _xanhDam,
                  side: const BorderSide(color: Color(0xFFCBD5E1)),
                  padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
                  minimumSize: const Size(0, 30),
                  tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                  shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(8)),
                ),
                child: Text(
                  context.t('Xem chi tiết'),
                  style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// Màn hình trợ lý tự động cũ (Home/ChatWithAI), giữ lại để không phá vỡ tham chiếu ngoài.
class TroLyAoScreen extends StatefulWidget {
  const TroLyAoScreen({super.key});

  @override
  State<TroLyAoScreen> createState() => _TroLyAoScreenState();
}

class _TroLyAoScreenState extends State<TroLyAoScreen> {
  static const String _cocNhat = 'Home/ChatWithAI';

  final _nhap = TextEditingController();
  final _scroll = ScrollController();
  final List<_Tin> _tinNhan = [
    _Tin(
      tuBot: true,
      noiDung: x(
        '👋 Xin chào! Mình là Trợ lý tự động RoomFinder. Bạn cứ hỏi về giá thuê, diện tích, '
        'tiện ích, đặt cọc, tin VIP hay cách tìm trọ gần trường nhé.',
      ),
    ),
  ];
  bool _dangGui = false;

  @override
  void dispose() {
    _nhap.dispose();
    _scroll.dispose();
    super.dispose();
  }

  Future<void> _gui() async {
    final cauHoi = _nhap.text.trim();
    if (cauHoi.isEmpty || _dangGui) return;

    setState(() {
      _tinNhan.add(_Tin(noiDung: cauHoi));
      _nhap.clear();
      _dangGui = true;
    });
    _cuonXuoi();

    final api = context.read<Session>().api;
    final loiTrong = context.t('Trợ lý không trả lời, thử lại sau nhé.');
    String traLoi;
    try {
      final json = await api.get(_cocNhat, query: {'message': cauHoi});
      traLoi = json is Map ? '${json['reply'] ?? ''}' : '';
      if (traLoi.isEmpty) {
        throw ApiException(500, loiTrong);
      }
    } on ApiException catch (e) {
      traLoi = '⚠️ ${e.message}';
    }

    if (!mounted) return;
    setState(() {
      _tinNhan.add(_Tin(tuBot: true, noiDung: traLoi));
      _dangGui = false;
    });
    _cuonXuoi();
  }

  void _cuonXuoi() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (_scroll.hasClients) _scroll.jumpTo(_scroll.position.maxScrollExtent);
    });
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: Text(context.t('Trợ lý RoomFinder'))),
      body: Column(
        children: [
          Expanded(
            child: ListView.builder(
              controller: _scroll,
              padding: const EdgeInsets.all(12),
              itemCount: _tinNhan.length + (_dangGui ? 1 : 0),
              itemBuilder: (context, chiSo) {
                if (chiSo >= _tinNhan.length) {
                  return _BongBong(tin: _Tin(tuBot: true, noiDung: context.t('Đang soạn tin...')));
                }
                return _BongBong(tin: _tinNhan[chiSo]);
              },
            ),
          ),
          SafeArea(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(8, 6, 8, 6),
              child: Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: _nhap,
                      minLines: 1,
                      maxLines: 4,
                      textInputAction: TextInputAction.send,
                      onSubmitted: (_) => _gui(),
                      decoration: InputDecoration(
                        hintText: context.t('Nhập câu hỏi cho trợ lý...'),
                        border: const OutlineInputBorder(),
                        contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                      ),
                    ),
                  ),
                  const SizedBox(width: 6),
                  IconButton.filled(
                    onPressed: _dangGui ? null : _gui,
                    icon: const Icon(Icons.send),
                    style: IconButton.styleFrom(backgroundColor: NhaCai.mauChuDao),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _Tin {
  const _Tin({this.noiDung = '', this.tuBot = false});

  final String noiDung;
  final bool tuBot;
}

class _BongBong extends StatelessWidget {
  const _BongBong({required this.tin});

  final _Tin tin;

  @override
  Widget build(BuildContext context) {
    final tuBot = tin.tuBot;

    return Align(
      alignment: tuBot ? Alignment.centerLeft : Alignment.centerRight,
      child: Container(
        margin: const EdgeInsets.symmetric(vertical: 4),
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 9),
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * .82),
        decoration: BoxDecoration(
          color: tuBot ? Colors.grey.shade200 : NhaCai.mauChuDao,
          borderRadius: BorderRadius.only(
            topLeft: const Radius.circular(14),
            topRight: const Radius.circular(14),
            bottomLeft: Radius.circular(tuBot ? 4 : 14),
            bottomRight: Radius.circular(tuBot ? 14 : 4),
          ),
        ),
        child: Text(
          tin.noiDung,
          style: TextStyle(fontSize: 14, color: tuBot ? Colors.black87 : Colors.white),
        ),
      ),
    );
  }
}
