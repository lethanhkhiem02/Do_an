using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Do_an_co_so.ViewComponents
{
    /// <summary>
    /// Badge số thông báo chưa đọc trên thanh menu web, dùng chung cho mọi trang.
    /// </summary>
    public class ThongBaoChuaDocViewComponent : ViewComponent
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;

        public ThongBaoChuaDocViewComponent(ApplicationDbContext db, UserManager<AppUser> userManager)
        {
            _db = db;
            _userManager = userManager;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var user = await _userManager.GetUserAsync(HttpContext.User);
            if (user == null) return View(0);

            var soChuaDoc = await _db.ThongBaos.CountAsync(t => t.NguoiNhanId == user.Id && !t.DaDoc);
            return View(soChuaDoc);
        }
    }
}
