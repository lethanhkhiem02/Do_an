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
    /// Trang web Quản lý lịch hẹn xem phòng: sinh viên đặt lịch sau khi đã đặt cọc
    /// giữ chỗ, chủ trọ nhận yêu cầu rồi xác nhận hoặc từ chối.
    /// </summary>
    [Authorize]
    public class LichXemPhongController : Controller
    {
        public const string ChoXacNhan = "ChoXacNhan";
        public const string DaXacNhan = "DaXacNhan";
        public const string DaTuChoi = "DaTuChoi";

        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly ThongBaoService _thongBao;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public LichXemPhongController(
            ApplicationDbContext db,
            UserManager<AppUser> userManager,
            ThongBaoService thongBao,
            NoiDungDichService dich,
            IStringLocalizer<SharedResource> localizer)
        {
            _db = db;
            _userManager = userManager;
            _thongBao = thongBao;
            _dich = dich;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var cuaSinhVien = await _db.LichXemPhongs
                .Include(l => l.PhongTro)
                .Include(l => l.ChuTro)
                .Where(l => l.NguoiDatId == user.Id)
                .OrderByDescending(l => l.NgayHen)
                .ToListAsync();

            var cuaChuTro = await _db.LichXemPhongs
                .Include(l => l.PhongTro)
                .Include(l => l.NguoiDat)
                .Where(l => l.ChuTroId == user.Id)
                .OrderByDescending(l => l.NgayHen)
                .ToListAsync();

            var dich = await _dich.TaoHamDichAsync(cuaSinhVien
                .Concat(cuaChuTro)
                .SelectMany(l => new string?[] { l.PhongTro?.DiaChi, l.PhongTro?.MoTa, l.GhiChu }));

            return View(new LichXemPhongWebViewModel
            {
                CuaSinhVien = cuaSinhVien,
                CuaChuTro = cuaChuTro,
                LaSinhVien = await _userManager.IsInRoleAsync(user, "SinhVien"),
                LaChuTro = await _userManager.IsInRoleAsync(user, "ChuTro"),
                Dich = dich
            });
        }

        // ------------------------------- SINH VIÊN ĐẶT LỊCH -------------------------------

        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> Tao(int? phongTroId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var cacPhongDaCoc = await _db.PhongTro
                .Where(p => p.NguoiDatCocId == user.Id)
                .OrderByDescending(p => p.Id)
                .ToListAsync();

            if (phongTroId.HasValue && !cacPhongDaCoc.Any(p => p.Id == phongTroId.Value))
            {
                TempData["Loi"] = _localizer["Api_ViewingNeedsDeposit"].Value;
                return RedirectToAction(nameof(Index));
            }

            var dich = await _dich.TaoHamDichAsync(cacPhongDaCoc.SelectMany(p => new string?[] { p.DiaChi, p.MoTa }));
            ViewBag.Dich = dich;
            ViewBag.PhongDuocChon = phongTroId ?? cacPhongDaCoc.FirstOrDefault()?.Id;
            return View(cacPhongDaCoc);
        }

        [Authorize(Roles = "SinhVien")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Tao(int phongTroId, DateTime ngayHen, string? ghiChu)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var phong = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == phongTroId);
            if (phong == null)
            {
                TempData["Loi"] = _localizer["Api_RoomNotFound"].Value;
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrEmpty(phong.ChuTroId) || phong.NguoiDatCocId != user.Id)
            {
                TempData["Loi"] = _localizer["Api_ViewingNeedsDeposit"].Value;
                return RedirectToAction(nameof(Index));
            }

            if (ngayHen <= DateTime.Now)
            {
                TempData["Loi"] = _localizer["Api_ViewingTimeMustBeFuture"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }

            var dangChoDuyet = await _db.LichXemPhongs.AnyAsync(l =>
                l.PhongTroId == phong.Id && l.NguoiDatId == user.Id && l.TrangThai == ChoXacNhan);
            if (dangChoDuyet)
            {
                TempData["Loi"] = _localizer["Api_ViewingAlreadyPending"].Value;
                return RedirectToAction(nameof(Tao), new { phongTroId });
            }

            var lich = new LichXemPhong
            {
                PhongTroId = phong.Id,
                NguoiDatId = user.Id,
                ChuTroId = phong.ChuTroId,
                NgayHen = ngayHen,
                GhiChu = string.IsNullOrWhiteSpace(ghiChu) ? null : ghiChu.Trim(),
                TrangThai = ChoXacNhan,
                NgayTao = DateTime.Now
            };

            _db.LichXemPhongs.Add(lich);
            await _db.SaveChangesAsync();
            await _thongBao.GhiAsync(lich.ChuTroId, ThongBao.LoaiDatLich, user.Id, lich.Id);

            TempData["ThanhCong"] = _localizer["AppointmentRequested"].Value;
            return RedirectToAction(nameof(Index));
        }

        // ------------------------------- CHỦ TRỌ TRẢ LỜI -------------------------------

        [Authorize(Roles = "ChuTro")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> XacNhan(int id) => await PhanHoi(id, DaXacNhan, ThongBao.LoaiXacNhanLich, "Api_AppointmentConfirmed");

        [Authorize(Roles = "ChuTro")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TuChoi(int id) => await PhanHoi(id, DaTuChoi, ThongBao.LoaiTuChoiLich, "Api_AppointmentDeclined");

        private async Task<IActionResult> PhanHoi(int id, string trangThaiMoi, string loaiThongBao, string maThongDiep)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa)
            {
                TempData["Loi"] = _localizer["Api_AccountLocked"].Value;
                return RedirectToAction(nameof(Index));
            }

            var lich = await _db.LichXemPhongs.FirstOrDefaultAsync(l => l.Id == id && l.ChuTroId == user.Id);
            if (lich == null)
            {
                TempData["Loi"] = _localizer["Api_AppointmentNotFound"].Value;
                return RedirectToAction(nameof(Index));
            }

            if (lich.TrangThai != ChoXacNhan)
            {
                TempData["Loi"] = _localizer["Api_AppointmentNotPending"].Value;
                return RedirectToAction(nameof(Index));
            }

            lich.TrangThai = trangThaiMoi;
            lich.NgayPhanHoi = DateTime.Now;
            await _db.SaveChangesAsync();
            await _thongBao.GhiAsync(lich.NguoiDatId, loaiThongBao, user.Id, lich.Id);

            TempData["ThanhCong"] = _localizer[maThongDiep].Value;
            return RedirectToAction(nameof(Index));
        }
    }
}
