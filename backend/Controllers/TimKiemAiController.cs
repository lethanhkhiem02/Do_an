using Do_an_co_so.Models;
using Do_an_co_so.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Do_an_co_so.Controllers
{
    /// <summary>
    /// Tìm phòng bằng mô tả tự nhiên trên web: người dùng viết nhu cầu, AI bóc tách
    /// tiêu chí rồi truy vấn đúng như app đang làm qua api/phong-tro/ai-search.
    /// </summary>
    [AllowAnonymous]
    public class TimKiemAiController : Controller
    {
        private readonly AiRoomSearchService _aiSearch;
        private readonly NoiDungDichService _dich;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public TimKiemAiController(
            AiRoomSearchService aiSearch,
            NoiDungDichService dich,
            IStringLocalizer<SharedResource> localizer)
        {
            _aiSearch = aiSearch;
            _dich = dich;
            _localizer = localizer;
        }

        public async Task<IActionResult> Index(string? moTa)
        {
            var model = new AiTimKiemViewModel { MoTa = moTa?.Trim() ?? "" };
            if (string.IsNullOrWhiteSpace(model.MoTa)) return View(model);

            try
            {
                var ketQua = await _aiSearch.SearchAsync(model.MoTa);

                // Tiêu chí và câu thông báo server viết bằng tiếng Việt; mô tả + địa chỉ
                // phòng do chủ trọ nhập nên bản EN phải qua máy dịch.
                var dich = await _dich.TaoHamDichAsync(ketQua.CacTieuChi
                    .Append(ketQua.ThongBao)
                    .Concat(ketQua.Matches.SelectMany(k => new string?[] { k.PhongTro.MoTa, k.PhongTro.DiaChi })));

                model.ThongBao = dich(ketQua.ThongBao);
                model.CacTieuChi = ketQua.CacTieuChi.Select(dich).ToList();
                model.KetQua = ketQua.Matches.Select(k => new AiKetQuaPhong
                {
                    PhongTroId = k.PhongTro.Id,
                    TenPhong = dich(k.PhongTro.MoTa),
                    DiaChi = dich(k.PhongTro.DiaChi),
                    Gia = k.PhongTro.Gia,
                    Anh = AnhDaiDien(k.PhongTro),
                    KhoangCach = k.KhoangCach,
                    TrungBinhSao = k.TrungBinhSao,
                    SoDanhGia = k.SoDanhGia,
                }).ToList();
            }
            catch (Exception)
            {
                model.Loi = _localizer["AiSearchUnavailable"].Value;
            }

            return View(model);
        }

        private static string? AnhDaiDien(PhongTro p)
        {
            if (string.IsNullOrWhiteSpace(p.HinhAnh)) return null;
            var dauTien = p.HinhAnh.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (dauTien == null) return null;
            return dauTien.StartsWith("images/") ? dauTien : "images/" + dauTien;
        }
    }
}
