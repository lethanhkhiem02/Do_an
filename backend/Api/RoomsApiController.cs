using Do_an_co_so.Api.Dtos;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Do_an_co_so.Api
{
    // API phòng trọ cho app: danh sách, tìm kiếm theo trường + bán kính, chi tiết,
    // đăng bài và quản lý bài đăng của Chủ trọ. Logic bám theo Home/Index,
    // PhongTroController.TimKiem, Details, Create, QuanLyPhong của web.
    [Route("api/phong-tro")]
    [Route("api/rooms")]
    public class RoomsApiController : ApiControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoomQueryService _search;
        private readonly IWebHostEnvironment _env;
        private readonly NoiDungDichService _dich;
        private readonly TienIchQuetService _quetTienIch;
        private readonly TimViTriService _timViTri;
        private readonly ImageModerationService _imageModeration;
        private readonly AiRoomSearchService _aiSearch;
        private readonly TheoDoiPhongTroService _theoDoi;

        public RoomsApiController(ApplicationDbContext db, UserManager<AppUser> userManager,
            RoomQueryService search, IWebHostEnvironment env,
            IStringLocalizer<SharedResource> localizer, NoiDungDichService dich,
            TienIchQuetService quetTienIch, TimViTriService timViTri,
            ImageModerationService imageModeration,
            AiRoomSearchService aiSearch, TheoDoiPhongTroService theoDoi) : base(localizer)
        {
            _db = db;
            _userManager = userManager;
            _search = search;
            _env = env;
            _dich = dich;
            _quetTienIch = quetTienIch;
            _timViTri = timViTri;
            _imageModeration = imageModeration;
            _aiSearch = aiSearch;
            _theoDoi = theoDoi;
        }

        // ------------------------------- ĐỌC (khách chưa cần đăng nhập vẫn xem được như trên web) -------------------------------

        [AllowAnonymous]
        [HttpGet("danh-sach")]
        public async Task<ActionResult<SearchRoomsResponse>> DanhSach(bool chiConTrong = false, string? trangThaiSlot = null)
        {
            var ketQua = await _search.SearchAsync(null, null, null, null, "newest",
                chiConTrong: chiConTrong, trangThaiSlot: trangThaiSlot);
            var dich = await _dich.TaoHamDichAsync(LayNoiDungPhong(ketQua));
            var dangTheoDoi = await DangTheoDoiCua(ketQua);
            return Ok(new SearchRoomsResponse
            {
                Phong = ketQua.Select(k => ToListItem(k, dich, dangTheoDoi)).ToList()
            });
        }

        [AllowAnonymous]
        [HttpGet("tim-kiem")]
        public async Task<ActionResult<SearchRoomsResponse>> TimKiem(
            string? truongId, double? radius, decimal? minPrice, decimal? maxPrice, string? sortBy,
            string? loaiHinh, bool chiConTrong = false, string? trangThaiSlot = null)
        {
            var ketQua = await _search.SearchAsync(truongId, radius, minPrice, maxPrice, sortBy,
                chiConTrong: chiConTrong, loaiHinh: loaiHinh, trangThaiSlot: trangThaiSlot);
            var truong = TruongData.GetAll().FirstOrDefault(t => t.Id == truongId);
            var dich = await _dich.TaoHamDichAsync(LayNoiDungPhong(ketQua));
            var dangTheoDoi = await DangTheoDoiCua(ketQua);

            return Ok(new SearchRoomsResponse
            {
                Phong = ketQua.Select(k => ToListItem(k, dich, dangTheoDoi)).ToList(),
                TruongId = truongId,
                TenTruong = truong?.TenTruong,
                BanKinh = radius,
                SapXep = string.IsNullOrEmpty(sortBy) ? "distance_asc" : sortBy
            });
        }

        [AllowAnonymous]
        [HttpPost("ai-search")]
        public async Task<ActionResult<AiRoomSearchResponse>> AiSearch([FromBody] AiRoomSearchRequest? request)
        {
            var moTa = request?.MoTa?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(moTa))
            {
                return BadRequest(new ApiError("Vui lòng nhập mô tả nhu cầu tìm phòng."));
            }

            try
            {
                var ketQuaAi = await _aiSearch.SearchAsync(moTa);
                var dich = await _dich.TaoHamDichAsync(LayNoiDungPhong(ketQuaAi.Matches));
                var dangTheoDoi = await DangTheoDoiCua(ketQuaAi.Matches);

                return Ok(new AiRoomSearchResponse
                {
                    CacTieuChi = ketQuaAi.CacTieuChi,
                    ThongBao = ketQuaAi.ThongBao,
                    DanhSachPhong = ketQuaAi.Matches.Select(k => ToListItem(k, dich, dangTheoDoi)).ToList()
                });
            }
            catch (Exception)
            {
                return Ok(new AiRoomSearchResponse
                {
                    CacTieuChi = new List<string>(),
                    ThongBao = "Không thể hoàn tất tìm kiếm AI lúc này, vui lòng thử lại sau.",
                    DanhSachPhong = new List<RoomListItemDto>()
                });
            }
        }

        // Mô tả + địa chỉ là văn bản Chủ trọ viết bằng tiếng Việt, chỉ hai trường này
        // cần đưa qua máy dịch; tên riêng (tên chủ trọ) giữ nguyên ở mọi ngôn ngữ.
        private static IEnumerable<string> LayNoiDungPhong(IEnumerable<RoomMatch> ketQua)
            => ketQua.SelectMany(k => new[] { k.PhongTro.MoTa ?? "", k.PhongTro.DiaChi ?? "" });

        [AllowAnonymous]
        [HttpGet("truong")]
        public async Task<ActionResult<List<TruongDaiHoc>>> Truong()
            => Ok(TruongData.GetAll());

        [AllowAnonymous]
        [HttpGet("{id:int}")]
        public async Task<ActionResult<RoomDetailDto>> ChiTiet(int id)
        {
            var currentUser = await TryCurrentUserAsync();
            if (currentUser != null && currentUser.TrangThaiKhoa)
            {
                return StatusCode(403, new ApiError(Localizer["Api_LockedViewRoom"]));
            }

            var room = await _db.PhongTro.Include(p => p.ChuTro).FirstOrDefaultAsync(m => m.Id == id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_RoomDetailNotFound"]));

            await XoaCocHetHanAsync(room);

            var danhGia = await _db.DanhGias
                .Include(d => d.User)
                .Where(d => d.PhongTroId == id)
                .OrderByDescending(d => d.NgayTao)
                .ToListAsync();

            var sao = danhGia.Count > 0 ? danhGia.Average(d => d.Sao) : 0;

            var dich = await _dich.TaoHamDichAsync(new[] { room.MoTa, room.DiaChi });

            bool duocDanhGia = false, daThue = false;
            if (currentUser != null)
            {
                duocDanhGia = await _db.HoaDons.AnyAsync(h =>
                    h.PhongTroId == id && h.NguoiThueId == currentUser.Id &&
                    h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
                daThue = duocDanhGia;
            }

            return Ok(new RoomDetailDto
            {
                Id = room.Id,
                MoTa = dich(room.MoTa),
                Gia = room.Gia,
                GiaDien = room.GiaDien,
                GiaNuoc = room.GiaNuoc,
                DiaChi = dich(room.DiaChi),
                Anh = TachAnh(room.HinhAnh),
                Latitude = room.Latitude,
                Longitude = room.Longitude,
                IsVip = room.IsVip,
                DaChoThue = room.DaChoThue,
                CoNhaVeSinh = room.CoNhaVeSinh,
                CoBanCong = room.CoBanCong,
                ChieuDai = room.ChieuDai,
                ChieuRong = room.ChieuRong,
                NgayHetHan = room.NgayHetHan,
                SoNgayGiuPhong = room.SoNgayGiuPhong,
                LoaiHinh = room.LoaiHinh.ToString(),
                SucChua = room.SucChua > 0 ? room.SucChua : 1,
                SoNguoiDangO = room.SoNguoiDangO,
                DangGiuCoc = PhongSlot.LaDangGiuCoc(room),
                TrungBinhSao = Math.Round(sao, 1),
                SoDanhGia = danhGia.Count,
                ChuTroId = room.ChuTroId,
                TenChuTro = room.ChuTro?.HoTen ?? room.ChuTro?.UserName,
                AvatarChuTro = room.ChuTro?.Avatar,
                ChuTroDienThoai = room.ChuTro?.PhoneNumber,
                ChuTroDiaChi = room.ChuTro?.DiaChi,
                NguoiDatCocId = room.NguoiDatCocId,
                TienCoc = room.TienCoc,
                HanDatCoc = room.HanDatCoc,
                TrangThai = PhongSlot.TrangThai(room),
                ConSlot = PhongSlot.ConSlot(room),
                DaTheoDoi = await _theoDoi.DaTheoDoiAsync(room.Id, currentUser?.Id),
                DanhGia = danhGia.Select(d => new ReviewDto
                {
                    Id = d.Id,
                    Sao = d.Sao,
                    NoiDung = d.NoiDung,
                    NgayTao = d.NgayTao,
                    UserId = d.UserId ?? "",
                    NguoiDanhGia = d.User?.HoTen ?? d.User?.UserName
                }).ToList(),
                DuocDanhGia = duocDanhGia,
                DaDatCoc = currentUser != null && room.NguoiDatCocId == currentUser.Id,
                DaThue = daThue
            });
        }

        [AllowAnonymous]
        [HttpGet("chu-tro/{userId}")]
        public async Task<ActionResult<object>> TrangCaNhanChuTro(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound(new ApiError(Localizer["Api_UserNotFound"]));

            var phong = await _db.PhongTro.Where(p => p.ChuTroId == userId).ToListAsync();
            var dich = await _dich.TaoHamDichAsync(phong.SelectMany(p => new[] { p.MoTa, p.DiaChi }));

            var phongIds = phong.Select(p => p.Id).ToList();
            var danhGiaList = await _db.DanhGias
                .Where(d => phongIds.Contains(d.PhongTroId))
                .ToListAsync();

            var soDienThoai = await _userManager.GetPhoneNumberAsync(user);
            var trungBinhSao = danhGiaList.Count > 0
                ? Math.Round(danhGiaList.Average(d => d.Sao), 1)
                : 0d;

            return Ok(new
            {
                chuTro = new
                {
                    id = user.Id,
                    hoTen = user.HoTen,
                    email = user.Email,
                    avatar = user.Avatar,
                    soDienThoai = soDienThoai,
                    diaChi = user.DiaChi,
                    ngaySinh = user.NgaySinh,
                    soLuongPhong = phong.Count,
                    soPhongDangChoThue = phong.Count(p => PhongSlot.ConSlot(p)),
                    trungBinhSao = trungBinhSao,
                    soDanhGia = danhGiaList.Count
                },
                danhSachPhong = phong.Select(p => new RoomListItemDto
                {
                    Id = p.Id,
                    MoTa = dich(p.MoTa),
                    Gia = p.Gia,
                    GiaDien = p.GiaDien,
                    GiaNuoc = p.GiaNuoc,
                    DiaChi = dich(p.DiaChi),
                    Anh = TachAnh(p.HinhAnh),
                    Latitude = p.Latitude,
                    Longitude = p.Longitude,
                    IsVip = p.IsVip,
                    DaChoThue = p.DaChoThue,
                    CoNhaVeSinh = p.CoNhaVeSinh,
                    CoBanCong = p.CoBanCong,
                    ChieuDai = p.ChieuDai,
                    ChieuRong = p.ChieuRong,
                    NgayHetHan = p.NgayHetHan,
                    SoNgayGiuPhong = p.SoNgayGiuPhong,
                    LoaiHinh = p.LoaiHinh.ToString(),
                    SucChua = p.SucChua > 0 ? p.SucChua : 1,
                    SoNguoiDangO = p.SoNguoiDangO,
                    DangGiuCoc = PhongSlot.LaDangGiuCoc(p),
                    TrangThai = PhongSlot.TrangThai(p),
                    ConSlot = PhongSlot.ConSlot(p)
                }).ToList()
            });
        }

        // ------------------------------- CHỦ TRỌ ĐĂNG & QUẢN LÝ -------------------------------

        // Nút "Tự ghim theo địa chỉ": chủ trọ gõ xong địa chỉ thì server phân tích
        // tọa độ luôn, khỏi mở bản đồ mò từng chút như trên web.
        [Authorize(Roles = "ChuTro,Admin")]
        [HttpGet("geocode")]
        public async Task<ActionResult<GeocodeResponse>> Geocode([FromQuery] string? diaChi)
        {
            if (string.IsNullOrWhiteSpace(diaChi) || diaChi.Trim().Length < 5)
                return BadRequest(new ApiError(Localizer["Api_AddressTooShort"]));

            var diem = await _timViTri.TimAsync(diaChi);
            if (diem == null)
                return NotFound(new ApiError(Localizer["Api_AddressNotFound"]));

            // Tên khu vực do Nominatim trả về là tiếng Việt, nên bật English cũng phải
            // dịch như mọi chuỗi khác sinh ra từ server.
            var dich = await _dich.TaoHamDichAsync(new[] { diem.TenKhuVuc });
            return Ok(new GeocodeResponse
            {
                Latitude = diem.Latitude,
                Longitude = diem.Longitude,
                ChinhXac = diem.ChinhXac,
                TenKhuVuc = dich(diem.TenKhuVuc)
            });
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<RoomListItemDto>> Tao([FromForm] CreateRoomRequest request,
            List<IFormFile>? images)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa)
            {
                return StatusCode(403, new ApiError(Localizer["Api_LockedPostRoom"]));
            }
            var daTungDangBai = await _db.PhongTro.AnyAsync(p => p.ChuTroId == user.Id);
            if (!daTungDangBai)
            {
                var cacTruongThieu = LayThongTinCaNhanConThieu(user);
                if (cacTruongThieu.Count > 0)
                {
                    var tenCacTruong = cacTruongThieu.Select(k => (string)Localizer[k]).ToList();
                    return BadRequest(new
                    {
                        message = (string)Localizer["Api_NeedFullProfile", string.Join(", ", tenCacTruong)],
                        code = "MISSING_OWNER_PROFILE",
                        missingFields = tenCacTruong
                    });
                }
            }

            var room = new PhongTro
            {
                MoTa = request.MoTa,
                Gia = request.Gia,
                GiaDien = request.GiaDien,
                GiaNuoc = request.GiaNuoc,
                DiaChi = request.DiaChi,
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                IsVip = request.IsVip,
                ChieuDai = request.ChieuDai,
                ChieuRong = request.ChieuRong,
                CoNhaVeSinh = request.CoNhaVeSinh,
                CoBanCong = request.CoBanCong,
                ChuTroId = user.Id,
                NgayHetHan = DateTime.Now.AddDays(request.SoNgayDangBai ?? 30),
                SoNgayGiuPhong = request.SoNgayGiuPhong ?? 7,
                LoaiHinh = ParseLoaiHinh(request.LoaiHinh),
                SucChua = request.SucChua,
                SoNguoiDangO = 0
            };

            if (room.IsVip)
            {
                if (user.SoDu < VnPayOptions.PhiDangTinVip)
                {
                    return BadRequest(new ApiError(Localizer["Api_NotEnoughForVip", VnPayOptions.PhiDangTinVip.ToString("N0")]));
                }
            }

            ModerationCheckResult? modResult = null;
            if (images != null && images.Count > 0)
            {
                var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
                var thuMuc = Path.Combine(webRoot, "images");
                modResult = await _imageModeration.ProcessAndModerateImagesAsync(images, user.Id, null, thuMuc);
                if (!modResult.IsSuccess)
                {
                    return BadRequest(new ApiError(modResult.ErrorMessage ?? "Ảnh tải lên không hợp lệ hoặc bị trùng lặp."));
                }

                if (modResult.ProcessedFileNames.Count > 0)
                {
                    room.HinhAnh = string.Join(",", modResult.ProcessedFileNames);
                    room.ImageHash = string.Join(",", modResult.ProcessedHashes);
                }
            }

            if (room.IsVip)
            {
                user.SoDu -= VnPayOptions.PhiDangTinVip;
                await _userManager.UpdateAsync(user);
            }

            _db.Add(room);
            await _db.SaveChangesAsync();

            await _imageModeration.AttachRoomToWarningsAsync(modResult, room.Id);

            return CreatedAtAction(nameof(ChiTiet), new { id = room.Id }, ToListItem(new RoomMatch(room, 0, 0, 0)));
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPut("{id:int}")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<RoomListItemDto>> CapNhat(int id, [FromForm] UpdateRoomRequest request,
            List<IFormFile>? images)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa)
            {
                return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));
            }

            var room = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_YourRoomNotFound"]));

            int soNguoiMoi = request.SoNguoiDangO ?? room.SoNguoiDangO;
            bool dangGiuCoc = PhongSlot.LaDangGiuCoc(room);
            int maxNguoi = dangGiuCoc ? Math.Max(0, request.SucChua - 1) : request.SucChua;
            if (soNguoiMoi < 0 || soNguoiMoi > request.SucChua)
            {
                return BadRequest(new ApiError(Localizer["Api_OccupantsOutOfRange", request.SucChua]));
            }
            if (dangGiuCoc && soNguoiMoi > maxNguoi)
            {
                return BadRequest(new ApiError(Localizer["Api_OccupantsExceedWithActiveDeposit", maxNguoi]));
            }

            bool conSlotTruoc = PhongSlot.ConSlot(room);

            room.MoTa = request.MoTa;
            room.Gia = request.Gia;
            room.GiaDien = request.GiaDien;
            room.GiaNuoc = request.GiaNuoc;
            room.DiaChi = request.DiaChi;
            room.Latitude = request.Latitude;
            room.Longitude = request.Longitude;
            room.ChieuDai = request.ChieuDai;
            room.ChieuRong = request.ChieuRong;
            room.CoNhaVeSinh = request.CoNhaVeSinh;
            room.CoBanCong = request.CoBanCong;
            room.SoNgayGiuPhong = request.SoNgayGiuPhong ?? room.SoNgayGiuPhong ?? 7;
            room.LoaiHinh = ParseLoaiHinh(request.LoaiHinh);
            room.SucChua = request.SucChua;
            room.SoNguoiDangO = soNguoiMoi;

            ModerationCheckResult? modResult = null;
            if (images != null && images.Count > 0)
            {
                var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
                var thuMuc = Path.Combine(webRoot, "images");
                modResult = await _imageModeration.ProcessAndModerateImagesAsync(images, user.Id, room.Id, thuMuc);
                if (!modResult.IsSuccess)
                {
                    return BadRequest(new ApiError(modResult.ErrorMessage ?? "Ảnh tải lên không hợp lệ hoặc bị trùng lặp."));
                }

                if (modResult.ProcessedFileNames.Count > 0)
                {
                    room.HinhAnh = string.Join(",", modResult.ProcessedFileNames);
                    room.ImageHash = string.Join(",", modResult.ProcessedHashes);
                }
            }

            room.DaChoThue = room.SoNguoiDangO >= room.SucChua;
            await _db.SaveChangesAsync();

            if (modResult != null)
            {
                await _imageModeration.AttachRoomToWarningsAsync(modResult, room.Id);
            }

            if (!conSlotTruoc && PhongSlot.ConSlot(room))
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(room, user.Id);
            }

            return Ok(ToListItem(new RoomMatch(room, 0, 0, 0)));
        }

        [Authorize(Roles = "ChuTro")]
        [HttpGet("quan-ly")]
        public async Task<ActionResult<List<RoomListItemDto>>> QuanLy()
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            var danhSach = await _db.PhongTro
                .Where(p => p.ChuTroId == user.Id)
                .OrderByDescending(p => p.IsVip)
                .ToListAsync();

            var ids = danhSach.Select(p => p.Id).ToList();
            var sao = await _db.DanhGias
                .Where(d => ids.Contains(d.PhongTroId))
                .GroupBy(d => d.PhongTroId)
                .Select(g => new { g.Key, Avg = g.Average(d => d.Sao), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => (x.Avg, x.Count));

            return Ok(danhSach.Select(p =>
            {
                var (avg, count) = sao.TryGetValue(p.Id, out var v) ? v : (0d, 0);
                return ToListItem(new RoomMatch(p, 0, avg, count));
            }).ToList());
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPost("{id:int}/xac-nhan-cho-thue")]
        public async Task<IActionResult> XacNhanChoThue(int id)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            var room = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_YourRoomNotFound"]));

            room.SoNguoiDangO = Math.Max(room.SoNguoiDangO, room.SucChua > 0 ? room.SucChua : 1);
            room.DaChoThue = true;
            room.NguoiDatCocId = null;
            room.TienCoc = null;
            room.HanDatCoc = null;
            await _db.SaveChangesAsync();

            return Ok(new MessageResponse(Localizer["Api_MarkRentedDone"]));
        }

        [Authorize(Roles = "ChuTro")]
        [HttpPost("{id:int}/mo-lai")]
        public async Task<IActionResult> MoLai(int id)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            var room = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == id && p.ChuTroId == user.Id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_YourRoomNotFound"]));

            bool conSlotTruoc = PhongSlot.ConSlot(room);
            room.DaChoThue = false;
            room.SoNguoiDangO = 0;
            await _db.SaveChangesAsync();

            // Chủ mở lại bài đăng nghĩa là slot trống: báo cho người đang theo dõi.
            if (!conSlotTruoc)
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(room, user.Id);
            }

            return Ok(new MessageResponse(Localizer["Api_ReopenedRoom"]));
        }

        // ------------------------------- THEO DÕI BÀI ĐĂNG -------------------------------

        [Authorize]
        [HttpPost("{id:int}/theo-doi")]
        public async Task<IActionResult> TheoDoi(int id)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            if (!await _db.PhongTro.AnyAsync(p => p.Id == id))
                return NotFound(new ApiError(Localizer["Api_RoomNotFound"]));

            await _theoDoi.TheoDoiAsync(id, user.Id);
            return Ok(new MessageResponse(Localizer["Api_FollowRoomDone"]));
        }

        [Authorize]
        [HttpDelete("{id:int}/theo-doi")]
        public async Task<IActionResult> BoTheoDoi(int id)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            await _theoDoi.BoTheoDoiAsync(id, user.Id);
            return Ok(new MessageResponse(Localizer["Api_UnfollowRoomDone"]));
        }

        [Authorize]
        [HttpGet("theo-doi")]
        public async Task<ActionResult<List<RoomListItemDto>>> DanhSachTheoDoi()
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            var danhSach = await _theoDoi.DanhSachPhongTheoDoiAsync(user.Id);
            var dich = await _dich.TaoHamDichAsync(danhSach.SelectMany(p => new[] { p.MoTa, p.DiaChi }));
            var dangTheoDoi = danhSach.Select(p => p.Id).ToHashSet();

            return Ok(danhSach
                .Select(p => ToListItem(new RoomMatch(p, 0, 0, 0), dich, dangTheoDoi))
                .ToList());
        }

        [Authorize(Roles = "ChuTro")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Xoa(int id)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            var room = await _db.PhongTro.FindAsync(id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_RoomNotFound"]));
            if (room.ChuTroId != user.Id) return Forbid();

            _db.PhongTro.Remove(room);
            await _db.SaveChangesAsync();
            return Ok(new MessageResponse(Localizer["Api_RoomDeleted"]));
        }

        // ------------------------------- TIỆN ÍCH XUNG QUANH -------------------------------

        [AllowAnonymous]
        [HttpGet("{id:int}/tien-ich")]
        public async Task<ActionResult<AmenityListResponse>> TienIch(int id)
        {
            var danhSach = await _db.TienIchXungQuanh
                .Where(t => t.PhongTroId == id)
                .OrderBy(t => t.Loai)
                .ThenBy(t => t.KhoangCachMet)
                .ToListAsync();

            return Ok(new AmenityListResponse
            {
                DaQuet = danhSach.Count > 0,
                QuetNgay = danhSach.Count > 0 ? danhSach.Max(t => t.QuetNgay) : null,
                // Bảng chỉ lưu tiện ích chứ không lưu bán kính đã quét; app không
                // tự chọn bán kính nên vòng tròn luôn là mức mặc định của server.
                BanKinhMet = TienIchQuetService.BanKinhMacDinhMet,
                TienIch = danhSach.Select(ToAmenity).ToList()
            });
        }

        // Chủ trọ bấm "Quét tiện ích xung quanh" lúc đăng phòng (hoặc quét lại).
        // Chạy phía server chứ không cho app gọi thẳng Overpass: app Android gửi
        // request ngoài luồng sẽ bị nhà mạng chặn/chậm, và server mới là nơi giữ
        // kết quả vào database.
        [Authorize(Roles = "ChuTro,Admin")]
        [HttpPost("{id:int}/tien-ich/quet")]
        public async Task<ActionResult<AmenityListResponse>> QuetTienIch(int id, int? banKinhMet)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            var room = await _db.PhongTro.FirstOrDefaultAsync(p => p.Id == id);
            if (room == null) return NotFound(new ApiError(Localizer["Api_RoomNotFound"]));

            var roles = await _userManager.GetRolesAsync(user);
            if (room.ChuTroId != user.Id && !roles.Contains("Admin")) return Forbid();

            if (room.Latitude == null || room.Longitude == null)
            {
                return BadRequest(new ApiError(Localizer["Api_RoomHasNoLocation"]));
            }

            var banKinh = banKinhMet ?? TienIchQuetService.BanKinhMacDinhMet;
            var ketQua = await _quetTienIch.QuetAsync(
                room.Latitude.Value, room.Longitude.Value, banKinh);

            // Overpass đang bảo trì hoặc khu vực thật sự không có gì: giữ nguyên
            // snapshot cũ thay vì xóa sạch, để lần quét lỗi không làm mất dữ liệu.
            if (ketQua.Count == 0)
            {
                return StatusCode(503, new ApiError(Localizer["Api_AmenityScanFailed"]));
            }

            var cu = await _db.TienIchXungQuanh.Where(t => t.PhongTroId == id).ToListAsync();
            _db.TienIchXungQuanh.RemoveRange(cu);
            foreach (var tienIch in ketQua)
            {
                tienIch.PhongTroId = id;
                _db.TienIchXungQuanh.Add(tienIch);
            }
            await _db.SaveChangesAsync();

            return Ok(new AmenityListResponse
            {
                DaQuet = true,
                QuetNgay = DateTime.Now,
                BanKinhMet = banKinh,
                TienIch = ketQua.Select(ToAmenity).ToList()
            });
        }

        // ------------------------------- ĐÁNH GIÁ & BÁO CÁO -------------------------------

        [HttpPost("{id:int}/danh-gia")]
        public async Task<IActionResult> DanhGia(int id, [FromBody] CreateReviewRequest request)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            // Chỉ đánh giá được sau khi đã thuê và thanh toán xong (chống spam như web)
            var daThue = await _db.HoaDons.AnyAsync(h =>
                h.PhongTroId == id && h.NguoiThueId == user.Id &&
                h.LoaiHoaDon == "ThuePhong" && h.TrangThai == "HoanThanh");
            if (!daThue)
            {
                return BadRequest(new ApiError(Localizer["Api_ReviewAfterPaidOnly"]));
            }

            _db.DanhGias.Add(new DanhGia
            {
                PhongTroId = id,
                UserId = user.Id,
                Sao = request.Sao,
                NoiDung = request.NoiDung,
                NgayTao = DateTime.Now
            });
            await _db.SaveChangesAsync();

            return Ok(new MessageResponse(Localizer["Api_ThanksReview"]));
        }

        [HttpPost("{id:int}/bao-cao")]
        public async Task<IActionResult> BaoCao(int id, [FromBody] CreateReportRequest request)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_NoPermission"]));

            if (!await _db.PhongTro.AnyAsync(p => p.Id == id))
            {
                return NotFound(new ApiError(Localizer["Api_RoomNotFound"]));
            }

            _db.BaoCaos.Add(new BaoCao
            {
                PhongTroId = id,
                NguoiBaoCaoId = user.Id,
                LyDo = request.LyDo,
                ChiTiet = request.ChiTiet ?? "",
                NgayBaoCao = DateTime.Now,
                DaXuLy = false
            });
            await _db.SaveChangesAsync();

            return Ok(new MessageResponse(Localizer["Api_ReportRoomSent"]));
        }

        // ------------------------------- PHÒNG SINH VIÊN ĐÃ THUÊ -------------------------------

        [Authorize(Roles = "SinhVien")]
        [HttpGet("phong-da-thue")]
        public async Task<ActionResult<List<InvoiceDto>>> PhongDaThue()
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();
            if (user.TrangThaiKhoa) return StatusCode(403, new ApiError(Localizer["Api_AccountLocked"]));

            var hoaDon = await _db.HoaDons
                .Include(h => h.PhongTro).ThenInclude(p => p.ChuTro)
                .Where(h => h.NguoiThueId == user.Id)
                .OrderByDescending(h => h.NgayGiaoDich)
                .ToListAsync();

            return Ok(hoaDon.Select(ToInvoice).ToList());
        }

        // ================================ TIỆN ÍCH NỘI BỘ ================================

        internal static InvoiceDto ToInvoice(HoaDon h) => new()
        {
            Id = h.Id,
            PhongTroId = h.PhongTroId,
            TenPhong = h.PhongTro?.MoTa,
            DiaChiPhong = h.PhongTro?.DiaChi,
            ChuTro = h.PhongTro?.ChuTro?.HoTen ?? h.PhongTro?.ChuTro?.UserName,
            TongTien = h.TongTien,
            TienHoaHong = h.TienHoaHong,
            TienChuTroNhan = h.TienChuTroNhan,
            NgayGiaoDich = h.NgayGiaoDich,
            LoaiHoaDon = h.LoaiHoaDon,
            TrangThai = h.TrangThai
        };

        private async Task<AppUser?> CurrentUserAsync()
            => await _userManager.FindByIdAsync(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "");

        private async Task<AppUser?> TryCurrentUserAsync()
            => User.Identity?.IsAuthenticated == true ? await CurrentUserAsync() : null;

        // Phòng đang bị giữ chỗ nhưng quá hạn thì nhả ra cho người khác (giống trang Details của web)
        private async Task XoaCocHetHanAsync(PhongTro room)
        {
            if (string.IsNullOrEmpty(room.NguoiDatCocId) || room.HanDatCoc == null || room.HanDatCoc.Value >= DateTime.Now)
                return;

            bool conSlotTruoc = PhongSlot.ConSlot(room);
            var nguoiDaCoc = room.NguoiDatCocId;
            room.NguoiDatCocId = null;
            room.TienCoc = null;
            room.HanDatCoc = null;
            await _db.SaveChangesAsync();

            // Slot vừa trống lại: báo cho những người đang theo dõi bài đăng này.
            if (!conSlotTruoc)
            {
                await _theoDoi.BaoCoiKhiCoSlotAsync(room, nguoiDaCoc);
            }
        }

        private static List<string> TachAnh(string? hinhAnh) => string.IsNullOrEmpty(hinhAnh)
            ? new List<string>()
            : hinhAnh.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Select(t => "images/" + t)
                     .ToList();

        // App gửi "KyTucXa"/"PhongRieng" (hoặc không gửi). Giá trị lạ hiểu là phòng
        // riêng chứ không từ chối cả bài đăng.
        private static LoaiHinhPhong ParseLoaiHinh(string? giaTri) =>
            Enum.TryParse<LoaiHinhPhong>(giaTri, ignoreCase: true, out var loaiHinh)
                ? loaiHinh
                : LoaiHinhPhong.PhongRieng;

        private static AmenityDto ToAmenity(TienIchXungQuanh t) => new()
        {
            Loai = t.Loai,
            Ten = t.Ten,
            ViDo = t.ViDo,
            KinhDo = t.KinhDo,
            KhoangCachMet = t.KhoangCachMet
        };

        private RoomListItemDto ToListItem(RoomMatch match, Func<string?, string>? dich = null,
            HashSet<int>? dangTheoDoi = null)
        {
            var p = match.PhongTro;
            Func<string?, string> layBanDich = dich ?? (nguyenVan => nguyenVan ?? "");
            return new RoomListItemDto
            {
                Id = p.Id,
                MoTa = layBanDich(p.MoTa),
                Gia = p.Gia,
                GiaDien = p.GiaDien,
                GiaNuoc = p.GiaNuoc,
                DiaChi = layBanDich(p.DiaChi),
                Anh = TachAnh(p.HinhAnh),
                Latitude = p.Latitude,
                Longitude = p.Longitude,
                IsVip = p.IsVip,
                DaChoThue = p.DaChoThue,
                CoNhaVeSinh = p.CoNhaVeSinh,
                CoBanCong = p.CoBanCong,
                ChieuDai = p.ChieuDai,
                ChieuRong = p.ChieuRong,
                NgayHetHan = p.NgayHetHan,
                SoNgayGiuPhong = p.SoNgayGiuPhong,
                LoaiHinh = p.LoaiHinh.ToString(),
                SucChua = p.SucChua > 0 ? p.SucChua : 1,
                SoNguoiDangO = p.SoNguoiDangO,
                DangGiuCoc = PhongSlot.LaDangGiuCoc(p),
                KhoangCach = Math.Round(match.KhoangCach, 2),
                TrungBinhSao = Math.Round(match.TrungBinhSao, 1),
                SoDanhGia = match.SoDanhGia,
                ChuTroId = p.ChuTroId,
                TenChuTro = p.ChuTro?.HoTen ?? p.ChuTro?.UserName,
                TrangThai = PhongSlot.TrangThai(p),
                ConSlot = PhongSlot.ConSlot(p),
                DaTheoDoi = dangTheoDoi != null && dangTheoDoi.Contains(p.Id)
            };
        }

        // Tập bài đăng người đang gọi theo dõi; khách chưa đăng nhập nhận tập rỗng nên
        // danh sách vẫn không phải truy vấn thêm bảng theo dõi.
        private async Task<HashSet<int>> DangTheoDoiCua(IEnumerable<RoomMatch> ketQua)
        {
            var user = await TryCurrentUserAsync();
            if (user == null) return new HashSet<int>();
            return await _theoDoi.CacPhongDangTheoDoiAsync(user.Id, ketQua.Select(k => k.PhongTro.Id));
        }
        // Trả về khóa resx chứ không phải chữ Việt: người dùng bật English vẫn nhận
        // được danh sách trường thiếu bằng tiếng Anh.
        private static List<string> LayThongTinCaNhanConThieu(AppUser user)
        {
            var thieu = new List<string>();
            if (string.IsNullOrWhiteSpace(user.HoTen))
                thieu.Add("FullName");
            if (string.IsNullOrWhiteSpace(user.PhoneNumber))
                thieu.Add("PhoneNumber");
            if (string.IsNullOrWhiteSpace(user.DiaChi))
                thieu.Add("Address");
            if (!user.NgaySinh.HasValue)
                thieu.Add("DateOfBirth");
            if (string.IsNullOrWhiteSpace(user.Avatar) || user.Avatar.Contains("default"))
                thieu.Add("Avatar");
            return thieu;
        }
    }
}