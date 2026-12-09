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
    /// Trang web MVC xử lý hàng đợi cảnh báo ảnh bất thường của Admin
    /// (ảnh trùng lặp dHash, ảnh mẫu trên mạng do AI Vision phát hiện, spam nhiều bài).
    /// </summary>
    [Authorize(Roles = "Admin")]
    public class CanhBaoController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public CanhBaoController(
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

        public async Task<IActionResult> Index(bool? daXuLy, string? loaiViPham)
        {
            var query = _db.CanhBaoBatThuongs
                .AsNoTracking()
                .Include(c => c.User)
                .Include(c => c.PhongTro)
                .AsQueryable();

            if (daXuLy.HasValue)
            {
                query = query.Where(c => c.DaXuLy == daXuLy.Value);
            }

            query = ImageModerationService.ApplyViolationFilter(query, loaiViPham);

            var danhSach = await query
                .OrderBy(c => c.DaXuLy)
                .ThenByDescending(c => c.NgayTao)
                .Select(c => new CanhBaoItemDto
                {
                    Id = c.Id,
                    UserId = c.UserId,
                    TenChuTro = c.User != null
                        ? (!string.IsNullOrEmpty(c.User.HoTen) ? c.User.HoTen : (c.User.UserName ?? c.User.Email))
                        : null,
                    EmailChuTro = c.User != null ? c.User.Email : null,
                    SoDienThoaiChuTro = c.User != null ? c.User.PhoneNumber : null,
                    TrangThaiKhoaChuTro = c.User != null && c.User.TrangThaiKhoa,
                    PhongTroId = c.PhongTroId,
                    TieuDePhongTro = c.PhongTro != null ? c.PhongTro.MoTa : null,
                    GiaPhongTro = c.PhongTro != null ? c.PhongTro.Gia : null,
                    DiaChiPhongTro = c.PhongTro != null ? c.PhongTro.DiaChi : null,
                    LoaiViPham = c.LoaiViPham,
                    MoTaChiTiet = c.MoTaChiTiet,
                    AnhBangChungUrl = c.AnhBangChungUrl,
                    DaXuLy = c.DaXuLy,
                    NgayTao = c.NgayTao
                })
                .ToListAsync();

            foreach (var c in danhSach)
            {
                c.AnhBangChungUrl = ImageModerationService.NormalizeEvidenceImagePath(c.AnhBangChungUrl);
            }

            // Nội dung lưu trong DB là tiếng Việt nên khi xem bản EN phải dịch lại.
            var dich = await _dich.TaoHamDichAsync(danhSach
                .SelectMany(c => new[] { c.MoTaChiTiet, c.TieuDePhongTro, c.DiaChiPhongTro }));
            foreach (var c in danhSach)
            {
                c.MoTaChiTiet = dich(c.MoTaChiTiet);
                c.TieuDePhongTro = dich(c.TieuDePhongTro);
                c.DiaChiPhongTro = dich(c.DiaChiPhongTro);
            }

            ViewData["DaXuLy"] = daXuLy;
            ViewData["LoaiViPham"] = loaiViPham;
            return View(danhSach);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> XuLy(int id, bool khoaTaiKhoan, bool? daXuLy, string? loaiViPham)
        {
            var canhBao = await _db.CanhBaoBatThuongs
                .Include(c => c.User)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (canhBao == null)
            {
                TempData["Loi"] = _localizer["WarningNotFound"].Value;
                return RedirectToAction(nameof(Index), new { daXuLy, loaiViPham });
            }

            canhBao.DaXuLy = true;

            if (khoaTaiKhoan && canhBao.User != null && !canhBao.User.TrangThaiKhoa)
            {
                canhBao.User.TrangThaiKhoa = true;
                await _userManager.UpdateAsync(canhBao.User);
            }

            await _db.SaveChangesAsync();
            TempData["ThanhCong"] = khoaTaiKhoan
                ? _localizer["LockAccount"].Value + " & " + _localizer["Handled"].Value
                : _localizer["Handled"].Value;
            return RedirectToAction(nameof(Index), new { daXuLy, loaiViPham });
        }
    }
}
