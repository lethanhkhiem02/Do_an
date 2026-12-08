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
    /// Quét tiện ích xung quanh một phòng từ trang web. Server gọi Overpass rồi lưu
    /// snapshot, giống hệt endpoint api/phong-tro/{id}/tien-ich/quet mà app dùng.
    /// </summary>
    [Authorize(Roles = "ChuTro,Admin")]
    public class TienIchController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly TienIchQuetService _quet;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public TienIchController(
            ApplicationDbContext db,
            UserManager<AppUser> userManager,
            TienIchQuetService quet,
            IStringLocalizer<SharedResource> localizer)
        {
            _db = db;
            _userManager = userManager;
            _quet = quet;
            _localizer = localizer;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Quet(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var phong = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == id);
            if (phong == null)
            {
                TempData["Error"] = _localizer["Api_RoomNotFound"].Value;
                return RedirectToAction("Details", "PhongTro", new { id });
            }

            var roles = await _userManager.GetRolesAsync(user);
            if (phong.ChuTroId != user.Id && !roles.Contains("Admin")) return Forbid();

            if (phong.Latitude == null || phong.Longitude == null)
            {
                TempData["Error"] = _localizer["Api_RoomHasNoLocation"].Value;
                return RedirectToAction("Details", "PhongTro", new { id });
            }

            var ketQua = await _quet.QuetAsync(phong.Latitude.Value, phong.Longitude.Value,
                TienIchQuetService.BanKinhMacDinhMet);

            // Overpass gián đoạn thì giữ dữ liệu cũ, không xóa sạch tiện ích đã quét.
            if (ketQua.Count == 0)
            {
                TempData["Error"] = _localizer["Api_AmenityScanFailed"].Value;
                return RedirectToAction("Details", "PhongTro", new { id });
            }

            _db.TienIchXungQuanh.RemoveRange(_db.TienIchXungQuanh.Where(t => t.PhongTroId == id));
            foreach (var tienIch in ketQua)
            {
                tienIch.PhongTroId = id;
                _db.TienIchXungQuanh.Add(tienIch);
            }
            await _db.SaveChangesAsync();

            TempData["Success"] = _localizer["AmenityScanDone", ketQua.Count].Value;
            return RedirectToAction("Details", "PhongTro", new { id });
        }
    }
}
