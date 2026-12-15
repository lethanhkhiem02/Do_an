using Do_an_co_so.Api.Dtos;
using Do_an_co_so.Models;

namespace Do_an_co_so.Services
{
    /// <summary>
    /// Chấm điểm tương thích giữa hai hồ sơ ở ghép. Trang web dùng lại cách tính này
    /// để điểm hiện trên trình duyệt giống hệt điểm trong app.
    /// </summary>
    public static class OGhepMatcher
    {
        // 1: bổ trợ nhau nhất (một người có phòng, một người đi tìm),
        // 2: cùng chưa có phòng nên có thể rủ nhau đi thuê chung,
        // 3: cả hai đều đã có phòng riêng.
        public static int UuTienBoTro(HoSoOGhep? cuaMinh, HoSoOGhep cuaNguoiKhac)
        {
            if (cuaMinh == null) return 2;
            if (cuaMinh.DaCoPhong != cuaNguoiKhac.DaCoPhong) return 1;
            return !cuaMinh.DaCoPhong ? 2 : 3;
        }

        public static List<GoiYOGhepDto> GoiY(HoSoOGhep? cuaMinh, IEnumerable<HoSoOGhep> nguoiKhac)
        {
            var ketQua = nguoiKhac.Select(other =>
            {
                var (phanTram, cacTran) = ChamDiem(cuaMinh, other);
                return new GoiYOGhepDto
                {
                    Id = other.Id,
                    UserId = other.UserId,
                    HoTen = other.User?.HoTen ?? other.User?.UserName ?? "Ẩn danh",
                    Avatar = other.User?.Avatar,
                    GioGiacSinhHoat = other.GioGiacSinhHoat,
                    GioiTinhUuTien = other.GioiTinhUuTien,
                    CoNauAn = other.CoNauAn,
                    CoNuoiPet = other.CoNuoiPet,
                    KhongHutThuoc = other.KhongHutThuoc,
                    UaSachSe = other.UaSachSe,
                    NganSachToiDa = other.NganSachToiDa,
                    KhuVucMongMuon = other.KhuVucMongMuon,
                    DaCoPhong = other.DaCoPhong,
                    PhongTroId = other.PhongTroId,
                    DiaChiPhongHienTai = other.DiaChiPhongHienTai,
                    GiaChiaMoiNguoi = other.GiaChiaMoiNguoi,
                    ThoiGianDonVao = other.ThoiGianDonVao,
                    PhongTro = TomTatPhong(other.PhongTro),
                    MoTaThem = other.MoTaThem,
                    DangTimBan = other.DangTimBan,
                    NgayCapNhat = other.NgayCapNhat,
                    PhanTramPhuHop = phanTram,
                    UuTienBoTro = UuTienBoTro(cuaMinh, other),
                    MatchKhuVuc = cacTran.khuVuc,
                    MatchNganSach = cacTran.nganSach,
                    MatchGiaChia = cacTran.giaChia,
                    MatchThoiGianDonVao = cacTran.thoiGian,
                    MatchGioiTinh = cacTran.gioiTinh,
                    MatchGioGiac = cacTran.gioGiac,
                    MatchKhongHutThuoc = cacTran.hutThuoc,
                    MatchUaSachSe = cacTran.sachSe,
                    MatchNauAn = cacTran.nauAn,
                    MatchNuoiPet = cacTran.thuCung,
                };
            })
            .OrderBy(r => r.UuTienBoTro)
            .ThenByDescending(r => r.PhanTramPhuHop)
            .ThenByDescending(r => r.NgayCapNhat)
            .ToList();

            return ketQua;
        }

        private static (int phanTram, (bool khuVuc, bool nganSach, bool giaChia, bool thoiGian, bool gioiTinh, bool gioGiac, bool hutThuoc, bool sachSe, bool nauAn, bool thuCung) matched)
            ChamDiem(HoSoOGhep? cuaMinh, HoSoOGhep other)
        {
            var cacTran = (khuVuc: false, nganSach: false, giaChia: false, thoiGian: false,
                           gioiTinh: false, gioGiac: false, hutThuoc: false, sachSe: false, nauAn: false, thuCung: false);
            if (cuaMinh == null) return (50, cacTran);

            int phanTram = 0;

            // Khu vực: 20%
            var (khuCuaMinh, khuCuaHo) = (KhuVucCua(cuaMinh), KhuVucCua(other));
            if (CungKhuVuc(khuCuaMinh, khuCuaHo))
            {
                cacTran.khuVuc = true;
                phanTram += 20;
            }

            // Tiền: 20% (hoặc 15% nếu hai bên đều đã có phòng)
            if (cuaMinh.DaCoPhong != other.DaCoPhong)
            {
                var benCoPhong = cuaMinh.DaCoPhong ? cuaMinh : other;
                var benChuaPhong = cuaMinh.DaCoPhong ? other : cuaMinh;
                var giaChia = benCoPhong.GiaChiaMoiNguoi
                              ?? (benCoPhong.PhongTro != null ? benCoPhong.PhongTro.Gia / 2 : benCoPhong.NganSachToiDa);
                var nganSach = benChuaPhong.NganSachToiDa;

                if (giaChia <= nganSach)
                {
                    cacTran.nganSach = true;
                    cacTran.giaChia = true;
                    phanTram += 20;
                }
                else if (giaChia - nganSach <= 400000m)
                {
                    cacTran.nganSach = true;
                    phanTram += 12;
                }
            }
            else if (!cuaMinh.DaCoPhong && !other.DaCoPhong)
            {
                var lech = Math.Abs(cuaMinh.NganSachToiDa - other.NganSachToiDa);
                if (lech <= 500000m)
                {
                    cacTran.nganSach = true;
                    phanTram += 20;
                }
                else if (lech <= 1000000m)
                {
                    cacTran.nganSach = true;
                    phanTram += 12;
                }
            }
            else
            {
                var lech = Math.Abs((cuaMinh.GiaChiaMoiNguoi ?? 0) - (other.GiaChiaMoiNguoi ?? 0));
                if (lech <= 500000m)
                {
                    cacTran.giaChia = true;
                    phanTram += 15;
                }
            }

            // Giờ giấc, giới tính, thói quen sinh hoạt
            if (KhopThoiGianDonVao(cuaMinh.ThoiGianDonVao, other.ThoiGianDonVao))
            {
                cacTran.thoiGian = true;
                phanTram += 5;
            }
            if (KhopGioiTinh(cuaMinh.GioiTinhUuTien, other.GioiTinhUuTien))
            {
                cacTran.gioiTinh = true;
                phanTram += 15;
            }
            if (KhopGioGiac(cuaMinh.GioGiacSinhHoat, other.GioGiacSinhHoat))
            {
                cacTran.gioGiac = true;
                phanTram += 15;
            }
            if (cuaMinh.KhongHutThuoc == other.KhongHutThuoc)
            {
                cacTran.hutThuoc = true;
                phanTram += 10;
            }
            if (cuaMinh.UaSachSe == other.UaSachSe)
            {
                cacTran.sachSe = true;
                phanTram += 10;
            }
            if (cuaMinh.CoNauAn == other.CoNauAn)
            {
                cacTran.nauAn = true;
                phanTram += 5;
            }
            if (cuaMinh.CoNuoiPet == other.CoNuoiPet)
            {
                cacTran.thuCung = true;
                phanTram += 5;
            }

            return (Math.Min(100, phanTram), cacTran);
        }

