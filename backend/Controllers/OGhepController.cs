using Do_an_co_so.Api.Dtos;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Do_an_co_so.Controllers
{
    /// <summary>
    /// Trang tìm bạn ở ghép trên web: ai đang cần ghép, ai đã có phòng sẵn, kèm điểm
    /// tương thích tính theo hồ sơ của chính người xem.
    /// </summary>
    [Authorize]
    public class OGhepController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public OGhepController(
            ApplicationDbContext db,
            UserManager<AppUser> userManager,
            NoiDungDichService dich,
            IStringLocalizer<SharedResource> localizer)
        {
            _db = db;
            _userManager = userManager;
            _dich = dich;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index(string? loaiNhuCau, string? khuVuc, decimal? giaToiDa)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var cuaMinh = await _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .FirstOrDefaultAsync(h => h.UserId == user.Id);

            var query = _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.User)
                .Include(h => h.PhongTro)
                .Where(h => h.UserId != user.Id && h.DangTimBan);

            var loai = loaiNhuCau?.Trim().ToLowerInvariant();
            if (loai == "da_co_phong") query = query.Where(h => h.DaCoPhong);
            else if (loai == "chua_co_phong") query = query.Where(h => !h.DaCoPhong);

            if (!string.IsNullOrWhiteSpace(khuVuc))
            {
                var kv = khuVuc.Trim().ToLower();
                query = query.Where(h =>
                    h.KhuVucMongMuon.ToLower().Contains(kv) ||
                    (h.DiaChiPhongHienTai != null && h.DiaChiPhongHienTai.ToLower().Contains(kv)) ||
                    (h.PhongTro != null && h.PhongTro.DiaChi.ToLower().Contains(kv)));
            }

            if (giaToiDa.HasValue && giaToiDa.Value > 0)
            {
                var maxGia = giaToiDa.Value;
                query = query.Where(h =>
                    (h.DaCoPhong && ((h.GiaChiaMoiNguoi ?? h.NganSachToiDa) <= maxGia)) ||
                    (!h.DaCoPhong && h.NganSachToiDa <= maxGia));
            }

            var nguoiKhac = await query.ToListAsync();
            var danhSach = OGhepMatcher.GoiY(cuaMinh, nguoiKhac);
            await DichAsync(danhSach);

            return View(new OGhepWebViewModel
            {
                CuaMinh = cuaMinh == null ? null : ToDto(cuaMinh, user),
                GoiY = danhSach,
                LoaiNhuCau = loaiNhuCau,
                KhuVuc = khuVuc,
                GiaToiDa = giaToiDa,
            });
        }

        [HttpGet]
        public async Task<IActionResult> HoSo()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var cuaMinh = await _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .FirstOrDefaultAsync(h => h.UserId == user.Id);

            var phongCuaMinh = await _db.PhongTro
                .AsNoTracking()
                .Where(p => p.ChuTroId == user.Id)
                .OrderByDescending(p => p.Id)
                .ToListAsync();

            ViewBag.Dich = await _dich.TaoHamDichAsync(phongCuaMinh.Select(p => p.DiaChi));
            ViewBag.PhongCuaMinh = phongCuaMinh;
            return View(cuaMinh);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HoSo(HoSoOGhepRequest request)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa)
            {
                TempData["Loi"] = _localizer["Api_AccountLocked"].Value;
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(request.KhuVucMongMuon))
            {
                TempData["Loi"] = _localizer["RoommateAreaRequired"].Value;
                return RedirectToAction(nameof(HoSo));
            }

            int? phongHopLe = null;
            if (request.DaCoPhong && request.PhongTroId is int id && id > 0 &&
                await _db.PhongTro.AnyAsync(p => p.Id == id && p.ChuTroId == user.Id))
            {
                phongHopLe = id;
            }

            var hoSo = await _db.HoSoOGheps.FirstOrDefaultAsync(h => h.UserId == user.Id);
            if (hoSo == null)
            {
                hoSo = new HoSoOGhep { UserId = user.Id };
                _db.HoSoOGheps.Add(hoSo);
            }

            hoSo.GioGiacSinhHoat = request.GioGiacSinhHoat?.Trim() ?? "Linh hoạt";
            hoSo.GioiTinhUuTien = string.IsNullOrWhiteSpace(request.GioiTinhUuTien) ? "Không yêu cầu" : request.GioiTinhUuTien.Trim();
            hoSo.CoNauAn = request.CoNauAn;
            hoSo.CoNuoiPet = request.CoNuoiPet;
            hoSo.KhongHutThuoc = request.KhongHutThuoc;
            hoSo.UaSachSe = request.UaSachSe;
            hoSo.NganSachToiDa = request.NganSachToiDa;
            hoSo.KhuVucMongMuon = request.KhuVucMongMuon.Trim();
            hoSo.DaCoPhong = request.DaCoPhong;
            hoSo.PhongTroId = phongHopLe;
            hoSo.DiaChiPhongHienTai = request.DiaChiPhongHienTai?.Trim();
            hoSo.GiaChiaMoiNguoi = request.GiaChiaMoiNguoi;
            hoSo.ThoiGianDonVao = request.ThoiGianDonVao?.Trim();
            hoSo.MoTaThem = request.MoTaThem?.Trim();
            hoSo.DangTimBan = request.DangTimBan;
            hoSo.NgayCapNhat = DateTime.Now;

            await _db.SaveChangesAsync();

            TempData["ThanhCong"] = _localizer["RoommateProfileSaved"].Value;
            return RedirectToAction(nameof(Index));
        }

        // ================================ NỘI BỘ ================================

        private static HoSoOGhepDto ToDto(HoSoOGhep h, AppUser user) => new()
        {
            Id = h.Id,
            UserId = h.UserId,
            GioGiacSinhHoat = h.GioGiacSinhHoat,
            GioiTinhUuTien = h.GioiTinhUuTien,
            CoNauAn = h.CoNauAn,
            CoNuoiPet = h.CoNuoiPet,
            KhongHutThuoc = h.KhongHutThuoc,
            UaSachSe = h.UaSachSe,
            NganSachToiDa = h.NganSachToiDa,
            KhuVucMongMuon = h.KhuVucMongMuon,
            DaCoPhong = h.DaCoPhong,
            PhongTroId = h.PhongTroId,
            DiaChiPhongHienTai = h.DiaChiPhongHienTai,
            GiaChiaMoiNguoi = h.GiaChiaMoiNguoi,
            ThoiGianDonVao = h.ThoiGianDonVao,
            PhongTro = OGhepMatcher.TomTatPhong(h.PhongTro),
            MoTaThem = h.MoTaThem,
            DangTimBan = h.DangTimBan,
            NgayCapNhat = h.NgayCapNhat,
            HoTen = user.HoTen,
            Avatar = user.Avatar,
            PhoneNumber = user.PhoneNumber,
        };

        // Khu vực, địa chỉ và mô tả do người dùng tự viết bằng tiếng Việt.
        private async Task DichAsync(List<GoiYOGhepDto> danhSach)
        {
            var dich = await _dich.TaoHamDichAsync(danhSach.SelectMany(h => new string?[]
            {
                h.KhuVucMongMuon, h.DiaChiPhongHienTai, h.MoTaThem, h.PhongTro?.MoTa, h.PhongTro?.DiaChi,
            }));

            foreach (var h in danhSach)
            {
                h.KhuVucMongMuon = dich(h.KhuVucMongMuon);
                h.DiaChiPhongHienTai = dich(h.DiaChiPhongHienTai);
                h.MoTaThem = dich(h.MoTaThem);
                if (h.PhongTro != null)
                {
                    h.PhongTro.MoTa = dich(h.PhongTro.MoTa);
                    h.PhongTro.DiaChi = dich(h.PhongTro.DiaChi);
                }
            }
        }
    }
}
