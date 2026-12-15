using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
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
    [Route("api/oghep")]
    [Authorize]
    public class OGhepApiController : ApiControllerBase
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<AppUser> _userManager;
        private readonly NoiDungDichService _dich;

        public OGhepApiController(
            ApplicationDbContext db,
            UserManager<AppUser> userManager,
            NoiDungDichService dich,
            IStringLocalizer<SharedResource> localizer) : base(localizer)
        {
            _db = db;
            _userManager = userManager;
            _dich = dich;
        }

        /// <summary>
        /// GET /api/oghep/my-profile
        /// Lấy hồ sơ ở ghép của người dùng đang đăng nhập
        /// </summary>
        [HttpGet("my-profile")]
        public async Task<ActionResult<HoSoOGhepDto?>> GetMyProfile()
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            var hoSo = await _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .FirstOrDefaultAsync(h => h.UserId == user.Id);

            if (hoSo == null)
            {
                return Ok(null);
            }

            return Ok(new HoSoOGhepDto
            {
                Id = hoSo.Id,
                UserId = hoSo.UserId,
                GioGiacSinhHoat = hoSo.GioGiacSinhHoat,
                GioiTinhUuTien = hoSo.GioiTinhUuTien,
                CoNauAn = hoSo.CoNauAn,
                CoNuoiPet = hoSo.CoNuoiPet,
                KhongHutThuoc = hoSo.KhongHutThuoc,
                UaSachSe = hoSo.UaSachSe,
                NganSachToiDa = hoSo.NganSachToiDa,
                KhuVucMongMuon = hoSo.KhuVucMongMuon,
                DaCoPhong = hoSo.DaCoPhong,
                PhongTroId = hoSo.PhongTroId,
                DiaChiPhongHienTai = hoSo.DiaChiPhongHienTai,
                GiaChiaMoiNguoi = hoSo.GiaChiaMoiNguoi,
                ThoiGianDonVao = hoSo.ThoiGianDonVao,
                PhongTro = OGhepMatcher.TomTatPhong(hoSo.PhongTro),
                MoTaThem = hoSo.MoTaThem,
                DangTimBan = hoSo.DangTimBan,
                NgayCapNhat = hoSo.NgayCapNhat,
                HoTen = user.HoTen,
                Avatar = user.Avatar,
                PhoneNumber = user.PhoneNumber
            });
        }

        /// <summary>
        /// POST /api/oghep/my-profile
        /// Tạo mới hoặc cập nhật hồ sơ ở ghép của người dùng hiện tại
        /// </summary>
        [HttpPost("my-profile")]
        public async Task<ActionResult<HoSoOGhepDto>> UpdateMyProfile([FromBody] HoSoOGhepRequest request)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            // Kiểm tra phòng trọ hợp lệ nếu có truyền PhongTroId
            int? validPhongTroId = null;
            if (request.DaCoPhong && request.PhongTroId.HasValue && request.PhongTroId.Value > 0)
            {
                var roomExists = await _db.PhongTro.AnyAsync(p => p.Id == request.PhongTroId.Value);
                if (roomExists)
                {
                    validPhongTroId = request.PhongTroId.Value;
                }
            }

            var hoSo = await _db.HoSoOGheps.FirstOrDefaultAsync(h => h.UserId == user.Id);

            if (hoSo == null)
            {
                hoSo = new HoSoOGhep
                {
                    UserId = user.Id,
                    GioGiacSinhHoat = request.GioGiacSinhHoat.Trim(),
                    GioiTinhUuTien = string.IsNullOrWhiteSpace(request.GioiTinhUuTien) ? "Không yêu cầu" : request.GioiTinhUuTien.Trim(),
                    CoNauAn = request.CoNauAn,
                    CoNuoiPet = request.CoNuoiPet,
                    KhongHutThuoc = request.KhongHutThuoc,
                    UaSachSe = request.UaSachSe,
                    NganSachToiDa = request.NganSachToiDa,
                    KhuVucMongMuon = request.KhuVucMongMuon.Trim(),
                    DaCoPhong = request.DaCoPhong,
                    PhongTroId = validPhongTroId,
                    DiaChiPhongHienTai = request.DiaChiPhongHienTai?.Trim(),
                    GiaChiaMoiNguoi = request.GiaChiaMoiNguoi,
                    ThoiGianDonVao = request.ThoiGianDonVao?.Trim(),
                    MoTaThem = request.MoTaThem?.Trim(),
                    DangTimBan = request.DangTimBan,
                    NgayCapNhat = DateTime.Now
                };
                _db.HoSoOGheps.Add(hoSo);
            }
            else
            {
                hoSo.GioGiacSinhHoat = request.GioGiacSinhHoat.Trim();
                hoSo.GioiTinhUuTien = string.IsNullOrWhiteSpace(request.GioiTinhUuTien) ? "Không yêu cầu" : request.GioiTinhUuTien.Trim();
                hoSo.CoNauAn = request.CoNauAn;
                hoSo.CoNuoiPet = request.CoNuoiPet;
                hoSo.KhongHutThuoc = request.KhongHutThuoc;
                hoSo.UaSachSe = request.UaSachSe;
                hoSo.NganSachToiDa = request.NganSachToiDa;
                hoSo.KhuVucMongMuon = request.KhuVucMongMuon.Trim();
                hoSo.DaCoPhong = request.DaCoPhong;
                hoSo.PhongTroId = validPhongTroId;
                hoSo.DiaChiPhongHienTai = request.DiaChiPhongHienTai?.Trim();
                hoSo.GiaChiaMoiNguoi = request.GiaChiaMoiNguoi;
                hoSo.ThoiGianDonVao = request.ThoiGianDonVao?.Trim();
                hoSo.MoTaThem = request.MoTaThem?.Trim();
                hoSo.DangTimBan = request.DangTimBan;
                hoSo.NgayCapNhat = DateTime.Now;
            }

            await _db.SaveChangesAsync();

            PhongTro? linkedRoom = null;
            if (hoSo.PhongTroId.HasValue)
            {
                linkedRoom = await _db.PhongTro.AsNoTracking().FirstOrDefaultAsync(p => p.Id == hoSo.PhongTroId.Value);
            }

            return Ok(new HoSoOGhepDto
            {
                Id = hoSo.Id,
                UserId = hoSo.UserId,
                GioGiacSinhHoat = hoSo.GioGiacSinhHoat,
                GioiTinhUuTien = hoSo.GioiTinhUuTien,
                CoNauAn = hoSo.CoNauAn,
                CoNuoiPet = hoSo.CoNuoiPet,
                KhongHutThuoc = hoSo.KhongHutThuoc,
                UaSachSe = hoSo.UaSachSe,
                NganSachToiDa = hoSo.NganSachToiDa,
                KhuVucMongMuon = hoSo.KhuVucMongMuon,
                DaCoPhong = hoSo.DaCoPhong,
                PhongTroId = hoSo.PhongTroId,
                DiaChiPhongHienTai = hoSo.DiaChiPhongHienTai,
                GiaChiaMoiNguoi = hoSo.GiaChiaMoiNguoi,
                ThoiGianDonVao = hoSo.ThoiGianDonVao,
                PhongTro = OGhepMatcher.TomTatPhong(linkedRoom),
                MoTaThem = hoSo.MoTaThem,
                DangTimBan = hoSo.DangTimBan,
                NgayCapNhat = hoSo.NgayCapNhat,
                HoTen = user.HoTen,
                Avatar = user.Avatar,
                PhoneNumber = user.PhoneNumber
            });
        }

        /// <summary>
        /// GET /api/oghep/danh-sach-phong
        /// Tra cứu nhanh danh sách phòng trọ trên hệ thống để người dùng liên kết vào hồ sơ ở ghép
        /// </summary>
        [HttpGet("danh-sach-phong")]
        public async Task<ActionResult<List<PhongTroSummaryDto>>> GetDanhSachPhong([FromQuery] string? q)
        {
            var query = _db.PhongTro.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var kw = q.Trim().ToLower();
                query = query.Where(p => p.MoTa.ToLower().Contains(kw) || p.DiaChi.ToLower().Contains(kw));
            }

            var rooms = await query
                .OrderByDescending(p => p.Id)
                .Take(25)
                .ToListAsync();

            return Ok(rooms.Select(OGhepMatcher.TomTatPhong).Where(s => s != null).ToList());
        }

        /// <summary>
        /// GET /api/oghep/goi-y
        /// Gợi ý tìm bạn ở ghép với thuật toán tương thích bổ trợ thực tế và hỗ trợ lọc linh hoạt
        /// </summary>
        [HttpGet("goi-y")]
        public async Task<ActionResult<List<GoiYOGhepDto>>> GetGoiY(
            [FromQuery] string? loaiNhuCau,
            [FromQuery] string? khuVuc,
            [FromQuery] decimal? giaToiDa)
        {
            var user = await CurrentUserAsync();
            if (user == null) return Unauthorized();

            // Hồ sơ của chính user đang đăng nhập
            var myProfile = await _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.PhongTro)
                .FirstOrDefaultAsync(h => h.UserId == user.Id);

            // Query các hồ sơ khác đang tìm bạn (DangTimBan == true, loại trừ chính user)
            var query = _db.HoSoOGheps
                .AsNoTracking()
                .Include(h => h.User)
                .Include(h => h.PhongTro)
                .Where(h => h.UserId != user.Id && h.DangTimBan);

            // 1. Lọc theo loại nhu cầu: all | da_co_phong | chua_co_phong
            if (!string.IsNullOrWhiteSpace(loaiNhuCau))
            {
                var loai = loaiNhuCau.Trim().ToLowerInvariant();
                if (loai == "da_co_phong")
                {
                    query = query.Where(h => h.DaCoPhong);
                }
                else if (loai == "chua_co_phong")
                {
                    query = query.Where(h => !h.DaCoPhong);
                }
            }

            // 2. Lọc theo khu vực
            if (!string.IsNullOrWhiteSpace(khuVuc))
            {
                var kv = khuVuc.Trim().ToLower();
                query = query.Where(h =>
                    h.KhuVucMongMuon.ToLower().Contains(kv) ||
                    (h.DiaChiPhongHienTai != null && h.DiaChiPhongHienTai.ToLower().Contains(kv)) ||
                    (h.PhongTro != null && h.PhongTro.DiaChi.ToLower().Contains(kv)));
            }

            // 3. Lọc theo giá tối đa
            if (giaToiDa.HasValue && giaToiDa.Value > 0)
            {
                var maxGia = giaToiDa.Value;
                query = query.Where(h =>
                    (h.DaCoPhong && ((h.GiaChiaMoiNguoi ?? h.NganSachToiDa) <= maxGia)) ||
                    (!h.DaCoPhong && h.NganSachToiDa <= maxGia));
            }

            var otherProfiles = await query.ToListAsync();

            // Một công thức chấm điểm duy nhất cho cả web lẫn app: controller này từng
            // chép lại nguyên thuật toán của OGhepMatcher, sửa phía web là điểm trong app lệch theo.
            var ketQua = OGhepMatcher.GoiY(myProfile, otherProfiles);
            await OGhepMatcher.DichNoiDungAsync(_dich, ketQua);
            return Ok(ketQua);
        }

        private async Task<AppUser?> CurrentUserAsync()
            => await _userManager.FindByIdAsync(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "");
    }
}
