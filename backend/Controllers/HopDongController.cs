using Do_an_co_so.Api;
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
    /// Trang web Hợp đồng thuê phòng online: chủ trọ lập hợp đồng từ phòng đang cho
    /// thuê, hai bên ký ngay trên trình duyệt, có thể hủy khi còn chờ ký.
    /// </summary>
    [Authorize]
    public class HopDongController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public HopDongController(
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

        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var danhSach = await _db.HopDongs
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .Where(h => h.BenAId == user.Id || h.BenBId == user.Id)
                .OrderByDescending(h => h.NgayLap)
                .ToListAsync();

            var dto = danhSach.Select(h => HopDongApiController.ToDto(h, user.Id)).ToList();
            await DichAsync(dto);

            return View(dto);
        }

        public async Task<IActionResult> ChiTiet(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var hopDong = await _db.HopDongs
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .FirstOrDefaultAsync(h => h.Id == id);

            if (hopDong == null)
            {
                TempData["Loi"] = _localizer["Api_ContractNotFound"].Value;
                return RedirectToAction(nameof(Index));
            }
            if (hopDong.BenAId != user.Id && hopDong.BenBId != user.Id) return Forbid();

            var chiTiet = HopDongApiController.ToDto(hopDong, user.Id);
            await DichAsync(new List<HopDongDto> { chiTiet });

            return View(chiTiet);
        }

        // ------------------------------- CHỦ TRỌ LẬP HỢP ĐỒNG -------------------------------

        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> Tao(int? phongTroId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            if (phongTroId == null)
            {
                var phongCuaToi = await _db.PhongTro
                    .AsNoTracking()
                    .Where(p => p.ChuTroId == user.Id)
                    .OrderByDescending(p => p.Id)
                    .ToListAsync();

                var dich = await _dich.TaoHamDichAsync(phongCuaToi.SelectMany(p => new string?[] { p.DiaChi, p.MoTa }));
                ViewData["Dich"] = dich;
                return View("ChonPhong", phongCuaToi);
            }

            var phong = await _db.PhongTro
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == phongTroId.Value && p.ChuTroId == user.Id);

            if (phong == null)
            {
                TempData["Loi"] = _localizer["Api_YourRoomNotFound"].Value;
                return RedirectToAction(nameof(Index));
            }

            var khach = await TimKhachThueAsync(phong);
            if (khach == null)
            {
                TempData["Loi"] = _localizer["Api_ContractNoTenant"].Value;
                return RedirectToAction(nameof(Tao));
            }

            var hamDich = await _dich.TaoHamDichAsync(new[] { phong.DiaChi, phong.MoTa });
            var model = new BenThueDto
            {
                PhongTroId = phong.Id,
                TenPhong = hamDich(phong.MoTa),
                DiaChiPhong = hamDich(phong.DiaChi),
                GiaThue = phong.Gia,
                BenBId = khach.Id,
                TenBenB = TenCua(khach),
                NgaySinhBenB = khach.NgaySinh,
                TenBenA = TenCua(user),
                NgaySinhBenA = user.NgaySinh
            };

            return View(model);
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Tao(int phongTroId, int thoiHanThang, DateTime ngayBatDau)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa)
            {
                TempData["Loi"] = _localizer["Api_AccountLocked"].Value;
                return RedirectToAction(nameof(Index));
            }

            var phong = await _db.PhongTro
                .FirstOrDefaultAsync(p => p.Id == phongTroId && p.ChuTroId == user.Id);
            if (phong == null)
            {
                TempData["Loi"] = _localizer["Api_YourRoomNotFound"].Value;
                return RedirectToAction(nameof(Tao));
            }

            var khach = await TimKhachThueAsync(phong);
            if (khach == null)
            {
                TempData["Loi"] = _localizer["Api_ContractNoTenant"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }
            if (khach.Id == user.Id)
            {
                TempData["Loi"] = _localizer["Api_ContractSelfRent"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }

            if (thoiHanThang < 1 || thoiHanThang > 120)
            {
                TempData["Loi"] = _localizer["ContractTermRange"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }

            var conHieuLuc = await _db.HopDongs.AnyAsync(h =>
                h.PhongTroId == phong.Id &&
                h.BenBId == khach.Id &&
                h.TrangThai != HopDongTrangThai.DaHuy);
            if (conHieuLuc)
            {
                TempData["Loi"] = _localizer["Api_ContractExists"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }

            var hopDong = new HopDong
            {
                PhongTroId = phong.Id,
                BenAId = user.Id,
                TenBenA = TenCua(user),
                NgaySinhBenA = user.NgaySinh,
                BenBId = khach.Id,
                TenBenB = TenCua(khach),
                NgaySinhBenB = khach.NgaySinh,
                DiaChiPhong = phong.DiaChi,
                GiaThue = phong.Gia,
                ThoiHanThang = thoiHanThang,
                NgayBatDau = ngayBatDau.Date,
                TrangThai = HopDongTrangThai.ChoKy,
                KyBenALuc = DateTime.Now,
                NgayLap = DateTime.Now,
            };

            _db.HopDongs.Add(hopDong);
            await _db.SaveChangesAsync();

            TempData["ThanhCong"] = _localizer["ContractCreated"].Value;
            return RedirectToAction(nameof(ChiTiet), new { id = hopDong.Id });
        }

        // ------------------------------- HAI BÊN KÝ / HỦY -------------------------------

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Ky(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa)
            {
                TempData["Loi"] = _localizer["Api_AccountLocked"].Value;
                return RedirectToAction(nameof(Index));
            }

            var hopDong = await _db.HopDongs.FirstOrDefaultAsync(h => h.Id == id);
            if (hopDong == null) return RedirectIndex("Api_ContractNotFound");
            if (hopDong.VaiTroCua(user.Id) == "") return Forbid();
            if (hopDong.TrangThai != HopDongTrangThai.ChoKy) return RedirectIndex("Api_ContractNotPending");

            if (hopDong.VaiTroCua(user.Id) == "A") hopDong.KyBenALuc = DateTime.Now;
            else hopDong.KyBenBLuc = DateTime.Now;

            var duHaiChuKy = hopDong.KyBenALuc.HasValue && hopDong.KyBenBLuc.HasValue;
            if (duHaiChuKy) hopDong.TrangThai = HopDongTrangThai.DaKy;

            await _db.SaveChangesAsync();
            TempData["ThanhCong"] = _localizer[duHaiChuKy ? "ContractFullySigned" : "ContractSignedWaitOther"].Value;

            return RedirectToAction(nameof(ChiTiet), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Huy(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var hopDong = await _db.HopDongs.FirstOrDefaultAsync(h => h.Id == id);
            if (hopDong == null) return RedirectIndex("Api_ContractNotFound");
            if (hopDong.VaiTroCua(user.Id) == "") return Forbid();
            if (hopDong.TrangThai != HopDongTrangThai.ChoKy) return RedirectIndex("Api_ContractNotPending");

            hopDong.TrangThai = HopDongTrangThai.DaHuy;
            await _db.SaveChangesAsync();

            TempData["Loi"] = _localizer["Api_ContractCancelled"].Value;
            return RedirectToAction(nameof(Index));
        }

        // ================================ NỘI BỘ ================================

        private IActionResult RedirectIndex(string maThongDiep)
        {
            TempData["Loi"] = _localizer[maThongDiep].Value;
            return RedirectToAction(nameof(Index));
        }

        private static string TenCua(AppUser user) =>
            string.IsNullOrWhiteSpace(user.HoTen) ? (user.UserName ?? user.Email ?? "") : user.HoTen.Trim();

        // Địa chỉ và tên phòng lưu trong DB là tiếng Việt nên phải qua máy dịch khi xem EN.
        private async Task DichAsync(List<HopDongDto> danhSach)
        {
            var dich = await _dich.TaoHamDichAsync(danhSach
                .SelectMany(h => new string?[] { h.DiaChiPhong, h.TenPhong }));
            foreach (var h in danhSach)
            {
                h.DiaChiPhong = dich(h.DiaChiPhong);
                h.TenPhong = dich(h.TenPhong);
            }
        }

        // Khách thuê = người đang giữ cọc; nếu đã cho thuê thì lấy giao dịch hoàn thành gần nhất.
        private async Task<AppUser?> TimKhachThueAsync(PhongTro room)
        {
            if (!string.IsNullOrWhiteSpace(room.NguoiDatCocId))
            {
                var giuCho = await _userManager.FindByIdAsync(room.NguoiDatCocId);
                if (giuCho != null) return giuCho;
            }

            var giaoDich = await _db.HoaDons
                .AsNoTracking()
                .Where(h => h.PhongTroId == room.Id && h.TrangThai == "HoanThanh")
                .OrderByDescending(h => h.NgayGiaoDich)
                .FirstOrDefaultAsync();

            if (giaoDich?.NguoiThueId == null) return null;
            return await _userManager.FindByIdAsync(giaoDich.NguoiThueId);
        }
    }
}