        public static string? KhuVucCua(HoSoOGhep hoSo) => hoSo.DaCoPhong
            ? (hoSo.DiaChiPhongHienTai ?? hoSo.PhongTro?.DiaChi ?? hoSo.KhuVucMongMuon)
            : hoSo.KhuVucMongMuon;

        public static PhongTroSummaryDto? TomTatPhong(PhongTro? p)
        {
            if (p == null) return null;
            string? anh = null;
            if (!string.IsNullOrWhiteSpace(p.HinhAnh))
            {
                var parts = p.HinhAnh.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length > 0)
                {
                    anh = parts[0].StartsWith("images/") ? parts[0] : "images/" + parts[0];
                }
            }

            return new PhongTroSummaryDto
            {
                Id = p.Id,
                MoTa = p.MoTa,
                DiaChi = p.DiaChi,
                Gia = p.Gia,
                AnhDaiDien = anh,
            };
        }

        public static bool KhopGioiTinh(string? gt1, string? gt2)
        {
            if (string.IsNullOrWhiteSpace(gt1) || string.IsNullOrWhiteSpace(gt2)) return true;
            if (gt1.Trim().Equals("Không yêu cầu", StringComparison.OrdinalIgnoreCase) ||
                gt2.Trim().Equals("Không yêu cầu", StringComparison.OrdinalIgnoreCase)) return true;
            return gt1.Trim().Equals(gt2.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool KhopGioGiac(string? g1, string? g2)
        {
            if (string.IsNullOrWhiteSpace(g1) || string.IsNullOrWhiteSpace(g2)) return false;
            if (g1.Trim().Equals("Linh hoạt", StringComparison.OrdinalIgnoreCase) ||
                g2.Trim().Equals("Linh hoạt", StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(g1.Trim(), g2.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool CungKhuVuc(string? kv1, string? kv2)
        {
            if (string.IsNullOrWhiteSpace(kv1) || string.IsNullOrWhiteSpace(kv2)) return false;
            var s1 = kv1.Trim();
            var s2 = kv2.Trim();
            return s1.Contains(s2, StringComparison.OrdinalIgnoreCase) ||
                   s2.Contains(s1, StringComparison.OrdinalIgnoreCase);
        }

        public static bool KhopThoiGianDonVao(string? tg1, string? tg2)
        {
            if (string.IsNullOrWhiteSpace(tg1) || string.IsNullOrWhiteSpace(tg2)) return true;
            if (tg1.Trim().Equals("Linh hoạt", StringComparison.OrdinalIgnoreCase) ||
                tg2.Trim().Equals("Linh hoạt", StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(tg1.Trim(), tg2.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Khu vực, địa chỉ và ghi chú do người dùng tự viết tiếng Việt, nên bản dịch
        /// phải tra qua cache trước khi trả về cho cả web lẫn app dùng chung một hàm.
        /// </summary>
        public static async Task DichNoiDungAsync(NoiDungDichService dich, IEnumerable<GoiYOGhepDto> danhSach)
        {
            var cacBan = danhSach.ToList();
            var ham = await dich.TaoHamDichAsync(cacBan.SelectMany(h => new string?[]
            {
                h.KhuVucMongMuon, h.DiaChiPhongHienTai, h.MoTaThem, h.PhongTro?.MoTa, h.PhongTro?.DiaChi,
            }));

            foreach (var h in cacBan)
            {
                h.KhuVucMongMuon = ham(h.KhuVucMongMuon);
                h.DiaChiPhongHienTai = ham(h.DiaChiPhongHienTai);
                h.MoTaThem = ham(h.MoTaThem);
                if (h.PhongTro != null)
                {
                    h.PhongTro.MoTa = ham(h.PhongTro.MoTa);
                    h.PhongTro.DiaChi = ham(h.PhongTro.DiaChi);
                }
            }
        }
    }
}
