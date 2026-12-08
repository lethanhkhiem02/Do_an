using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using System.Linq;
using System.Threading.Tasks;

namespace Do_an_co_so.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly Services.NoiDungDichService _dich;
        private readonly GiaiNganPhatCocService _phatCoc;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public AdminController(UserManager<AppUser> userManager, ApplicationDbContext context,
            Services.NoiDungDichService dich, GiaiNganPhatCocService phatCoc, IStringLocalizer<SharedResource> localizer)
        {
            _userManager = userManager;
            _context = context;
            _dich = dich;
            _phatCoc = phatCoc;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index()
        {
            var currentUserId = _userManager.GetUserId(User);
            // Kéo danh sách User, ưu tiên những người đang "Chờ duyệt" lên đầu bảng
            var users = await _userManager.Users
                .Where(u => u.Id != currentUserId)
                .OrderByDescending(u => u.TrangThaiXacThuc == "Chờ duyệt")
                .ToListAsync();
            return View(users);
        }

        [HttpPost]
        public async Task<IActionResult> ToggleLockUser(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound("Không tìm thấy người dùng");

            user.TrangThaiKhoa = !user.TrangThaiKhoa;
            await _userManager.UpdateAsync(user);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteUser(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound("Không tìm thấy người dùng");

            // 1. Dọn dẹp Đánh giá
            var userReviews = await _context.DanhGias.Where(d => d.UserId == id).ToListAsync();
            _context.DanhGias.RemoveRange(userReviews);

            // 2. Dọn dẹp Tin nhắn
            var userMessages = await _context.Messages.Where(m => m.SenderId == id || m.ReceiverId == id).ToListAsync();
            _context.Messages.RemoveRange(userMessages);

            // 3. Dọn dẹp Hóa đơn
            var userInvoices = await _context.HoaDons.Where(h => h.NguoiThueId == id).ToListAsync();
            _context.HoaDons.RemoveRange(userInvoices);

            // 4. Nếu là chủ trọ: Dọn dẹp Phòng và các báo cáo liên quan đến phòng đó
            var userRooms = await _context.PhongTro.Where(p => p.ChuTroId == id).ToListAsync();
            foreach (var room in userRooms)
            {
                var roomReviews = await _context.DanhGias.Where(d => d.PhongTroId == room.Id).ToListAsync();
                _context.DanhGias.RemoveRange(roomReviews);

                var roomInvoices = await _context.HoaDons.Where(h => h.PhongTroId == room.Id).ToListAsync();
                _context.HoaDons.RemoveRange(roomInvoices);

                var roomReports = await _context.BaoCaos.Where(b => b.PhongTroId == room.Id).ToListAsync();
                _context.BaoCaos.RemoveRange(roomReports);
            }
            _context.PhongTro.RemoveRange(userRooms);

            // 5. Dọn dẹp các đơn báo cáo do người này GỬI
            var userReportsSent = await _context.BaoCaos.Where(b => b.NguoiBaoCaoId == id).ToListAsync();
            _context.BaoCaos.RemoveRange(userReportsSent);

            // 6. Dọn dẹp các đơn báo cáo mà người này BỊ TỐ CÁO
            var userReportsReceived = await _context.BaoCaos.Where(b => b.NguoiBiBaoCaoId == id).ToListAsync();
            _context.BaoCaos.RemoveRange(userReportsReceived);

            await _context.SaveChangesAsync();
            await _userManager.DeleteAsync(user);

            return RedirectToAction("Index");
        }

        public async Task<IActionResult> QuanLyBaoCao()
        {
            await _phatCoc.QuetDenHanAsync();

            var danhSachBaoCao = await _context.BaoCaos
                .Include(b => b.NguoiBaoCao)
                .Include(b => b.NguoiBiBaoCao)
                .Include(b => b.PhongTro)
                    .ThenInclude(p => p.ChuTro)
                .OrderByDescending(b => b.NgayBaoCao)
                .ToListAsync();

            // Nối phiếu phạt hủy cọc mới nhất vào từng báo cáo theo (phòng, người báo cáo)
            // để biết đơn nào còn hoàn cọc được.
            var phatCoc = await _context.HoaDons
                .AsNoTracking()
                .Where(h => h.LoaiHoaDon == "PhatCoc")
                .ToListAsync();

            ViewBag.PhatCoc = phatCoc
                .GroupBy(h => $"{h.PhongTroId}|{h.NguoiThueId}")
                .ToDictionary(g => g.Key, g => g.OrderByDescending(h => h.NgayGiaoDich).First());

            var dich = await _dich.TaoHamDichAsync(danhSachBaoCao
                .SelectMany(b => new string?[] { b.LyDo, b.ChiTiet, b.PhongTro?.DiaChi }));
            ViewBag.Dich = dich;

            return View(danhSachBaoCao);
        }

        [HttpPost]
        public async Task<IActionResult> XacNhanDaXuLy(int id)
        {
            var report = await _context.BaoCaos.FindAsync(id);
            if (report != null)
            {
                report.DaXuLy = true;
                await _context.SaveChangesAsync();
                TempData["ThanhCong"] = _localizer["Api_ReportResolved"].Value;
            }
            return RedirectToAction("QuanLyBaoCao");
        }

        // Tố cáo "phòng không giống tin đăng" là đúng: trả phần tiền phạt hủy cọc về ví người báo cáo.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HoanCocNguoiBaoCao(int id)
        {
            var report = await _context.BaoCaos.FirstOrDefaultAsync(b => b.Id == id);
            if (report == null)
            {
                TempData["Loi"] = _localizer["Api_ReportNotFound"].Value;
                return RedirectToAction("QuanLyBaoCao");
            }
            if (report.PhongTroId == null)
            {
                TempData["Loi"] = _localizer["Api_ReportHasNoRoom"].Value;
                return RedirectToAction("QuanLyBaoCao");
            }

            var phatCoc = await _context.HoaDons
                .Where(h => h.LoaiHoaDon == "PhatCoc"
                    && h.PhongTroId == report.PhongTroId
                    && h.NguoiThueId == report.NguoiBaoCaoId)
                .OrderByDescending(h => h.NgayGiaoDich)
                .FirstOrDefaultAsync();

            if (phatCoc == null)
            {
                TempData["Loi"] = _localizer["Api_NoDepositPenalty"].Value;
                return RedirectToAction("QuanLyBaoCao");
            }

            var (thanhCong, trangThai) = await _phatCoc.HoanVeNguoiBaoCaoAsync(phatCoc.Id, report.NguoiBaoCaoId);
            if (!thanhCong)
            {
                TempData["Loi"] = _localizer["Api_PenaltyAlreadySettled", trangThai ?? ""].Value;
                return RedirectToAction("QuanLyBaoCao");
            }

            report.DaXuLy = true;
            await _context.SaveChangesAsync();
            TempData["ThanhCong"] = _localizer["Api_PenaltyRefunded", phatCoc.TienChuTroNhan.ToString("N0")].Value;

            return RedirectToAction("QuanLyBaoCao");
        }

        // =========================================================
        // 🔥 PHẦN 2: ACTION XỬ LÝ PHÊ DUYỆT CCCD (eKYC)
        // =========================================================
        [HttpPost]
        public async Task<IActionResult> DuyetCCCD(string id, string hanhDong)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound("Không tìm thấy người dùng");

            if (hanhDong == "Duyet")
            {
                user.TrangThaiXacThuc = "Đã duyệt";

                // Mẹo nhỏ: Auto cộng điểm ưu tiên cho phòng trọ của user này
                var phongTros = await _context.PhongTro.Where(p => p.ChuTroId == user.Id).ToListAsync();
                foreach (var phong in phongTros)
                {
                    phong.IsVip = true; // Cho tin đăng lên VIP miễn phí như phần thưởng xác thực
                }
                await _context.SaveChangesAsync();
            }
            else if (hanhDong == "TuChoi")
            {
                user.TrangThaiXacThuc = "Chưa xác thực";
                // Xóa ảnh để user up lại
                user.CCCDTruoc = null;
                user.CCCDSau = null;
                user.SoCCCDQuetDuoc = null;
            }

            await _userManager.UpdateAsync(user);
            return RedirectToAction("Index");
        }
    }
}