using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.EntityFrameworkCore;

namespace Do_an_co_so.Services
{
    // Biến một địa chỉ chủ trọ gõ thành tọa độ để app tự ghim kim, không phải mò
    // trên bản đồ. Nguồn dữ liệu là Nominatim (OpenStreetMap) — cùng nguồn với tile
    // bản đồ và tiện ích xung quanh nên không cần API key.
    //
    // Cách tìm bám theo nút "Tìm vị trí" của web (Views/PhongTro/Create.cshtml):
    // thử cả địa chỉ có số nhà trước, không thấy thì bỏ số nhà, chỉ tìm phường/quận.
    // Kết quả lưu vào bảng DiaChiToaDos vì Nominatim công khai chỉ cho phép tối đa
    // 1 request/giây; lần đăng sau đọc cache, vừa nhanh vừa không vi phạm chính sách.
    //
    // Mọi lỗi mạng đều trả null chứ không ném exception: chủ trọ vẫn bấm nút chọn
    // vị trí thủ công được khi Nominatim đang bảo trì.
    public class TimViTriService
    {
        private const string MayChu = "https://nominatim.openstreetmap.org/search";

        // Địa chỉ cũ hơn mức này được tra lại, phòng khi OSM bổ sung số nhà.
        private const int TuoiCacheNgay = 180;

        // Nominatim giới hạn 1 request/giây cho một client, nên các request gọi
        // song song phải xếp hàng thay vì cùng bắn đi.
        private static readonly SemaphoreSlim ChiMotRequest = new(1, 1);

        // Bỏ các phần chú thích trong ngoặc đơn như web làm, vd "123 Lê Lợi (hẻm 45)".
        private static readonly Regex PhayTrongNgoac = new(@"\s*\([^)]*\)", RegexOptions.Compiled);

        private static readonly Regex SoDauChuoi = new(@"^\s*\d+\s*[A-Za-z]?\s*[-,]?\s*", RegexOptions.Compiled);

        // Cấp địa chỉ gần nhất tới xa nhất, dùng để đặt tên khu vực cho chủ trọ dễ hiểu.
        private static readonly string[] CacCapDiaChi =
        {
            "house_number", "road", "neighbourhood", "suburb", "quarter", "village",
            "town", "city_district", "county", "municipality", "city"
        };

        private readonly IHttpClientFactory _httpFactory;
        private readonly ApplicationDbContext _db;
        private readonly ILogger<TimViTriService> _logger;

        public TimViTriService(IHttpClientFactory httpFactory, ApplicationDbContext db,
            ILogger<TimViTriService> logger)
        {
            _httpFactory = httpFactory;
            _db = db;
            _logger = logger;
        }

        /// <summary>
        /// Địa chỉ -> tọa độ, hoặc null khi chuỗi quá ngắn / không tìm thấy / mạng lỗi.
        /// </summary>
        public async Task<DiaChiToaDo?> TimAsync(string? diaChi)
        {
            var daChuanHoa = ChuanHoa(diaChi);
            if (daChuanHoa.Length < 5) return null;

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(daChuanHoa)));
            var daLuu = await _db.DiaChiToaDos.FirstOrDefaultAsync(d => d.MaHash == hash);
            if (daLuu != null && (DateTime.Now - daLuu.NgayTao).TotalDays < TuoiCacheNgay)
                return daLuu;

            var ketQua = await TimQuaNominatimAsync(daChuanHoa);
            if (ketQua == null) return null;

            ketQua.MaHash = hash;
            ketQua.DiaChiGoc = daChuanHoa;

