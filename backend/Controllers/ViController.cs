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
    /// Trang Ví trên web: số dư, tiền đã trả khi thuê phòng và tiền chủ trọ nhận được.
    /// Số liệu lấy thẳng từ bảng Hóa đơn, giống api/thanhtoan/ví mà app đang dùng.
    /// </summary>
    [Authorize]
    public class ViController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly GiaiNganPhatCocService _giaiNgan;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public ViController(
            ApplicationDbContext db,
            UserManager<AppUser> userManager,
            GiaiNganPhatCocService giaiNgan,
            NoiDungDichService dich,
            IStringLocalizer<SharedResource> localizer)
        {
            _db = db;
            _userManager = userManager;
            _giaiNgan = giaiNgan;
            _dich = dich;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            // Trang ví của app cũng quét trước khi hiển thị: tiền phạt cọc quá hạn 7 ngày
            // phải được giải ngân thì số dư trên màn hình mới đúng.
            await _giaiNgan.QuetDenHanAsync();

            var daTra = await _db.HoaDons
                .AsNoTracking()
                .Include(h => h.PhongTro).ThenInclude(p => p!.ChuTro)
                .Where(h => h.NguoiThueId == user.Id)
                .ToListAsync();

            var daNhan = User.IsInRole("ChuTro")
                ? await _db.HoaDons
                    .AsNoTracking()
                    .Include(h => h.PhongTro).ThenInclude(p => p!.ChuTro)
                    .Where(h => h.PhongTro!.ChuTroId == user.Id && h.NguoiThueId != user.Id)
                    .ToListAsync()
                : new List<HoaDon>();

            // Chủ trọ nhận TienChuTroNhan, người thuê trả TongTien; hóa đơn phạt cọc ghi
            // tên người thuê là chủ trọ nên vẫn tính là tiền vào ví của họ.
            var cacHoaDon = daTra.Concat(daNhan)
                .GroupBy(h => h.Id)
                .Select(nhom => nhom.First())
                .OrderByDescending(h => h.NgayGiaoDich)
                .Take(50)
                .ToList();

            var dich = await _dich.TaoHamDichAsync(cacHoaDon
                .SelectMany(h => new string?[] { h.PhongTro?.MoTa, h.PhongTro?.DiaChi }));

            return View(new ViWebViewModel
            {
                SoDu = user.SoDu,
                LaChuTro = User.IsInRole("ChuTro"),
                GiaoDich = cacHoaDon.Select(h => new ViGiaoDich
                {
                    HoaDon = new InvoiceDto
                    {
                        Id = h.Id,
                        PhongTroId = h.PhongTroId,
                        TenPhong = dich(h.PhongTro?.MoTa),
                        DiaChiPhong = dich(h.PhongTro?.DiaChi),
                        ChuTro = h.PhongTro?.ChuTro?.HoTen ?? h.PhongTro?.ChuTro?.UserName,
                        TongTien = h.TongTien,
                        TienHoaHong = h.TienHoaHong,
                        TienChuTroNhan = h.TienChuTroNhan,
                        NgayGiaoDich = h.NgayGiaoDich,
                        LoaiHoaDon = h.LoaiHoaDon,
                        TrangThai = h.TrangThai,
                    },
                    LaThu = h.PhongTro?.ChuTroId == user.Id,
                }).ToList(),
            });
        }
    }
}
