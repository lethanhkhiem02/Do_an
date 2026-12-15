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
    /// Hộp thư thông báo trên web. Câu chữ dựng từ mã sự kiện nên người xem tiếng Anh
    /// luôn nhận bản tiếng Anh, kể cả khi người gây ra sự kiện dùng tiếng Việt.
    /// </summary>
    [Authorize]
    public class ThongBaoController : Controller
    {
        private const int SoLuongTienCua = 50;

        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public ThongBaoController(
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

            var danhSach = await _db.ThongBaos
                .Where(t => t.NguoiNhanId == user.Id)
                .OrderByDescending(t => t.NgayTao)
                .Take(SoLuongTienCua)
                .ToListAsync();

            var lichIds = danhSach.Where(t => t.MaLichXemPhong != null)
                                  .Select(t => t.MaLichXemPhong!.Value).Distinct().ToList();
            var lichs = lichIds.Count == 0
                ? new Dictionary<int, LichXemPhong>()
                : await _db.LichXemPhongs
                    .Include(l => l.PhongTro)
                    .Where(l => lichIds.Contains(l.Id))
                    .ToDictionaryAsync(l => l.Id);

            var tenIds = danhSach.Where(t => t.TacNhanId != null).Select(t => t.TacNhanId!).Distinct().ToList();
            var tenTacNhan = tenIds.Count == 0
                ? new Dictionary<string, string>()
                : await _db.Users
                    .Where(u => tenIds.Contains(u.Id!))
                    .ToDictionaryAsync(u => u.Id!, u => u.HoTen ?? u.UserName ?? "");

            var dichDiaChi = await _dich.TaoHamDichAsync(lichs.Values.Select(l => l.PhongTro?.DiaChi));

            // Thông báo "bài đăng còn slot" phải nêu được địa chỉ bài đang theo dõi.
            var maPhongTheoDoi = danhSach.Where(t => t.MaPhongTro != null)
                                         .Select(t => t.MaPhongTro!.Value).Distinct().ToList();
            var diaChiPhongTheoDoi = maPhongTheoDoi.Count == 0
                ? new Dictionary<int, string>()
                : await _db.PhongTro
                    .Where(p => maPhongTheoDoi.Contains(p.Id))
                    .ToDictionaryAsync(p => p.Id, p => p.DiaChi ?? "");
            var dichPhongTheoDoi = await _dich.TaoHamDichAsync(diaChiPhongTheoDoi.Values);

            var mocThoiGian = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en"
                ? "MMM d, yyyy 'at' h:mm tt"
                : "HH:mm dd/MM/yyyy";

            var danhSachHienThi = danhSach.Select(t =>
            {
                var lich = t.MaLichXemPhong != null && lichs.TryGetValue(t.MaLichXemPhong.Value, out var tim) ? tim : null;
                var ten = t.TacNhanId != null && tenTacNhan.TryGetValue(t.TacNhanId, out var gia) ? gia : "";
                var diaChiCuaTin = t.MaPhongTro != null && diaChiPhongTheoDoi.TryGetValue(t.MaPhongTro.Value, out var diaChiCuThe)
                    ? dichPhongTheoDoi(diaChiCuThe)
                    : null;

                return new ThongBaoDto
                {
                    Id = t.Id,
                    Loai = t.Loai,
                    TieuDe = TieuDe(t.Loai),
                    NoiDung = NoiDung(t.Loai, ten, lich == null ? null : dichDiaChi(lich.PhongTro?.DiaChi), lich?.NgayHen, mocThoiGian, diaChiCuaTin),
                    MaLichXemPhong = t.MaLichXemPhong,
                    PhongTroId = lich?.PhongTroId ?? t.MaPhongTro,
                    NgayHen = lich?.NgayHen,
                    TrangThaiLich = lich?.TrangThai,
                    DaDoc = t.DaDoc,
                    NgayTao = t.NgayTao
                };
            }).ToList();

            ViewData["SoChuaDoc"] = danhSachHienThi.Count(t => !t.DaDoc);
            return View(danhSachHienThi);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DaDoc(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var thongBao = await _db.ThongBaos.FirstOrDefaultAsync(t => t.Id == id && t.NguoiNhanId == user.Id);
            if (thongBao == null)
            {
                TempData["Loi"] = _localizer["Api_NotificationNotFound"].Value;
            }
            else
            {
                thongBao.DaDoc = true;
                await _db.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DocTatCa()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            await _db.ThongBaos
                .Where(t => t.NguoiNhanId == user.Id && !t.DaDoc)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.DaDoc, true));

            return RedirectToAction(nameof(Index));
        }

        // ================================ HIỂN THỊ THEO NGÔN NGỮ ================================

        private string TieuDe(string loai) => loai switch
        {
            ThongBao.LoaiDatLich => _localizer["Noti_ViewingRequested"],
            ThongBao.LoaiXacNhanLich => _localizer["Noti_ViewingConfirmed"],
            ThongBao.LoaiTuChoiLich => _localizer["Noti_ViewingDeclined"],
            ThongBao.LoaiPhongConSlot => _localizer["Noti_RoomSlotFreed"],
            _ => _localizer["Noti_Generic"]
        };

        private string? NoiDung(string loai, string tenTacNhan, string? diaChiPhong, DateTime? ngayHen, string dinhDangThoiGian,
            string? diaChiPhongTheoDoi = null)
        {
            var laLoaiLichHen = loai is ThongBao.LoaiDatLich or ThongBao.LoaiXacNhanLich or ThongBao.LoaiTuChoiLich;
            if (laLoaiLichHen && (string.IsNullOrEmpty(diaChiPhong) || ngayHen == null)) return null;

            var gioHen = ngayHen?.ToString(dinhDangThoiGian);

            return loai switch
            {
                ThongBao.LoaiDatLich => _localizer["Noti_ViewingRequestedBody", tenTacNhan, diaChiPhong, gioHen],
                ThongBao.LoaiXacNhanLich => _localizer["Noti_ViewingConfirmedBody", tenTacNhan, diaChiPhong, gioHen],
                ThongBao.LoaiTuChoiLich => _localizer["Noti_ViewingDeclinedBody", tenTacNhan, diaChiPhong, gioHen],
                ThongBao.LoaiPhongConSlot => string.IsNullOrEmpty(diaChiPhongTheoDoi)
                    ? null
                    : _localizer["Noti_RoomSlotFreedBody", diaChiPhongTheoDoi],
                _ => null
            };
        }
    }
}