            if (daLuu != null) _db.DiaChiToaDos.Remove(daLuu);
            _db.DiaChiToaDos.Add(ketQua);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                // Hai chủ trọ cùng gõ một địa chỉ: người ghi sau chỉ bỏ cache,
                // tọa độ vẫn trả về đúng nên không ảnh hưởng việc ghim.
                _logger.LogWarning(ex, "Không lưu được cache tọa độ cho địa chỉ");
                _db.ChangeTracker.Clear();
            }

            return ketQua;
        }

        private static string ChuanHoa(string? diaChi) =>
            Regex.Replace(PhayTrongNgoac.Replace(diaChi ?? "", " "), @"\s+", " ").Trim();

        private async Task<DiaChiToaDo?> TimQuaNominatimAsync(string diaChiDayDu)
        {
            // Lần 1 nguyên văn (có số nhà), lần 2 lùi một cấp: bỏ số nhà để tìm
            // đường hoặc phường. Chuỗi nào giống nhau thì chỉ gọi một lần.
            foreach (var (truongThinh, thu) in CacTruongThinh(diaChiDayDu).Select((s, i) => (s, i)))
            {
                var ketQua = await GoiAsync(truongThinh);
                if (ketQua == null) continue;

                // Kết quả là một đơn vị hành chính (phường/quận/thành phố) thì kim chỉ
                // nằm giữa khu vực, chủ trọ vẫn phải kéo lại cho đúng nhà.
                ketQua.ChinhXac = thu == 0 && !LaDonViHanhChanh(ketQua.LoaiKetQua);
                return ketQua;
            }

            return null;
        }

        private static IEnumerable<string> CacTruongThinh(string diaChi)
        {
            yield return diaChi;

            var dauPhay = diaChi.IndexOf(',');
            var boSoNha = dauPhay >= 0
                ? diaChi[(dauPhay + 1)..].Trim()
                : SoDauChuoi.Replace(diaChi, "").Trim();
            if (boSoNha.Length >= 5 && boSoNha != diaChi) yield return boSoNha;
        }

        private static bool LaDonViHanhChanh(string? loai) =>
            string.Equals(loai, "administrative", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(loai, "boundary", StringComparison.OrdinalIgnoreCase);

        private async Task<DiaChiToaDo?> GoiAsync(string truongThinh)
        {
            try
            {
                await ChiMotRequest.WaitAsync();

                var client = _httpFactory.CreateClient("nominatim");
                var url = $"{MayChu}?format=jsonv2&limit=1&addressdetails=1&countrycodes=vn" +
                          $"&q={Uri.EscapeDataString(truongThinh)}";

                using var resp = await client.GetAsync(url);
                if (resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                    _logger.LogWarning("Nominatim chặn vì gửi quá nhiều request");
                else if (!resp.IsSuccessStatusCode)
                    _logger.LogWarning("Nominatim trả {MaThongBao}", (int)resp.StatusCode);
                if (!resp.IsSuccessStatusCode) return null;

                await using var stream = await resp.Content.ReadAsStreamAsync();
                using var root = await JsonDocument.ParseAsync(stream);
                if (root.RootElement.ValueKind != JsonValueKind.Array ||
                    root.RootElement.GetArrayLength() == 0) return null;

                var diem = root.RootElement[0];
                if (!double.TryParse(LayChu(diem, "lat"), NumberStyles.Float, CultureInfo.InvariantCulture, out var viDo) ||
                    !double.TryParse(LayChu(diem, "lon"), NumberStyles.Float, CultureInfo.InvariantCulture, out var kinhDo))
                    return null;

                var address = diem.TryGetProperty("address", out var a) ? a : default;
                return new DiaChiToaDo
                {
                    Latitude = viDo,
                    Longitude = kinhDo,
                    LoaiKetQua = LayChu(diem, "type") ?? LayChu(diem, "addresstype"),
                    TenKhuVuc = TenKhuVucCua(address)
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Phân tích địa chỉ qua Nominatim thất bại");
                return null;
            }
            finally
            {
                ChiMotRequest.Release();
            }
        }

        private static string? LayChu(JsonElement obj, string ten) =>
            obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(ten, out var giaTri) && giaTri.ValueKind == JsonValueKind.String
                ? giaTri.GetString()
                : null;

        private static string TenKhuVucCua(JsonElement address)
        {
            if (address.ValueKind != JsonValueKind.Object) return "";

            var cacCap = new List<string>();
            foreach (var cap in CacCapDiaChi)
            {
                var giaTri = LayChu(address, cap);
                if (!string.IsNullOrWhiteSpace(giaTri) && !cacCap.Contains(giaTri)) cacCap.Add(giaTri);
                if (cacCap.Count == 2) break;
            }

            var ten = string.Join(", ", cacCap);
            return ten.Length > 300 ? ten[..300] : ten;
        }
    }
}
