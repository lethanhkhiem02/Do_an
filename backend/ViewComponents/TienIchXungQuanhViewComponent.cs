using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Do_an_co_so.ViewComponents
{
    /// <summary>
    /// Ô "Tiện ích xung quanh" trong trang chi tiết phòng: chủ trọ hoặc admin thấy nút
    /// quét, người xem thường chỉ thấy danh sách đã lưu.
    /// </summary>
    public class TienIchXungQuanhViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;

        public TienIchXungQuanhViewComponent(ApplicationDbContext db, UserManager<AppUser> userManager, NoiDungDichService dich)
        {
            _db = db;
            _userManager = userManager;
            _dich = dich;
        }

        public async Task<IViewComponentResult> InvokeAsync(int phongTroId)
        {
            var tienIch = await _db.TienIchXungQuanh
                .AsNoTracking()
                .Where(t => t.PhongTroId == phongTroId)
                .OrderBy(t => t.Loai)
                .ThenBy(t => t.KhoangCachMet)
                .ToListAsync();

            // Tên tiện ích lấy từ Overpass nên là tiếng Việt; bảng đang AsNoTracking
            // nên sửa trực tiếp chỉ ảnh hưởng bản render, không ghi ngược vào DB.
            var hamDich = await _dich.TaoHamDichAsync(tienIch.Select(t => t.Ten));
            foreach (var t in tienIch) t.Ten = hamDich(t.Ten);

            var phong = await _db.PhongTro
                .AsNoTracking()
                .Where(p => p.Id == phongTroId)
                .Select(p => new { p.ChuTroId, p.Latitude, p.Longitude })
                .FirstOrDefaultAsync();

            var user = await _userManager.GetUserAsync(HttpContext.User);
            var roles = user == null ? new List<string>() : await _userManager.GetRolesAsync(user);
            var coTheQuet = user != null && (roles.Contains("Admin") || phong?.ChuTroId == user.Id);

            var coToaDo = HopLe(phong?.Latitude, phong?.Longitude);

            return View(new TienIchXungQuanhViewModel
            {
                PhongTroId = phongTroId,
                TienIch = tienIch,
                QuetNgay = tienIch.Count > 0 ? tienIch.Max(t => t.QuetNgay) : null,
                BanKinhMet = TienIchQuetService.BanKinhMacDinhMet,
                CoTheQuet = coTheQuet,
                ViDo = coToaDo ? phong?.Latitude : null,
                KinhDo = coToaDo ? phong?.Longitude : null,
            });
        }

        // Vài phòng đời đầu lưu tọa độ nhân 1e7 (108505988), Leaflet vẽ ra ngoài
        // bản đồ thế giới nên coi như chưa có tọa độ.
        private static bool HopLe(double? viDo, double? kinhDo) =>
            viDo is >= -90 and <= 90 && kinhDo is >= -180 and <= 180;
    }
}
