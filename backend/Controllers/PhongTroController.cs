using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Do_an_co_so.Controllers
{
    [Authorize]
    public class PhongTroController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly UserManager<AppUser> _userManager;
        private readonly ImageModerationService _imageModeration;
        private readonly IStringLocalizer<SharedResource> _localizer;
        private readonly NoiDungDichService _dich;
        private readonly TheoDoiPhongTroService _theoDoi;
        private readonly TimViTriService _timViTri;

        private const string VNP_TMNCODE = Services.VnPayOptions.TmnCode;
        private const string VNP_HASHSECRET = Services.VnPayOptions.HashSecret;
        private const string VNP_URL = Services.VnPayOptions.Url;

        public PhongTroController(ApplicationDbContext context, IWebHostEnvironment webHostEnvironment, UserManager<AppUser> userManager, ImageModerationService imageModeration, IStringLocalizer<SharedResource> localizer, NoiDungDichService dich, TheoDoiPhongTroService theoDoi, TimViTriService timViTri)
        {
            _context = context;
            _webHostEnvironment = webHostEnvironment;
            _userManager = userManager;
            _imageModeration = imageModeration;
            _localizer = localizer;
            _dich = dich;
            _theoDoi = theoDoi;
            _timViTri = timViTri;
        }

        [Authorize(Roles = "ChuTro")]
        public IActionResult Create() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> Create(PhongTro phongTro, int? soNgayDangBai, int? soNgayGiuPhong)
        {
            if (ModelState.IsValid)
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null) return Challenge();
                if (user.TrangThaiKhoa)
                {
                    return Content(_localizer["Api_LockedPostRoom"].Value);
                }

                phongTro.ChuTroId = user.Id;

                phongTro.SucChua = phongTro.SucChua is >= 1 and <= 4 ? phongTro.SucChua : 1;
                phongTro.SoNguoiDangO = 0;

                phongTro.NgayHetHan = DateTime.Now.AddDays(soNgayDangBai ?? 30);
                phongTro.SoNgayGiuPhong = soNgayGiuPhong ?? 7;

                if (phongTro.IsVip)
                {
                    if (user.SoDu < 50000)
                    {
                        ModelState.AddModelError(string.Empty, "❌ Ví không đủ 50.000đ để đăng tin VIP.");
                        return View(phongTro);
                    }
                }

                ModerationCheckResult? modResult = null;
                if (phongTro.ImageUploads != null && phongTro.ImageUploads.Count > 0)
                {
                    string webRoot = _webHostEnvironment.WebRootPath ?? Path.Combine(_webHostEnvironment.ContentRootPath, "wwwroot");
                    string uploadsFolder = Path.Combine(webRoot, "images");
                    modResult = await _imageModeration.ProcessAndModerateImagesAsync(phongTro.ImageUploads, user.Id, null, uploadsFolder);
                    if (!modResult.IsSuccess)
                    {
                        ModelState.AddModelError(string.Empty, modResult.ErrorMessage ?? "Ảnh tải lên không hợp lệ hoặc bị trùng lặp.");
                        return View(phongTro);
                    }

                    if (modResult.ProcessedFileNames.Count > 0)
                    {
                        phongTro.HinhAnh = string.Join(",", modResult.ProcessedFileNames);
                        phongTro.ImageHash = string.Join(",", modResult.ProcessedHashes);
                    }
                }

                if (phongTro.IsVip)
                {
                    user.SoDu -= 50000;
                    await _userManager.UpdateAsync(user);
                }

                _context.Add(phongTro);
                await _context.SaveChangesAsync();

                await _imageModeration.AttachRoomToWarningsAsync(modResult, phongTro.Id);

                return RedirectToAction("Index", "Home");
            }
            return View(phongTro);
        }

        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> Edit(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();
            if (user.TrangThaiKhoa)
            {
                return Content(_localizer["Api_LockedPostRoom"].Value);
            }

            var phongTro = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (phongTro == null) return NotFound();

            if (phongTro.SucChua < 1) phongTro.SucChua = 1;
            return View(phongTro);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> Edit(int id, PhongTro model, int? soNgayGiuPhong)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();
            if (user.TrangThaiKhoa)
            {
                return Content(_localizer["Api_LockedPostRoom"].Value);
            }

            var existing = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (existing == null) return NotFound();

            bool dangGiuCoc = PhongSlot.LaDangGiuCoc(existing);
            int maxNguoi = dangGiuCoc ? Math.Max(0, model.SucChua - 1) : model.SucChua;
            if (model.SoNguoiDangO < 0 || model.SoNguoiDangO > model.SucChua)
            {
                ModelState.AddModelError(nameof(model.SoNguoiDangO),
                    _localizer["Api_OccupantsOutOfRange", model.SucChua].Value);
            }
            else if (dangGiuCoc && model.SoNguoiDangO > maxNguoi)
            {
                ModelState.AddModelError(nameof(model.SoNguoiDangO),
                    _localizer["Api_OccupantsExceedWithActiveDeposit", maxNguoi].Value);
            }

            if (!ModelState.IsValid)
            {
                model.Id = existing.Id;
                model.HinhAnh = existing.HinhAnh;
                model.NguoiDatCocId = existing.NguoiDatCocId;
                model.HanDatCoc = existing.HanDatCoc;
                model.SoNgayGiuPhong = soNgayGiuPhong ?? existing.SoNgayGiuPhong ?? 7;
                return View(model);
            }

            bool conSlotTruoc = PhongSlot.ConSlot(existing);

            existing.MoTa = model.MoTa;
            existing.Gia = model.Gia;
            existing.GiaDien = model.GiaDien;
            existing.GiaNuoc = model.GiaNuoc;
            existing.DiaChi = model.DiaChi;
            existing.Latitude = model.Latitude;
            existing.Longitude = model.Longitude;
            existing.ChieuDai = model.ChieuDai;
            existing.ChieuRong = model.ChieuRong;
            existing.CoNhaVeSinh = model.CoNhaVeSinh;
            existing.CoBanCong = model.CoBanCong;
            existing.LoaiHinh = model.LoaiHinh;
            existing.SucChua = model.SucChua;
            existing.SoNguoiDangO = model.SoNguoiDangO;
            existing.SoNgayGiuPhong = soNgayGiuPhong ?? existing.SoNgayGiuPhong ?? 7;

            ModerationCheckResult? modResult = null;
            if (model.ImageUploads != null && model.ImageUploads.Count > 0)
            {
                string webRoot = _webHostEnvironment.WebRootPath ?? Path.Combine(_webHostEnvironment.ContentRootPath, "wwwroot");
                string uploadsFolder = Path.Combine(webRoot, "images");
                modResult = await _imageModeration.ProcessAndModerateImagesAsync(model.ImageUploads, user.Id, existing.Id, uploadsFolder);
                if (!modResult.IsSuccess)
                {
                    ModelState.AddModelError(string.Empty, modResult.ErrorMessage ?? "Ảnh tải lên không hợp lệ hoặc bị trùng lặp.");
                    model.Id = existing.Id;
                    model.HinhAnh = existing.HinhAnh;
                    model.NguoiDatCocId = existing.NguoiDatCocId;
                    model.HanDatCoc = existing.HanDatCoc;
                    model.SoNgayGiuPhong = soNgayGiuPhong ?? existing.SoNgayGiuPhong ?? 7;
                    return View(model);
                }

                if (modResult.ProcessedFileNames.Count > 0)
                {
                    existing.HinhAnh = string.Join(",", modResult.ProcessedFileNames);
                    existing.ImageHash = string.Join(",", modResult.ProcessedHashes);
                }
            }

            existing.DaChoThue = existing.SoNguoiDangO >= existing.SucChua;
            await _context.SaveChangesAsync();

            if (modResult != null)
            {
                await _imageModeration.AttachRoomToWarningsAsync(modResult, existing.Id);
            }

            if (!conSlotTruoc && PhongSlot.ConSlot(existing))
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(existing, user.Id);
            }

            TempData["Success"] = _localizer["RoomUpdatedSuccess"].Value;
            return RedirectToAction("QuanLyPhong");
        }

        // Nút "Tìm trên bản đồ" của form đăng phòng. Web không được tự gọi Nominatim từ
        // trình duyệt nữa: máy chủ công cộng đó chặn request của browser (đo chiều 20/12
        // trả HTTP 629 kèm HTML), fetch cũ nuốt lỗi nên người dùng chỉ thấy "không ra gì".
        // TimViTriService đã có sẵn cho app: đúng User-Agent, cache DiaChiToaDos, xếp hàng
        // 1 request/giây. Controller MVC chỉ việc gọi service.
        [Authorize(Roles = "ChuTro")]
        [HttpGet]
        public async Task<IActionResult> Geocode([FromQuery] string? diaChi)
        {
            if (string.IsNullOrWhiteSpace(diaChi) || diaChi.Trim().Length < 5)
                return BadRequest(new { error = _localizer["Api_AddressTooShort"].Value });

            var diem = await _timViTri.TimAsync(diaChi);
            if (diem == null)
                return NotFound(new { error = _localizer["Api_AddressNotFound"].Value });

            // Tên khu vực Nominatim trả về là tiếng Việt nên phải dịch như mọi chuỗi
            // khác sinh ra từ server, bật English vẫn ra chữ Anh.
            var dich = await _dich.TaoHamDichAsync(new[] { diem.TenKhuVuc });
            return Ok(new
            {
                latitude = diem.Latitude,
                longitude = diem.Longitude,
                chinhXac = diem.ChinhXac,
                tenKhuVuc = dich(diem.TenKhuVuc)
            });
        }

        [AllowAnonymous]
        public async Task<IActionResult> Details(int? id)
        {
            bool canReview = false; // 🔥 BIẾN KIỂM TRA QUYỀN ĐÁNH GIÁ

            if (User.Identity.IsAuthenticated)
            {
                var currentUser = await _userManager.GetUserAsync(User);
                if (currentUser != null && currentUser.TrangThaiKhoa)
                {
                    return Content(_localizer["Api_LockedViewRoom"].Value);
                }

                // 🔥 LOGIC KIỂM TRA: User phải có hóa đơn THUÊ PHÒNG và đã HOÀN THÀNH
                if (currentUser != null)
                {
                    canReview = await _context.HoaDons.AnyAsync(h =>
                        h.PhongTroId == id &&
                        h.NguoiThueId == currentUser.Id &&
                        h.LoaiHoaDon == "ThuePhong" &&
                        h.TrangThai == "HoanThanh");
                }
            }

            if (id == null) return NotFound();
            var phongTro = await _context.PhongTro.Include(p => p.ChuTro).FirstOrDefaultAsync(m => m.Id == id);
            if (phongTro == null) return NotFound();

            if (!string.IsNullOrEmpty(phongTro.NguoiDatCocId) && phongTro.HanDatCoc.HasValue && phongTro.HanDatCoc.Value < DateTime.Now)
            {
                bool conSlotTruoc = PhongSlot.ConSlot(phongTro);
                var nguoiDaCoc = phongTro.NguoiDatCocId;
                phongTro.NguoiDatCocId = null;
                phongTro.TienCoc = null;
                phongTro.HanDatCoc = null;
                await _context.SaveChangesAsync();

                // Cọc hết hạn nghĩa là slot vừa trống: báo cho người đang theo dõi bài này.
                if (!conSlotTruoc)
                {
                    await _theoDoi.BaoCoiKhiCoSlotAsync(phongTro, nguoiDaCoc);
                }
            }

            var currentUserForFollow = await _userManager.GetUserAsync(User);
            ViewBag.DaTheoDoi = await _theoDoi.DaTheoDoiAsync(phongTro.Id, currentUserForFollow?.Id);

            var danhSachDanhGia = await _context.DanhGias.Include(d => d.User)
                .Where(d => d.PhongTroId == id).OrderByDescending(d => d.NgayTao).ToListAsync();
            ViewBag.DanhGias = danhSachDanhGia;

            // Địa chỉ, mô tả và nhận xét do người dùng viết tiếng Việt nên chế độ EN phải
            // mang hết vào một lô dịch; tên riêng (tên chủ trọ) giữ nguyên mọi ngôn ngữ.
            ViewBag.Dich = await _dich.TaoHamDichAsync(danhSachDanhGia
                .Select(d => d.NoiDung)
                .Append(phongTro.DiaChi)
                .Append(phongTro.MoTa));

            ViewBag.CanReview = canReview; // 🔥 ĐẨY CỜ NÀY RA VIEW ĐỂ ẨN/HIỆN FORM
            ViewBag.DaThue = canReview;

            return View(phongTro);
        }

        [HttpPost]
        public async Task<IActionResult> AddReview(int phongTroId, int sao, string noiDung)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null || user.TrangThaiKhoa) return Challenge();

            // 🔥 BẢO MẬT BACKEND: Kẻ gian dùng tool post data cũng sẽ bị chặn lại ở đây
            var hasRented = await _context.HoaDons.AnyAsync(h =>
                h.PhongTroId == phongTroId &&
                h.NguoiThueId == user.Id &&
                h.LoaiHoaDon == "ThuePhong" &&
                h.TrangThai == "HoanThanh");

            if (!hasRented)
            {
                TempData["Error"] = _localizer["Api_ReviewAfterPaidOnly"].Value;
                return RedirectToAction("Details", new { id = phongTroId });
            }

            _context.DanhGias.Add(new DanhGia
            {
                PhongTroId = phongTroId,
                UserId = user.Id,
                Sao = sao,
                NoiDung = noiDung,
                NgayTao = DateTime.Now
            });
            await _context.SaveChangesAsync();

            TempData["Success"] = _localizer["Api_ThanksReview"].Value;
            return RedirectToAction("Details", new { id = phongTroId });
        }

        [HttpPost]
        public async Task<IActionResult> SubmitReport(int phongTroId, string lyDo, string chiTiet)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null || user.TrangThaiKhoa)
            {
                TempData["Error"] = _localizer["Api_NoPermission"].Value;
                return RedirectToAction("Details", new { id = phongTroId });
            }

            var report = new BaoCao
            {
                PhongTroId = phongTroId,
                NguoiBaoCaoId = user.Id,
                LyDo = lyDo,
                ChiTiet = chiTiet,
                NgayBaoCao = DateTime.Now,
                DaXuLy = false
            };

            _context.BaoCaos.Add(report);
            await _context.SaveChangesAsync();
            TempData["Success"] = _localizer["Api_ReportRoomSent"].Value;

            return RedirectToAction("Details", new { id = phongTroId });
        }

        // =========================================================================================
        // HỆ THỐNG THANH TOÁN & ESCROW
        // =========================================================================================

        [HttpPost]
        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> ThanhToanThuePhong(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id);
            if (phong == null)
            {
                TempData["Error"] = _localizer["Api_RoomNotFound"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            if (user != null)
            {
                bool daThue = await _context.HoaDons.AnyAsync(h =>
                    h.PhongTroId == id && h.NguoiThueId == user.Id &&
                    h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
                if (daThue)
                {
                    TempData["Error"] = _localizer["Api_AlreadyRentedRoom"].Value;
                    return RedirectToAction("Details", new { id = id });
                }
            }

            int sucChua = phong.SucChua > 0 ? phong.SucChua : 1;
            bool dangGiuBoiKhac = PhongSlot.LaDangGiuCoc(phong) && phong.NguoiDatCocId != user?.Id;
            if (phong.DaChoThue || phong.SoNguoiDangO + (dangGiuBoiKhac ? 1 : 0) >= sucChua)
            {
                TempData["Error"] = _localizer["Api_RentTakenOrHeld"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            string vnp_Returnurl = Url.Action("PaymentCallback", "PhongTro", null, Request.Scheme);
            VnPayLibrary vnpay = new VnPayLibrary();

            vnpay.AddRequestData("vnp_Version", "2.1.0");
            vnpay.AddRequestData("vnp_Command", "pay");
            vnpay.AddRequestData("vnp_TmnCode", VNP_TMNCODE);
            vnpay.AddRequestData("vnp_Amount", ((long)Math.Round(phong.Gia * 100)).ToString());
            vnpay.AddRequestData("vnp_CreateDate", DateTime.Now.ToString("yyyyMMddHHmmss"));
            vnpay.AddRequestData("vnp_CurrCode", "VND");
            vnpay.AddRequestData("vnp_IpAddr", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            vnpay.AddRequestData("vnp_Locale", "vn");
            vnpay.AddRequestData("vnp_OrderInfo", "Thanh toan thue phong " + phong.Id);
            vnpay.AddRequestData("vnp_OrderType", "other");
            vnpay.AddRequestData("vnp_ReturnUrl", vnp_Returnurl);
            vnpay.AddRequestData("vnp_TxnRef", phong.Id.ToString() + "_" + DateTime.Now.Ticks);

            string paymentUrl = vnpay.CreateRequestUrl(VNP_URL, VNP_HASHSECRET);
            return Redirect(paymentUrl);
        }

        [HttpGet]
        public async Task<IActionResult> PaymentCallback()
        {
            var vnpayData = Request.Query;
            VnPayLibrary vnpay = new VnPayLibrary();

            foreach (string s in vnpayData.Keys)
            {
                if (!string.IsNullOrEmpty(s) && s.StartsWith("vnp_"))
                    vnpay.AddResponseData(s, vnpayData[s]);
            }

            int phongId = int.Parse(vnpayData["vnp_TxnRef"].ToString().Split('_')[0]);
            string vnp_ResponseCode = vnpayData["vnp_ResponseCode"];
            string vnp_SecureHash = Request.Query["vnp_SecureHash"];

            bool checkSignature = vnpay.ValidateSignature(vnp_SecureHash, VNP_HASHSECRET);

            if (checkSignature && vnp_ResponseCode == "00")
            {
                var txnRef = vnpayData["vnp_TxnRef"].ToString();
                if (PhongSlot.DaXuLyTxnRef(txnRef))
                {
                    TempData["Success"] = _localizer["Api_RentSuccess"].Value;
                    return RedirectToAction("Details", new { id = phongId });
                }

                var phong = await _context.PhongTro.Include(p => p.ChuTro).FirstOrDefaultAsync(p => p.Id == phongId);
                var nguoiThue = await _userManager.GetUserAsync(User);
                var admin = await _userManager.FindByEmailAsync("admin@gmail.com");

                if (phong != null && nguoiThue != null)
                {
                    bool daCoHoaDon = await _context.HoaDons.AnyAsync(h =>
                        h.PhongTroId == phong.Id && h.NguoiThueId == nguoiThue.Id &&
                        h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
                    if (daCoHoaDon)
                    {
                        PhongSlot.DanhDauDaXuLyTxnRef(txnRef);
                        TempData["Success"] = _localizer["Api_RentSuccess"].Value;
                        return RedirectToAction("Details", new { id = phongId });
                    }
                }

                int sucChua = (phong?.SucChua ?? 1) > 0 ? phong!.SucChua : 1;
                bool dangGiuBoiKhac = phong != null && PhongSlot.LaDangGiuCoc(phong) && phong.NguoiDatCocId != nguoiThue?.Id;
                if (phong != null && !phong.DaChoThue && phong.SoNguoiDangO + (dangGiuBoiKhac ? 1 : 0) < sucChua)
                {
                    decimal tongTien = phong.Gia;
                    decimal tienHoaHong = tongTien * 0.10m;
                    decimal tienChuTro = tongTien - tienHoaHong;

                    if (admin != null) admin.SoDu += tienHoaHong;
                    if (phong.ChuTro != null) phong.ChuTro.SoDu += tienChuTro;

                    phong.SoNguoiDangO += 1;
                    if (phong.SoNguoiDangO >= sucChua)
                    {
                        phong.DaChoThue = true;
                    }
                    if (phong.NguoiDatCocId == nguoiThue?.Id || phong.DaChoThue)
                    {
                        phong.NguoiDatCocId = null;
                        phong.TienCoc = null;
                        phong.HanDatCoc = null;
                    }

                    _context.HoaDons.Add(new HoaDon
                    {
                        PhongTroId = phong.Id,
                        NguoiThueId = nguoiThue?.Id,
                        TongTien = tongTien,
                        TienHoaHong = tienHoaHong,
                        TienChuTroNhan = tienChuTro,
                        NgayGiaoDich = DateTime.Now,
                        LoaiHoaDon = "ThuePhong",
                        TrangThai = "HoanThanh"
                    });

                    await _context.SaveChangesAsync();
                    PhongSlot.DanhDauDaXuLyTxnRef(txnRef);
                    TempData["Success"] = _localizer["Api_RentSuccess"].Value;
                }
            }
            else TempData["Error"] = _localizer["Api_TransactionFailed", _localizer["Verb_ThanhToan"].Value].Value;

            return RedirectToAction("Details", new { id = phongId });
        }

        [HttpPost]
        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> DatCocPhong(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id);
            if (phong == null)
            {
                TempData["Error"] = _localizer["Api_RoomNotFound"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            if (user != null)
            {
                bool daThue = await _context.HoaDons.AnyAsync(h =>
                    h.PhongTroId == id && h.NguoiThueId == user.Id &&
                    h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
                if (daThue)
                {
                    TempData["Error"] = _localizer["Api_AlreadyRentedRoom"].Value;
                    return RedirectToAction("Details", new { id = id });
                }
            }

            int sucChua = phong.SucChua > 0 ? phong.SucChua : 1;
            if (phong.DaChoThue || phong.SoNguoiDangO >= sucChua || PhongSlot.LaDangGiuCoc(phong))
            {
                TempData["Error"] = _localizer["Api_RentTakenOrDeposited"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            if (phong.Gia <= 500000)
            {
                TempData["Error"] = _localizer["Api_RentTooCheapToDeposit"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            string vnp_Returnurl = Url.Action("DatCocCallback", "PhongTro", null, Request.Scheme);
            VnPayLibrary vnpay = new VnPayLibrary();

            vnpay.AddRequestData("vnp_Version", "2.1.0");
            vnpay.AddRequestData("vnp_Command", "pay");
            vnpay.AddRequestData("vnp_TmnCode", VNP_TMNCODE);
            vnpay.AddRequestData("vnp_Amount", "50000000");
            vnpay.AddRequestData("vnp_CreateDate", DateTime.Now.ToString("yyyyMMddHHmmss"));
            vnpay.AddRequestData("vnp_CurrCode", "VND");
            vnpay.AddRequestData("vnp_IpAddr", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            vnpay.AddRequestData("vnp_Locale", "vn");
            vnpay.AddRequestData("vnp_OrderInfo", "Dat coc giu phong " + phong.Id);
            vnpay.AddRequestData("vnp_OrderType", "other");
            vnpay.AddRequestData("vnp_ReturnUrl", vnp_Returnurl);
            vnpay.AddRequestData("vnp_TxnRef", phong.Id.ToString() + "_" + DateTime.Now.Ticks);

            string paymentUrl = vnpay.CreateRequestUrl(VNP_URL, VNP_HASHSECRET);
            return Redirect(paymentUrl);
        }

        [HttpGet]
        public async Task<IActionResult> DatCocCallback()
        {
            var vnpayData = Request.Query;
            VnPayLibrary vnpay = new VnPayLibrary();
            foreach (string s in vnpayData.Keys) if (!string.IsNullOrEmpty(s) && s.StartsWith("vnp_")) vnpay.AddResponseData(s, vnpayData[s]);

            int phongId = int.Parse(vnpayData["vnp_TxnRef"].ToString().Split('_')[0]);
            string vnp_ResponseCode = vnpayData["vnp_ResponseCode"];
            string vnp_SecureHash = Request.Query["vnp_SecureHash"];

            if (vnpay.ValidateSignature(vnp_SecureHash, VNP_HASHSECRET) && vnp_ResponseCode == "00")
            {
                var txnRef = vnpayData["vnp_TxnRef"].ToString();
                if (PhongSlot.DaXuLyTxnRef(txnRef))
                {
                    var pCu = await _context.PhongTro.AsNoTracking().FirstOrDefaultAsync(p => p.Id == phongId);
                    TempData["Success"] = _localizer["Api_DepositDone", 500000m.ToString("N0"), pCu?.SoNgayGiuPhong ?? 7].Value;
                    return RedirectToAction("Details", new { id = phongId });
                }

                var phong = await _context.PhongTro.Include(p => p.ChuTro).FirstOrDefaultAsync(p => p.Id == phongId);
                var nguoiThue = await _userManager.GetUserAsync(User);
                var admin = await _userManager.FindByEmailAsync("admin@gmail.com");

                int sucChua = (phong?.SucChua ?? 1) > 0 ? phong!.SucChua : 1;
                if (phong != null && !phong.DaChoThue && phong.SoNguoiDangO < sucChua &&
                    (!PhongSlot.LaDangGiuCoc(phong) || phong.NguoiDatCocId == nguoiThue?.Id))
                {
                    decimal tongTienCoc = 500000m;

                    if (admin != null) admin.SoDu += tongTienCoc;

                    phong.NguoiDatCocId = nguoiThue?.Id;
                    phong.TienCoc = tongTienCoc;

                    int soNgayGiu = phong.SoNgayGiuPhong ?? 7;
                    phong.HanDatCoc = DateTime.Now.AddDays(soNgayGiu);

                    _context.HoaDons.Add(new HoaDon
                    {
                        PhongTroId = phong.Id,
                        NguoiThueId = nguoiThue?.Id,
                        TongTien = tongTienCoc,
                        TienHoaHong = 0,
                        TienChuTroNhan = 0,
                        NgayGiaoDich = DateTime.Now,
                        LoaiHoaDon = "DatCoc",
                        TrangThai = "TamGiu"
                    });

                    await _context.SaveChangesAsync();
                    PhongSlot.DanhDauDaXuLyTxnRef(txnRef);
                    TempData["Success"] = _localizer["Api_DepositDone", tongTienCoc.ToString("N0"), soNgayGiu].Value;
                }
            }
            else TempData["Error"] = _localizer["Api_TransactionFailed", _localizer["Verb_DatCoc"].Value].Value;

            return RedirectToAction("Details", new { id = phongId });
        }

        [HttpPost]
        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> ThanhToanPhanConLai(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id);

            if (phong == null || phong.NguoiDatCocId != user.Id)
            {
                TempData["Error"] = _localizer["Api_NoDepositForRoom"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            decimal remaining = phong.Gia - (phong.TienCoc ?? 500000);

            string vnp_Returnurl = Url.Action("PhanConLaiCallback", "PhongTro", null, Request.Scheme);
            VnPayLibrary vnpay = new VnPayLibrary();

            vnpay.AddRequestData("vnp_Version", "2.1.0");
            vnpay.AddRequestData("vnp_Command", "pay");
            vnpay.AddRequestData("vnp_TmnCode", VNP_TMNCODE);
            vnpay.AddRequestData("vnp_Amount", ((long)Math.Round(remaining * 100)).ToString());
            vnpay.AddRequestData("vnp_CreateDate", DateTime.Now.ToString("yyyyMMddHHmmss"));
            vnpay.AddRequestData("vnp_CurrCode", "VND");
            vnpay.AddRequestData("vnp_IpAddr", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            vnpay.AddRequestData("vnp_Locale", "vn");
            vnpay.AddRequestData("vnp_OrderInfo", "Thanh toan phan con lai phong " + phong.Id);
            vnpay.AddRequestData("vnp_OrderType", "other");
            vnpay.AddRequestData("vnp_ReturnUrl", vnp_Returnurl);
            vnpay.AddRequestData("vnp_TxnRef", phong.Id.ToString() + "_" + DateTime.Now.Ticks);

            string paymentUrl = vnpay.CreateRequestUrl(VNP_URL, VNP_HASHSECRET);
            return Redirect(paymentUrl);
        }

        [HttpGet]
        public async Task<IActionResult> PhanConLaiCallback()
        {
            var vnpayData = Request.Query;
            VnPayLibrary vnpay = new VnPayLibrary();
            foreach (string s in vnpayData.Keys) if (!string.IsNullOrEmpty(s) && s.StartsWith("vnp_")) vnpay.AddResponseData(s, vnpayData[s]);

            int phongId = int.Parse(vnpayData["vnp_TxnRef"].ToString().Split('_')[0]);
            string vnp_ResponseCode = vnpayData["vnp_ResponseCode"];
            string vnp_SecureHash = Request.Query["vnp_SecureHash"];

            if (vnpay.ValidateSignature(vnp_SecureHash, VNP_HASHSECRET) && vnp_ResponseCode == "00")
            {
                var txnRef = vnpayData["vnp_TxnRef"].ToString();
                if (PhongSlot.DaXuLyTxnRef(txnRef))
                {
                    TempData["Success"] = _localizer["Api_RentPaidSuccess"].Value;
                    return RedirectToAction("Details", new { id = phongId });
                }

                var phong = await _context.PhongTro.Include(p => p.ChuTro).FirstOrDefaultAsync(p => p.Id == phongId);
                var nguoiThue = await _userManager.GetUserAsync(User);
                var admin = await _userManager.FindByEmailAsync("admin@gmail.com");

                if (phong != null && nguoiThue != null)
                {
                    bool daCoHoaDon = await _context.HoaDons.AnyAsync(h =>
                        h.PhongTroId == phong.Id && h.NguoiThueId == nguoiThue.Id &&
                        h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
                    if (daCoHoaDon)
                    {
                        PhongSlot.DanhDauDaXuLyTxnRef(txnRef);
                        TempData["Success"] = _localizer["Api_RentPaidSuccess"].Value;
                        return RedirectToAction("Details", new { id = phongId });
                    }
                }

                int sucChua = (phong?.SucChua ?? 1) > 0 ? phong!.SucChua : 1;
                if (phong != null && !phong.DaChoThue && phong.SoNguoiDangO < sucChua)
                {
                    decimal remaining = phong.Gia - (phong.TienCoc ?? 500000);

                    decimal tongTien = phong.Gia;
                    decimal tienHoaHong = tongTien * 0.10m;
                    decimal tienChuTro = tongTien - tienHoaHong;

                    if (admin != null) admin.SoDu += remaining;

                    if (admin != null) admin.SoDu -= tienChuTro;
                    if (phong.ChuTro != null) phong.ChuTro.SoDu += tienChuTro;

                    phong.SoNguoiDangO += 1;
                    if (phong.SoNguoiDangO >= sucChua)
                    {
                        phong.DaChoThue = true;
                    }
                    if (phong.NguoiDatCocId == nguoiThue?.Id || phong.DaChoThue)
                    {
                        phong.NguoiDatCocId = null;
                        phong.TienCoc = null;
                        phong.HanDatCoc = null;
                    }

                    var hoaDonCoc = await _context.HoaDons.FirstOrDefaultAsync(h => h.PhongTroId == phong.Id && h.NguoiThueId == nguoiThue.Id && h.TrangThai == "TamGiu");
                    if (hoaDonCoc != null) hoaDonCoc.TrangThai = "GiaiNgan";

                    _context.HoaDons.Add(new HoaDon
                    {
                        PhongTroId = phong.Id,
                        NguoiThueId = nguoiThue?.Id,
                        TongTien = remaining,
                        TienHoaHong = tienHoaHong,
                        TienChuTroNhan = tienChuTro,
                        NgayGiaoDich = DateTime.Now,
                        LoaiHoaDon = "ThuePhong",
                        TrangThai = "HoanThanh"
                    });

                    await _context.SaveChangesAsync();
                    PhongSlot.DanhDauDaXuLyTxnRef(txnRef);
                    TempData["Success"] = _localizer["Api_RentPaidSuccess"].Value;
                }
            }
            else TempData["Error"] = _localizer["Api_TransactionFailed", _localizer["Verb_ThanhToan"].Value].Value;

            return RedirectToAction("Details", new { id = phongId });
        }

        // =========================================================================================
        // TÍNH NĂNG HỦY CỌC (HOÀN 1 PHẦN, PHẠT 1 PHẦN, TREO CHỜ PHÂN XỬ)
        // =========================================================================================
        [HttpPost]
        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> HuyDatCoc(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Index", "Home");

            if (user.TrangThaiKhoa)
            {
                TempData["Error"] = _localizer["Api_AccountLocked"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id);
            var admin = await _userManager.FindByEmailAsync("admin@gmail.com");

            if (phong == null || phong.NguoiDatCocId != user.Id)
            {
                TempData["Error"] = _localizer["Api_NoCancelDepositRight"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            // Cọc đã giải ngân (phòng chốt cho thuê / đã ký hợp đồng) thì không còn gì để hủy.
            if (phong.DaChoThue)
            {
                TempData["Error"] = _localizer["Api_DepositAlreadySettled"].Value;
                return RedirectToAction("Details", new { id = id });
            }

            decimal tienCoc = phong.TienCoc ?? VnPayOptions.TienDatCocGiuCho;
            decimal tienHoan = Math.Round(tienCoc * (1 - VnPayOptions.TyLePhatHuyCoc), 0, MidpointRounding.AwayFromZero);
            decimal tienPhat = tienCoc - tienHoan;

            // Chỉ phần hoàn rời khỏi ví nền tảng; phần phạt vẫn nằm ở admin, treo chờ phân xử.
            if (admin != null) admin.SoDu -= tienHoan;
            user.SoDu += tienHoan;

            var hoaDonCoc = await _context.HoaDons.FirstOrDefaultAsync(h => h.PhongTroId == phong.Id && h.NguoiThueId == user.Id && h.TrangThai == "TamGiu");
            if (hoaDonCoc != null) hoaDonCoc.TrangThai = "HoanTien";

            _context.HoaDons.Add(new HoaDon
            {
                PhongTroId = phong.Id,
                NguoiThueId = user.Id,
                TongTien = tienPhat,
                TienHoaHong = 0,
                TienChuTroNhan = tienPhat,
                NgayGiaoDich = DateTime.Now,
                LoaiHoaDon = "PhatCoc",
                TrangThai = "ChoGiaiNgan"
            });

            int soNgayCho = VnPayOptions.SoNgayChoXuLyPhatCoc;
            var hanCho = DateTime.Now.AddDays(soNgayCho);

            bool conSlotTruoc = PhongSlot.ConSlot(phong);
            phong.NguoiDatCocId = null;
            phong.TienCoc = null;
            phong.HanDatCoc = null;

            await _context.SaveChangesAsync();

            // Sinh viên nhả slot: báo cho những người đang theo dõi bài đăng này.
            if (!conSlotTruoc)
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(phong, user.Id);
            }

            TempData["Success"] = _localizer["Api_DepositCancelled",
                tienHoan.ToString("N0"), tienPhat.ToString("N0"),
                soNgayCho.ToString(), hanCho.ToString("dd/MM/yyyy")].Value;
            return RedirectToAction("Details", new { id = id });
        }
        // =========================================================================================

        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> QuanLyPhong()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var ds = await _context.PhongTro.Where(p => p.ChuTroId == user.Id).OrderByDescending(p => p.IsVip).ToListAsync();
            ViewBag.Dich = await _dich.TaoHamDichAsync(ds.SelectMany(p => new[] { p.DiaChi, p.MoTa }));
            return View(ds);
        }

        [HttpPost]
        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> XacNhanChoThue(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (phong == null) return NotFound();

            phong.SoNguoiDangO = Math.Max(phong.SoNguoiDangO, phong.SucChua > 0 ? phong.SucChua : 1);
            phong.DaChoThue = true;
            phong.NguoiDatCocId = null;
            phong.TienCoc = null;
            phong.HanDatCoc = null;

            await _context.SaveChangesAsync();
            TempData["Success"] = _localizer["Api_MarkRentedDone"].Value;
            return RedirectToAction("QuanLyPhong");
        }

        [HttpPost]
        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> MoLaiPhong(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var phong = await _context.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (phong == null) return NotFound();

            bool conSlotTruoc = PhongSlot.ConSlot(phong);
            phong.DaChoThue = false;
            phong.SoNguoiDangO = 0;

            await _context.SaveChangesAsync();

            // Chủ mở lại bài đăng nghĩa là slot trống: báo cho người đang theo dõi.
            if (!conSlotTruoc)
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(phong, user.Id);
            }

            TempData["Success"] = _localizer["Api_ReopenedRoom"].Value;
            return RedirectToAction("QuanLyPhong");
        }

        // ================================ THEO DÕI BÀI ĐĂNG ================================

        /// Trang "Bài đăng đang theo dõi": hiện cả bài đang đầy slot, vì chính những bài
        /// đó là thứ sinh viên đang chờ có lại chỗ trống.
        public async Task<IActionResult> TheoDoi()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var ds = await _theoDoi.DanhSachPhongTheoDoiAsync(user.Id);
            ViewBag.Dich = await _dich.TaoHamDichAsync(ds.SelectMany(p => new[] { p.DiaChi, p.MoTa }));
            return View(ds);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TheoDoiPhong(int id, string? returnUrl)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");
            if (user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            if (!await _context.PhongTro.AnyAsync(p => p.Id == id)) return NotFound();

            await _theoDoi.TheoDoiAsync(id, user.Id);
            TempData["Success"] = _localizer["Api_FollowRoomDone"].Value;
            return VeNguon(returnUrl, id);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BoTheoDoiPhong(int id, string? returnUrl)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            await _theoDoi.BoTheoDoiAsync(id, user.Id);
            TempData["Success"] = _localizer["Api_UnfollowRoomDone"].Value;
            return VeNguon(returnUrl, id);
        }

        // Chỉ nhảy tới URL nội bộ của chính site, chống mở luôn một trang lạ do người dùng gửi lên.
        private IActionResult VeNguon(string? returnUrl, int phongTroId)
            => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction("Details", new { id = phongTroId });

        [HttpPost]
        [Authorize(Roles = "ChuTro")]
        public async Task<IActionResult> Delete(int id)
        {
            var phong = await _context.PhongTro.FindAsync(id);
            var user = await _userManager.GetUserAsync(User);
            if (phong == null || phong.ChuTroId != user.Id) return Forbid();
            _context.PhongTro.Remove(phong);
            await _context.SaveChangesAsync();
            return RedirectToAction("Index", "Home");
        }

        [AllowAnonymous]
        public async Task<IActionResult> TimKiem(string truongId, double? radius, decimal? minPrice, decimal? maxPrice, string sortBy, string? loaiHinh, bool chiConTrong = false, string? trangThaiSlot = null)
        {
            var dsTruong = GetDanhSachTruong();
            ViewBag.DanhSachTruong = dsTruong;

            var locSlot = PhongSlot.ChuanHoaTrangThaiSlot(trangThaiSlot, chiConTrong);

            ViewBag.TruongId = truongId;
            ViewBag.Radius = radius;
            ViewBag.MinPrice = minPrice;
            ViewBag.MaxPrice = maxPrice;
            ViewBag.SortBy = string.IsNullOrEmpty(sortBy) ? "distance_asc" : sortBy;
            ViewBag.LoaiHinh = loaiHinh;
            ViewBag.TrangThaiSlot = locSlot;
            ViewBag.ChiConTrong = locSlot == PhongSlot.LocConSlot;

            // Bài đăng vẫn hiện sau khi có người cọc/thuê để sinh viên thấy còn slot hay đã đầy
            // mà bấm theo dõi; chỉ bài hết hạn hiển thị là ẩn.
            var query = _context.PhongTro
                .Include(p => p.ChuTro)
                .AsQueryable()
                .LocTheoTrangThaiSlot(locSlot);

            if (minPrice.HasValue) query = query.Where(p => p.Gia >= minPrice.Value);
            if (maxPrice.HasValue) query = query.Where(p => p.Gia <= maxPrice.Value);

            // Ô "loại hình phòng" để trống nghĩa là không lọc, khác với API mặc định PhongRieng.
            if (Enum.TryParse<LoaiHinhPhong>(loaiHinh, ignoreCase: true, out var loaiHinhPhong))
                query = query.Where(p => p.LoaiHinh == loaiHinhPhong);

            var listPhong = await query.ToListAsync();

            var phongIds = listPhong.Select(p => p.Id).ToList();
            var saoDict = await _context.DanhGias
                .Where(d => phongIds.Contains(d.PhongTroId))
                .GroupBy(d => d.PhongTroId)
                .Select(g => new { PhongTroId = g.Key, AvgSao = g.Average(d => d.Sao) })
                .ToDictionaryAsync(x => x.PhongTroId, x => x.AvgSao);

            ViewBag.SaoDict = saoDict;

            var ketQua = new List<PhongTroSearchResultViewModel>();
            var truong = dsTruong.FirstOrDefault(t => t.Id == truongId);

            foreach (var p in listPhong)
            {
                double kc = (truong != null && p.Latitude.HasValue && p.Longitude.HasValue)
                    ? TinhKhoangCach(truong.Latitude, truong.Longitude, p.Latitude.Value, p.Longitude.Value) : 0;

                if (!radius.HasValue || kc <= radius.Value)
                    ketQua.Add(new PhongTroSearchResultViewModel { PhongTro = p, KhoangCach = kc });
            }

            ketQua = sortBy switch
            {
                "price_asc" => ketQua.OrderByDescending(k => k.PhongTro.IsVip).ThenBy(k => k.PhongTro.Gia).ToList(),
                "price_desc" => ketQua.OrderByDescending(k => k.PhongTro.IsVip).ThenByDescending(k => k.PhongTro.Gia).ToList(),
                _ => ketQua.OrderByDescending(k => k.PhongTro.IsVip).ThenBy(k => k.KhoangCach).ToList()
            };

            // Cờ "đang theo dõi" để card hiển thị ngôi sao đậm và nút đúng trạng thái.
            var nguoiXem = await _userManager.GetUserAsync(User);
            var dangTheoDoi = await _theoDoi.CacPhongDangTheoDoiAsync(nguoiXem?.Id, ketQua.Select(k => k.PhongTro.Id));
            foreach (var k in ketQua) k.DaTheoDoi = dangTheoDoi.Contains(k.PhongTro.Id);

            // Địa chỉ phòng được ưu tiên trong lô dịch, tên trường đại học xếp sau.
            ViewBag.Dich = await _dich.TaoHamDichAsync(ketQua.Select(k => k.PhongTro.DiaChi)
                .Concat(dsTruong.Select(t => t.TenTruong)));
            return View(ketQua);
        }

        private double TinhKhoangCach(double lat1, double lon1, double lat2, double lon2)
        {
            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }

        private List<TruongDaiHoc> GetDanhSachTruong()
        {
            return new List<TruongDaiHoc> {
                new TruongDaiHoc { Id = "hutech_dbp", TenTruong = "HUTECH - Saigon Campus (Điện Biên Phủ)", Latitude = 10.8018, Longitude = 106.7115, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "hutech_uvk", TenTruong = "HUTECH - Ung Văn Khiêm Campus", Latitude = 10.8055, Longitude = 106.7145, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "vlu_cs2", TenTruong = "Đại học Văn Lang - Cơ sở 2 (Đinh Bộ Lĩnh)", Latitude = 10.8118, Longitude = 106.7081, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "hiu", TenTruong = "ĐH Quốc tế Hồng Bàng (HIU - Tòa nhà con tàu)", Latitude = 10.8000, Longitude = 106.7025, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "gtvt", TenTruong = "ĐH Giao thông Vận tải (Cơ sở chính)", Latitude = 10.8043, Longitude = 106.7190, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "ftu2", TenTruong = "ĐH Ngoại thương (Cơ sở 2)", Latitude = 10.8048, Longitude = 106.7169, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "uef", TenTruong = "ĐH Kinh tế - Tài chính (UEF)", Latitude = 10.7956, Longitude = 106.7001, LoaiTruong = "Đại học", Quan = "Bình Thạnh" },
                new TruongDaiHoc { Id = "hutech_td", TenTruong = "HUTECH - Thu Đức Campus (Khu E Làng ĐH)", Latitude = 10.8558, Longitude = 106.7851, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "hcmut_td", TenTruong = "ĐH Bách Khoa - Cơ sở Dĩ An (Làng ĐH)", Latitude = 10.8804, Longitude = 106.8053, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "spkt", TenTruong = "ĐH Sư Phạm Kỹ Thuật TP.HCM", Latitude = 10.8505, Longitude = 106.7720, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "nlu", TenTruong = "ĐH Nông Lâm TP.HCM", Latitude = 10.8697, Longitude = 106.7938, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "uit", TenTruong = "ĐH Công nghệ Thông tin (UIT)", Latitude = 10.8700, Longitude = 106.8031, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "hcmus_td", TenTruong = "ĐH Khoa học Tự nhiên (Cơ sở Làng ĐH)", Latitude = 10.8761, Longitude = 106.7979, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "buh", TenTruong = "ĐH Ngân hàng TP.HCM", Latitude = 10.8566, Longitude = 106.7621, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "uel", TenTruong = "ĐH Kinh tế - Luật (UEL)", Latitude = 10.8719, Longitude = 106.7984, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "fpt_hcm", TenTruong = "Đại học FPT TP.HCM (Khu Công Nghệ Cao)", Latitude = 10.8411, Longitude = 106.8099, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "hcmulaw_td", TenTruong = "Đại học Luật TP.HCM (Cơ sở Bình Triệu)", Latitude = 10.8266, Longitude = 106.7126, LoaiTruong = "Đại học", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "vlu_cs3", TenTruong = "Đại học Văn Lang - Cơ sở 3 (Gò Vấp)", Latitude = 10.8222, Longitude = 106.6874, LoaiTruong = "Đại học", Quan = "Gò Vấp" },
                new TruongDaiHoc { Id = "iuh", TenTruong = "ĐH Công nghiệp TP.HCM (IUH)", Latitude = 10.8225, Longitude = 106.6875, LoaiTruong = "Đại học", Quan = "Gò Vấp" },
                new TruongDaiHoc { Id = "ou_gv", TenTruong = "Đại học Mở TP.HCM (Cơ sở Nguyễn Kiệm)", Latitude = 10.8165, Longitude = 106.6775, LoaiTruong = "Đại học", Quan = "Gò Vấp" },
                new TruongDaiHoc { Id = "ueh_q3", TenTruong = "ĐH Kinh tế TP.HCM (UEH - Cơ sở chính)", Latitude = 10.7828, Longitude = 106.6925, LoaiTruong = "Đại học", Quan = "Quận 3" },
                new TruongDaiHoc { Id = "uah", TenTruong = "ĐH Kiến trúc TP.HCM", Latitude = 10.7831, Longitude = 106.6946, LoaiTruong = "Đại học", Quan = "Quận 3" },
                new TruongDaiHoc { Id = "hsu", TenTruong = "Đại học Hoa Sen (Trụ sở chính)", Latitude = 10.7712, Longitude = 106.6923, LoaiTruong = "Đại học", Quan = "Quận 1" },
                new TruongDaiHoc { Id = "ussh_q1", TenTruong = "ĐH KHXH & Nhân văn (Cơ sở Đinh Tiên Hoàng)", Latitude = 10.7860, Longitude = 106.7011, LoaiTruong = "Đại học", Quan = "Quận 1" },
                new TruongDaiHoc { Id = "hcmulaw_q4", TenTruong = "Đại học Luật TP.HCM (Cơ sở Nguyễn Tất Thành)", Latitude = 10.7629, Longitude = 106.7088, LoaiTruong = "Đại học", Quan = "Quận 4" },
                new TruongDaiHoc { Id = "ntt_q4", TenTruong = "Đại học Nguyễn Tất Thành (Trụ sở chính)", Latitude = 10.7615, Longitude = 106.7103, LoaiTruong = "Đại học", Quan = "Quận 4" },
                new TruongDaiHoc { Id = "hcmus_q5", TenTruong = "ĐH Khoa học Tự nhiên (Cơ sở Nguyễn Văn Cừ)", Latitude = 10.7630, Longitude = 106.6821, LoaiTruong = "Đại học", Quan = "Quận 5" },
                new TruongDaiHoc { Id = "hcmue", TenTruong = "ĐH Sư Phạm TP.HCM", Latitude = 10.7613, Longitude = 106.6822, LoaiTruong = "Đại học", Quan = "Quận 5" },
                new TruongDaiHoc { Id = "ump", TenTruong = "ĐH Y Dược TP.HCM", Latitude = 10.7562, Longitude = 106.6661, LoaiTruong = "Đại học", Quan = "Quận 5" },
                new TruongDaiHoc { Id = "hcmut_q10", TenTruong = "ĐH Bách Khoa - Cơ sở Lý Thường Kiệt", Latitude = 10.7732, Longitude = 106.6597, LoaiTruong = "Đại học", Quan = "Quận 10" },
                new TruongDaiHoc { Id = "huflit", TenTruong = "ĐH Ngoại ngữ - Tin học (HUFLIT)", Latitude = 10.7765, Longitude = 106.6669, LoaiTruong = "Đại học", Quan = "Quận 10" },
                new TruongDaiHoc { Id = "tdt", TenTruong = "ĐH Tôn Đức Thắng (Cơ sở Tân Phong)", Latitude = 10.7325, Longitude = 106.6983, LoaiTruong = "Đại học", Quan = "Quận 7" },
                new TruongDaiHoc { Id = "rmit", TenTruong = "ĐH RMIT Việt Nam", Latitude = 10.7293, Longitude = 106.6946, LoaiTruong = "Đại học", Quan = "Quận 7" },
                new TruongDaiHoc { Id = "vaa", TenTruong = "Học viện Hàng không Việt Nam", Latitude = 10.7997, Longitude = 106.6621, LoaiTruong = "Đại học", Quan = "Tân Bình" },
                new TruongDaiHoc { Id = "huit", TenTruong = "ĐH Công Thương TP.HCM (HUIT)", Latitude = 10.8064, Longitude = 106.6288, LoaiTruong = "Đại học", Quan = "Tân Phú" },
                new TruongDaiHoc { Id = "caothang", TenTruong = "CĐ Kỹ thuật Cao Thắng", Latitude = 10.7724, Longitude = 106.7016, LoaiTruong = "Cao đẳng", Quan = "Quận 1" },
                new TruongDaiHoc { Id = "cd_congthuong", TenTruong = "CĐ Công Thương TP.HCM", Latitude = 10.8268, Longitude = 106.7314, LoaiTruong = "Cao đẳng", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "cd_cn_thuduc", TenTruong = "CĐ Công nghệ Thủ Đức (TDC)", Latitude = 10.8523, Longitude = 106.7584, LoaiTruong = "Cao đẳng", Quan = "Thủ Đức" },
                new TruongDaiHoc { Id = "cd_fpt_poly", TenTruong = "CĐ FPT Polytechnic", Latitude = 10.8122, Longitude = 106.6789, LoaiTruong = "Cao đẳng", Quan = "Phú Nhuận" },
                new TruongDaiHoc { Id = "cd_ktdn", TenTruong = "CĐ Kinh tế Đối ngoại", Latitude = 10.7981, Longitude = 106.6872, LoaiTruong = "Cao đẳng", Quan = "Phú Nhuận" },
                new TruongDaiHoc { Id = "cd_lytutrong", TenTruong = "CĐ Lý Tự Trọng TP.HCM", Latitude = 10.7937, Longitude = 106.6493, LoaiTruong = "Cao đẳng", Quan = "Tân Bình" },
                new TruongDaiHoc { Id = "cd_gtvt", TenTruong = "CĐ Giao thông vận tải TP.HCM", Latitude = 10.7946, Longitude = 106.6669, LoaiTruong = "Cao đẳng", Quan = "Tân Phú" },
                new TruongDaiHoc { Id = "cd_viendong", TenTruong = "CĐ Viễn Đông", Latitude = 10.8521, Longitude = 106.6284, LoaiTruong = "Cao đẳng", Quan = "Quận 12" },
                new TruongDaiHoc { Id = "cd_yduoc_pasteur", TenTruong = "CĐ Y Dược Pasteur", Latitude = 10.8061, Longitude = 106.7123, LoaiTruong = "Cao đẳng", Quan = "Bình Thạnh" }
            };
        }

        [Authorize(Roles = "SinhVien")]
        public async Task<IActionResult> PhongDaThue()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && user.TrangThaiKhoa) return Content(_localizer["Api_AccountLocked"].Value);

            var danhSachThue = await _context.HoaDons
                .Include(h => h.PhongTro)
                .ThenInclude(p => p.ChuTro)
                .Where(h => h.NguoiThueId == user.Id)
                .OrderByDescending(h => h.NgayGiaoDich)
                .ToListAsync();

            ViewBag.Dich = await _dich.TaoHamDichAsync(danhSachThue
                .SelectMany(h => new string?[] { h.PhongTro?.DiaChi, h.PhongTro?.MoTa }));
            return View(danhSachThue);
        }

        [Authorize(Roles = "ChuTro")]
        [HttpGet]
        public IActionResult NapTien()
        {
            return View();
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPost]
        public async Task<IActionResult> XuLyNapTien(decimal soTien)
        {
            if (soTien < 10000)
            {
                TempData["Error"] = _localizer["Api_MinTopUp", (10000m).ToString("N0")].Value;
                return RedirectToAction("NapTien");
            }

            var user = await _userManager.GetUserAsync(User);

            string vnp_Returnurl = Url.Action("NapTienCallback", "PhongTro", null, Request.Scheme);
            VnPayLibrary vnpay = new VnPayLibrary();

            vnpay.AddRequestData("vnp_Version", "2.1.0");
            vnpay.AddRequestData("vnp_Command", "pay");
            vnpay.AddRequestData("vnp_TmnCode", VNP_TMNCODE);
            vnpay.AddRequestData("vnp_Amount", ((long)Math.Round(soTien * 100)).ToString());
            vnpay.AddRequestData("vnp_CreateDate", DateTime.Now.ToString("yyyyMMddHHmmss"));
            vnpay.AddRequestData("vnp_CurrCode", "VND");
            vnpay.AddRequestData("vnp_IpAddr", HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");
            vnpay.AddRequestData("vnp_Locale", "vn");
            vnpay.AddRequestData("vnp_OrderInfo", "Nap tien vao vi VIP - " + user.UserName);
            vnpay.AddRequestData("vnp_OrderType", "topup");
            vnpay.AddRequestData("vnp_ReturnUrl", vnp_Returnurl);
            vnpay.AddRequestData("vnp_TxnRef", user.Id + "_" + DateTime.Now.Ticks);

            string paymentUrl = vnpay.CreateRequestUrl(VNP_URL, VNP_HASHSECRET);
            return Redirect(paymentUrl);
        }

        [HttpGet]
        public async Task<IActionResult> NapTienCallback()
        {
            var vnpayData = Request.Query;
            VnPayLibrary vnpay = new VnPayLibrary();

            foreach (string s in vnpayData.Keys)
            {
                if (!string.IsNullOrEmpty(s) && s.StartsWith("vnp_"))
                    vnpay.AddResponseData(s, vnpayData[s]);
            }

            string vnp_ResponseCode = vnpayData["vnp_ResponseCode"];
            string vnp_SecureHash = Request.Query["vnp_SecureHash"];
            string txnRef = vnpayData["vnp_TxnRef"].ToString();

            string userId = txnRef.Split('_')[0];
            decimal soTienNap = decimal.Parse(vnpayData["vnp_Amount"]) / 100;

            bool checkSignature = vnpay.ValidateSignature(vnp_SecureHash, VNP_HASHSECRET);

            if (checkSignature && vnp_ResponseCode == "00")
            {
                var user = await _userManager.FindByIdAsync(userId);
                if (user != null)
                {
                    user.SoDu += soTienNap;
                    await _userManager.UpdateAsync(user);
                    TempData["Success"] = _localizer["Api_TopUpDone", soTienNap.ToString("N0")].Value;
                }
            }
            else
            {
                TempData["Error"] = _localizer["Api_TopUpFailed"].Value;
            }

            return RedirectToAction("QuanLyPhong", "PhongTro");
        }
    }
}