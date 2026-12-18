using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Do_an_co_so.Api.Dtos;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Do_an_co_so.Services
{
    public record AiRoomSearchResult(
        List<RoomMatch> Matches,
        List<string> CacTieuChi,
        string ThongBao,
        bool UsedFallback,
        string Intent = "search",
        List<string>? GoiY = null,
        string? LyDoCaNhanHoa = null,
        string? LastTruongKey = null,
        List<string>? LastKhuVuc = null);

    /// <summary>
    /// Phân tích mô tả tự nhiên bằng Gemini 2.5 Flash (kèm fallback regex/từ khóa tiếng Việt)
    /// rồi truy vấn PhongTro theo cơ chế 3 tầng (lọc vô nghĩa -> khớp chính xác -> nới lỏng thông minh).
    /// </summary>
    public class AiRoomSearchService
    {
        private static readonly CultureInfo ViCulture = new("vi-VN");

        private const string ThongBaoKhongHopLe =
            "Chưa nhận diện được tiêu chí tìm phòng cụ thể từ mô tả của bạn. Dưới đây là các phòng nổi bật gợi ý:";

        private const string ThongBaoNoiLong =
            "Không có phòng khớp 100% mọi tiêu chí, hệ thống gợi ý các phòng gần nhất với nhu cầu của bạn:";

        // Danh sách quận/khu vực/viết tắt phổ biến tại TP.HCM dùng cho fallback và chuẩn hóa địa chỉ.
        private static readonly (string Pattern, string TenChuan)[] KhuVucPatterns =
        {
            (@"\b(khu\s*cong\s*nghe\s*cao|kcnc)\b", "Khu Công Nghệ Cao"),
            (@"\b(thu\s*duc|td|lang\s*dai\s*hoc|linh\s*trung|linh\s*chieu|linh\s*tay|truong\s*tho|hiep\s*binh|hiep\s*phu|tang\s*nhon\s*phu|vo\s*van\s*ngan|hoang\s*dieu\s*2|cho\s*thu\s*duc|kha\s*van\s*can)\b", "Thủ Đức"),
            (@"\b(binh\s*thanh|bt|dien\s*bien\s*phu|ung\s*van\s*khiem|xo\s*viet\s*nghe\s*tinh|nguyen\s*gia\s*tri)\b", "Bình Thạnh"),
            (@"\b(go\s*vap|gv|nguyen\s*van\s*bao)\b", "Gò Vấp"),
            (@"\b(tan\s*binh)\b", "Tân Bình"),
            (@"\b(tan\s*phu)\b", "Tân Phú"),
            (@"\b(phu\s*nhuan)\b", "Phú Nhuận"),
            (@"\b(binh\s*tan)\b", "Bình Tân"),
            (@"\b(nha\s*be)\b", "Nhà Bè"),
            (@"\b(binh\s*chanh)\b", "Bình Chánh"),
            (@"\b(hoc\s*mon)\b", "Hóc Môn"),
            (@"\b(cu\s*chi)\b", "Củ Chi"),
            (@"\b(can\s*gio)\b", "Cần Giờ"),
            (@"\b(?:quan|q\.?)\s*12\b", "Quận 12"),
            (@"\b(?:quan|q\.?)\s*11\b", "Quận 11"),
            (@"\b(?:quan|q\.?)\s*10\b", "Quận 10"),
            (@"\b(?:quan|q\.?)\s*9\b", "Quận 9"),
            (@"\b(?:quan|q\.?)\s*8\b", "Quận 8"),
            (@"\b(?:quan|q\.?)\s*7\b", "Quận 7"),
            (@"\b(?:quan|q\.?)\s*6\b", "Quận 6"),
            (@"\b(?:quan|q\.?)\s*5\b", "Quận 5"),
            (@"\b(?:quan|q\.?)\s*4\b", "Quận 4"),
            (@"\b(?:quan|q\.?)\s*3\b", "Quận 3"),
            (@"\b(?:quan|q\.?)\s*2\b", "Quận 2"),
            (@"\b(?:quan|q\.?)\s*1\b", "Quận 1"),
        };

        // Ánh xạ trường đại học -> ID trường, danh sách khu vực chuẩn và từ khóa địa danh tương ứng.
        private static readonly (string Keyword, string[] SchoolIds, string[] DefaultAreas, string[] AreaAliases)[] TruongMappings =
        {
            ("hutech", new[] { "hutech_dbp", "hutech_uvk", "hutech_td" }, new[] { "Bình Thạnh", "Thủ Đức", "Quận 9" }, new[] { "binh thanh", "thu duc", "quan 9", "khu cong nghe cao", "dien bien phu", "ung van khiem" }),
            ("van lang", new[] { "vlu_cs2", "vlu_cs3" }, new[] { "Bình Thạnh", "Gò Vấp" }, new[] { "binh thanh", "go vap" }),
            ("hong bang", new[] { "hiu" }, new[] { "Bình Thạnh" }, new[] { "binh thanh" }),
            ("giao thong van tai", new[] { "gtvt" }, new[] { "Bình Thạnh" }, new[] { "binh thanh" }),
            ("ngoai thuong", new[] { "ftu2" }, new[] { "Bình Thạnh" }, new[] { "binh thanh" }),
            ("uef", new[] { "uef" }, new[] { "Bình Thạnh" }, new[] { "binh thanh" }),
            ("su pham ky thuat", new[] { "spkt" }, new[] { "Thủ Đức" }, new[] { "thu duc", "vo van ngan" }),
            ("spkt", new[] { "spkt" }, new[] { "Thủ Đức" }, new[] { "thu duc", "vo van ngan" }),
            ("nong lam", new[] { "nlu" }, new[] { "Thủ Đức" }, new[] { "thu duc" }),
            ("uit", new[] { "uit" }, new[] { "Thủ Đức" }, new[] { "thu duc", "lang dai hoc" }),
            ("cong nghe thong tin", new[] { "uit" }, new[] { "Thủ Đức" }, new[] { "thu duc", "lang dai hoc" }),
            ("ngan hang", new[] { "buh" }, new[] { "Thủ Đức" }, new[] { "thu duc" }),
            ("kinh te luat", new[] { "uel" }, new[] { "Thủ Đức" }, new[] { "thu duc", "lang dai hoc" }),
            ("uel", new[] { "uel" }, new[] { "Thủ Đức" }, new[] { "thu duc", "lang dai hoc" }),
            ("fpt", new[] { "fpt_hcm" }, new[] { "Thủ Đức", "Quận 9", "Khu Công Nghệ Cao" }, new[] { "thu duc", "quan 9", "khu cong nghe cao" }),
            ("cong nghiep", new[] { "iuh" }, new[] { "Gò Vấp" }, new[] { "go vap", "nguyen van bao" }),
            ("iuh", new[] { "iuh" }, new[] { "Gò Vấp" }, new[] { "go vap", "nguyen van bao" }),
            ("ueh", new[] { "ueh_q3" }, new[] { "Quận 3" }, new[] { "quan 3" }),
            ("kien truc", new[] { "uah" }, new[] { "Quận 3" }, new[] { "quan 3" }),
            ("hoa sen", new[] { "hsu" }, new[] { "Quận 1" }, new[] { "quan 1" }),
            ("ton duc thang", new[] { "tdt" }, new[] { "Quận 7" }, new[] { "quan 7" }),
            ("tdtu", new[] { "tdt" }, new[] { "Quận 7" }, new[] { "quan 7" }),
            ("rmit", new[] { "rmit" }, new[] { "Quận 7" }, new[] { "quan 7" }),
            ("bach khoa", new[] { "hcmut_q10", "hcmut_td" }, new[] { "Quận 10", "Thủ Đức" }, new[] { "quan 10", "thu duc" }),
            ("huflit", new[] { "huflit" }, new[] { "Quận 10" }, new[] { "quan 10" }),
            ("huit", new[] { "huit" }, new[] { "Tân Phú" }, new[] { "tan phu" }),
            ("cong thuong", new[] { "huit" }, new[] { "Tân Phú" }, new[] { "tan phu" }),
            ("cao thang", new[] { "caothang" }, new[] { "Quận 1" }, new[] { "quan 1" }),
        };

        // Thứ tự ưu tiên cụm dài trước để tránh trích xuất trùng lặp (VD: "giờ giấc tự do" vs "tự do").
        private static readonly string[] ExtraAmenityKeywords =
        {
            "không chung chủ", "giờ giấc tự do", "gần chợ", "full nội thất",
            "máy giặt", "tủ lạnh", "nội thất", "cửa sổ", "thang máy",
            "tự do", "an ninh", "wifi", "kệ bếp", "nấu ăn",
            "thú cưng", "nuôi mèo", "nuôi chó", "giếng trời", "yên tĩnh"
        };

        private readonly IConfiguration _configuration;
        private readonly ApplicationDbContext _db;
        private readonly IHttpClientFactory _httpFactory;
        private readonly ILogger<AiRoomSearchService> _logger;

        public AiRoomSearchService(
            IConfiguration configuration,
            ApplicationDbContext db,
            IHttpClientFactory httpFactory,
            ILogger<AiRoomSearchService> logger)
        {
            _configuration = configuration;
            _db = db;
            _httpFactory = httpFactory;
            _logger = logger;
        }

        public Task<AiRoomSearchResult> SearchAsync(string moTa)
            => SearchAsync(new AiRoomSearchRequest { MoTa = moTa }, null);

        public async Task<AiRoomSearchResult> SearchAsync(AiRoomSearchRequest request, string? userId = null)
        {
            var trimmed = (request?.MoTa ?? "").Trim();
            var norm = NormalizeText(trimmed);

            var faqOrClarify = TryHandleFaqOrClarify(norm);
            if (faqOrClarify != null)
            {
                return faqOrClarify;
            }

            if (IsFollowupIntent(norm, request))
            {
                var followupResult = await HandleFollowupAsync(trimmed, norm, request!);
                if (followupResult != null)
                {
                    return followupResult;
                }
            }

            if (IsRecommendIntent(norm))
            {
                return await HandleRecommendAsync(trimmed, norm, request, userId);
            }

            AiCriteria criteria;
            bool usedFallback;

            try
            {
                (criteria, usedFallback) = await ExtractCriteriaWithFallbackAsync(trimmed, request?.LichSu);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Lỗi không mong muốn khi trích xuất tiêu chí AI, dùng fallback.");
                criteria = SafeParseFallback(trimmed);
                usedFallback = true;
            }

            UserPreferenceProfile? profile = null;
            if (!string.IsNullOrWhiteSpace(userId) && criteria.LaYeuCauHopLe && criteria.SapXep == "mac_dinh")
            {
                profile = await LoadUserPreferenceProfileAsync(userId);
            }

            var (matches, cacTieuChi, thongBao, daNoiLong, intent, lastTruongKey, lastKhuVuc) =
                await QueryRoomsAsync(criteria, trimmed, request, profile);

            if (!usedFallback && criteria.LaYeuCauHopLe && matches.Count > 0)
            {
                var apiKey = ResolveGeminiApiKey(_configuration);
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    var advised = await TryRankAndAdviseWithGeminiAsync(
                        trimmed, matches, daNoiLong, apiKey, profile?.BuildAnonymizedSummary());
                    if (advised != null)
                    {
                        matches = advised.Value.RankedMatches;
                        if (!string.IsNullOrWhiteSpace(advised.Value.ThongBao))
                        {
                            thongBao = advised.Value.ThongBao;
                        }
                    }
                }
            }

            var goiY = BuildDynamicSuggestions(intent, criteria, matches, lastTruongKey);
            return new AiRoomSearchResult(
                matches,
                cacTieuChi,
                thongBao,
                usedFallback,
                Intent: intent,
                GoiY: goiY,
                LyDoCaNhanHoa: null,
                LastTruongKey: lastTruongKey ?? request?.LastTruongKey,
                LastKhuVuc: lastKhuVuc ?? request?.LastKhuVuc);
        }

        private const string Gemini35FlashLiteEndpoint =
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent";

        private const string GeminiFlashLiteLatestEndpoint =
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-lite-latest:generateContent";

        private const string Gemini35FlashEndpoint =
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash:generateContent";

        private static readonly TimeSpan GeminiRequestTimeout = TimeSpan.FromSeconds(15);

        // Tran cho CA vong thu noi tiep 3 endpoint cua mot lan goi, khong phai tran tung lan.
        private static readonly TimeSpan GeminiTotalTimeout = TimeSpan.FromSeconds(20);

        private async Task<(AiCriteria Criteria, bool UsedFallback)> ExtractCriteriaWithFallbackAsync(
            string moTa,
            List<AiChatTurnDto>? lichSu = null)
        {
            var apiKey = ResolveGeminiApiKey(_configuration);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                var geminiCriteria = await TryExtractWithGeminiAsync(moTa, apiKey, lichSu);
                if (geminiCriteria != null)
                {
                    NormalizeCriteria(geminiCriteria);
                    return (geminiCriteria, false);
                }
            }

            var fallback = SafeParseFallback(moTa);
            return (fallback, true);
        }

        private static AiCriteria SafeParseFallback(string moTa)
        {
            try
            {
                var fallback = ParseFallback(moTa);
                NormalizeCriteria(fallback);
                return fallback;
            }
            catch
            {
                return new AiCriteria();
            }
        }

        private async Task<AiCriteria?> TryExtractWithGeminiAsync(
            string moTa,
            string apiKey,
            List<AiChatTurnDto>? lichSu = null)
        {
            try
            {
                var historyText = BuildAnonymizedHistoryBlock(lichSu);
                var prompt =
                    "Bạn là bộ phân tích truy vấn tìm phòng trọ sinh viên tại TP.HCM cho hệ thống RoomFinder.\n" +
                    "Bảng PhongTro có các cột: MoTa (mô tả tự do: máy lạnh, gác lửng, chỗ để xe, không chung chủ, giờ giấc tự do, full nội thất...), " +
                    "DiaChi (địa chỉ gồm đường, phường, quận/TP Thủ Đức), Gia (VNĐ/tháng), ChieuDai & ChieuRong (mét -> diện tích = ChieuDai * ChieuRong), " +
                    "LoaiHinh ('PhongRieng' hoặc 'KyTucXa'), CoNhaVeSinh (bool: vệ sinh riêng), CoBanCong (bool: ban công).\n\n" +
                    historyText +
                    $"Hãy phân tích câu mô tả hiện tại của người dùng: \"{moTa}\"\n\n" +
                    "Trả về DUY NHẤT 1 JSON object hợp lệ (không markdown) theo schema sau:\n" +
                    "{\n" +
                    "  \"laYeuCauHopLe\": boolean,\n" +
                    "  \"khuVuc\": string[],\n" +
                    "  \"giaMin\": number | null,\n" +
                    "  \"giaMax\": number | null,\n" +
                    "  \"dienTichMin\": number | null,\n" +
                    "  \"loaiHinh\": \"PhongRieng\" | \"KyTucXa\" | null,\n" +
                    "  \"coNhaVeSinh\": boolean | null,\n" +
                    "  \"coBanCong\": boolean | null,\n" +
                    "  \"coMayLanh\": boolean | null,\n" +
                    "  \"coGacLung\": boolean | null,\n" +
                    "  \"coChoDeXe\": boolean | null,\n" +
                    "  \"sapXep\": \"gia_giam\" | \"gia_tang\" | \"moi_nhat\" | \"mac_dinh\",\n" +
                    "  \"tuKhoa\": string | null,\n" +
                    "  \"cacTieuChi\": string[]\n" +
                    "}\n" +
                    "Quy tắc bắt buộc:\n" +
                    "- 'laYeuCauHopLe': đặt false nếu người dùng nhập ký tự vô nghĩa ('asdf', '12345', '???') hoặc nội dung hoàn toàn không liên quan thuê phòng/trọ/ký túc xá ('tìm người yêu', 'ăn gì hôm nay', 'sao Hỏa'). Đặt true nếu liên quan tìm chỗ ở hoặc có tiêu chí phòng.\n" +
                    "- 'khuVuc': mảng các khu vực chuẩn. Giải mã viết tắt & địa danh sinh viên: 'TĐ' -> ['Thủ Đức'], 'BT' -> ['Bình Thạnh'], 'Q9' -> ['Quận 9'], 'GV' -> ['Gò Vấp'], 'KCNC' -> ['Khu Công Nghệ Cao'], 'HUTECH' (khi không nói rõ cơ sở) -> ['Bình Thạnh', 'Thủ Đức', 'Quận 9'].\n" +
                    "- Quy đổi tiền Việt sang VNĐ đầy đủ: '2 củ' / '3 đồng' / '3tr' -> 2000000 / 3000000; '2tr5 quay đầu' -> giaMax = 2500000; '1 xị' = 100000 (VD: '3 xị' -> 300000, '25 xị' -> 2500000); 'dưới X' -> giaMax = X; 'trên X' -> giaMin = X; 'từ A đến B' -> giaMin = A, giaMax = B; 'khoảng/tầm X' -> giaMin = max(0, X - 500000), giaMax = X + 500000.\n" +
                    "- Tính từ giá mơ hồ (không kèm số): 'rẻ', 'giá rẻ', 'giá mềm', 'hạt dẻ', 'sinh viên nghèo', 'bình dân' -> giaMax = 2500000 và sapXep = 'gia_tang'.\n" +
                    "- 'dienTichMin': suy luận từ mô tả nếu không có số m2 cụ thể ('rộng rãi', 'ở 3-4 người' -> 25).\n" +
                    "- 'loaiHinh': xử lý cả câu phủ định ('không ở ký túc xá', 'ở 1 mình riêng tư', 'không ở ghép' -> 'PhongRieng'; 'giường tầng', 'sleepbox', 'ktx', 'ký túc xá' -> 'KyTucXa').\n" +
                    "- Suy luận ngầm định 5 tiện ích (chỉ đặt true khi có nhu cầu trực tiếp hoặc gián tiếp, không thì null): 'nóng quá'/'cần điều hòa' -> coMayLanh = true; 'cần chỗ phơi đồ thoáng mát'/'ban công' -> coBanCong = true; 'ngại dùng chung toilet'/'vệ sinh riêng' -> coNhaVeSinh = true; 'gác lửng' -> coGacLung = true; 'có xe máy'/'chỗ để xe' -> coChoDeXe = true.\n" +
                    "- 'sapXep': 'gia_giam' ('đắt nhất', 'xịn nhất', 'cao cấp'), 'gia_tang' ('rẻ nhất', 'tiết kiệm nhất', 'bèo nhất', hoặc tính từ giá rẻ mơ hồ), 'moi_nhat' ('mới đăng', 'mới nhất'), còn lại là 'mac_dinh'.\n" +
                    "- 'tuKhoa': chuỗi gọn gồm các yêu cầu phụ cách nhau bởi dấu phẩy (VD: 'không chung chủ, giờ giấc tự do, gần chợ'), không lặp lại khu vực, loại hình hay 5 tiện ích ở trên.\n" +
                    "- 'cacTieuChi': danh sách chuỗi tiếng Việt ngắn gọn tóm tắt tiêu chí đã nhận diện.";

                var payload = new
                {
                    contents = new[]
                    {
                        new
                        {
                            role = "user",
                            parts = new object[]
                            {
                                new { text = prompt }
                            }
                        }
                    },
                    generationConfig = new
                    {
                        responseMimeType = "application/json",
                        temperature = 0.1
                    }
                };

                var client = _httpFactory.CreateClient("gemini");
                var (statusCode, isSuccess, body) = await PostGeminiGenerateContentAsync(
                    client, apiKey, JsonSerializer.Serialize(payload), _logger, "AI Search", "AiRoomSearch");

                if (!isSuccess)
                {
                    _logger.LogWarning("Gemini AI Search trả mã {StatusCode}: {Error}", statusCode, body);
                    return null;
                }

                var text = ExtractGeminiCandidateText(body, _logger, "AiRoomSearch");
                if (string.IsNullOrWhiteSpace(text)) return null;

                text = CleanGeminiJsonText(text);
                if (string.IsNullOrWhiteSpace(text)) return null;

                using var parsed = JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });
                var root = parsed.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return null;

                return new AiCriteria
                {
                    LaYeuCauHopLe = GetBool(root, "laYeuCauHopLe") ?? true,
                    KhuVuc = GetStringOrList(root, "khuVuc"),
                    GiaMin = GetDecimal(root, "giaMin") ?? GetDecimal(root, "giaToiThieu"),
                    GiaMax = GetDecimal(root, "giaMax") ?? GetDecimal(root, "giaToiDa"),
                    DienTichMin = GetDouble(root, "dienTichMin") ?? GetDouble(root, "dienTichToiThieu"),
                    LoaiHinh = GetString(root, "loaiHinh"),
                    CoNhaVeSinh = GetBool(root, "coNhaVeSinh"),
                    CoBanCong = GetBool(root, "coBanCong"),
                    CoMayLanh = GetBool(root, "coMayLanh"),
                    CoGacLung = GetBool(root, "coGacLung"),
                    CoChoDeXe = GetBool(root, "coChoDeXe"),
                    SapXep = GetString(root, "sapXep") ?? "mac_dinh",
                    TuKhoa = GetJoinedKeywords(root, "tuKhoa"),
                    GeminiCacTieuChi = GetStringList(root, "cacTieuChi")
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Gọi hoặc parse JSON từ Gemini AI Search thất bại, chuyển sang fallback regex.");
                return null;
            }
        }

        private async Task<(List<RoomMatch> RankedMatches, string ThongBao)?> TryRankAndAdviseWithGeminiAsync(
            string moTa,
            List<RoomMatch> candidates,
            bool daNoiLong,
            string apiKey,
            string? anonymizedProfileSummary = null)
        {
            if (candidates.Count == 0) return null;

            try
            {
                var topCandidates = candidates.Take(15).Select(m =>
                {
                    var p = m.PhongTro;
                    var desc = (p.MoTa ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                    if (desc.Length > 160) desc = desc[..160] + "...";
                    var area = (p.ChieuDai.HasValue && p.ChieuRong.HasValue)
                        ? Math.Round(p.ChieuDai.Value * p.ChieuRong.Value, 1)
                        : (double?)null;

                    return new
                    {
                        id = p.Id,
                        gia = p.Gia,
                        diaChi = p.DiaChi,
                        loaiHinh = p.LoaiHinh.ToString(),
                        dienTichM2 = area,
                        coNhaVeSinh = p.CoNhaVeSinh,
                        coBanCong = p.CoBanCong,
                        isVip = p.IsVip,
                        khoangCachKm = m.KhoangCach > 0 ? Math.Round(m.KhoangCach, 2) : (double?)null,
                        moTa = desc
                    };
                }).ToList();

                var profileLine = string.IsNullOrWhiteSpace(anonymizedProfileSummary)
                    ? ""
                    : $"Sở thích ẩn danh của người dùng: {anonymizedProfileSummary}\n";

                var prompt =
                    "Bạn là trợ lý tư vấn thuê phòng trọ RoomFinder.\n" +
                    $"Nhu cầu người dùng: \"{moTa}\"\n" +
                    profileLine +
                    $"Trạng thái lọc DB: {(daNoiLong ? "Không có phòng khớp 100%, đây là các phòng gần nhất sau khi nới lỏng tiêu chí." : "Đã lọc được các phòng khớp tiêu chí.")}\n" +
                    $"Danh sách phòng ứng viên từ DB:\n{JsonSerializer.Serialize(topCandidates)}\n\n" +
                    "Hãy xếp hạng lại danh sách ID phòng từ phù hợp nhất đến ít phù hợp hơn theo ngữ cảnh câu hỏi, và viết lời tư vấn tiếng Việt tự nhiên, thân thiện, ngắn gọn (1-2 câu, nêu số phòng phù hợp và điểm nổi bật/lưu ý).\n" +
                    "Trả về DUY NHẤT 1 JSON object hợp lệ:\n" +
                    "{\n" +
                    "  \"rankedIds\": number[],\n" +
                    "  \"thongBao\": string\n" +
                    "}";

                var payload = new
                {
                    contents = new[]
                    {
                        new
                        {
                            role = "user",
                            parts = new object[] { new { text = prompt } }
                        }
                    },
                    generationConfig = new
                    {
                        responseMimeType = "application/json",
                        temperature = 0.2
                    }
                };

                var client = _httpFactory.CreateClient("gemini");
                var (statusCode, isSuccess, body) = await PostGeminiGenerateContentAsync(
                    client, apiKey, JsonSerializer.Serialize(payload), _logger, "AI Rank", "AiRoomSearchRank");

                if (!isSuccess)
                {
                    _logger.LogWarning("Gemini AI Rank trả mã {StatusCode}: {Error}", statusCode, body);
                    return null;
                }

                var text = ExtractGeminiCandidateText(body, _logger, "AiRoomSearchRank");
                if (string.IsNullOrWhiteSpace(text)) return null;

                text = CleanGeminiJsonText(text);
                if (string.IsNullOrWhiteSpace(text)) return null;

                using var parsed = JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip
                });
                var root = parsed.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return null;

                var rankedIds = new List<int>();
                if (root.TryGetProperty("rankedIds", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in idsEl.EnumerateArray())
                    {
                        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var id))
                        {
                            rankedIds.Add(id);
                        }
                    }
                }

                // Mot phong co the xuat hien nhieu lan trong candidates (khop nhieu tieu chi),
                // ToDictionary se nem ArgumentException va bi catch ben ngoai nuot -> mat het xep hang AI.
                var byId = new Dictionary<int, RoomMatch>();
                foreach (var m in candidates) byId.TryAdd(m.PhongTro.Id, m);
                var reordered = new List<RoomMatch>(candidates.Count);
                var seen = new HashSet<int>();
                foreach (var id in rankedIds)
                {
                    if (byId.TryGetValue(id, out var match) && seen.Add(id))
                    {
                        reordered.Add(match);
                    }
                }
                foreach (var m in candidates)
                {
                    if (seen.Add(m.PhongTro.Id))
                    {
                        reordered.Add(m);
                    }
                }

                var thongBao = GetString(root, "thongBao") ?? "";
                return (reordered, thongBao);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Xếp hạng/tư vấn bằng Gemini thất bại, giữ nguyên kết quả DB.");
                return null;
            }
        }

        internal static string? ResolveGeminiApiKey(IConfiguration configuration)
        {
            var key = new[]
            {
                configuration["GeminiApiKey"],
                configuration["Gemini:ApiKey"],
                Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            }.FirstOrDefault(k => !string.IsNullOrWhiteSpace(k));

            return key?.Trim();
        }

        private static async Task<(int StatusCode, bool IsSuccessStatusCode, string ResponseBody)> PostGeminiGenerateContentAsync(
            HttpClient httpClient,
            string apiKey,
            string serializedPayload,
            ILogger logger,
            string logTag,
            string? itemLabel = null,
            CancellationToken cancellationToken = default)
        {
            var endpoints = new[]
            {
                Gemini35FlashLiteEndpoint,
                GeminiFlashLiteLatestEndpoint,
                Gemini35FlashEndpoint
            };

            int statusCode = 0;
            bool isSuccess = false;
            string responseBody = string.Empty;

            var daBatDau = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < endpoints.Length; i++)
            {
                var url = endpoints[i];
                bool hasFallback = i + 1 < endpoints.Length;

                // Mot lan tim phong goi ham nay hai lan (tach tieu chi + xep hang) va moi lan thu
                // endpoint co the keo dai du ca 15s, nen phai tran tong lai; neu khong, ba endpoint
                // lien tiep hai lan = ~90s cho mot request dong bo cua trinh duyet.
                var conLai = GeminiTotalTimeout - daBatDau.Elapsed;
                if (conLai <= TimeSpan.Zero)
                {
                    statusCode = 408;
                    responseBody = $"Het ngan sach {GeminiTotalTimeout.TotalSeconds:0}s cho tim phong AI.";
                    logger.LogWarning(
                        "[{LogTag}] {Target}: het ngan sach {Budget:0}s sau {Attempts} lan thu, dung vong thu endpoint.",
                        logTag, itemLabel ?? "Gemini", GeminiTotalTimeout.TotalSeconds, i);
                    break;
                }

                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                attemptCts.CancelAfter(conLai < GeminiRequestTimeout ? conLai : GeminiRequestTimeout);

                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(serializedPayload, Encoding.UTF8, "application/json")
                    };
                    request.Headers.TryAddWithoutValidation("X-goog-api-key", apiKey);

                    using var response = await httpClient.SendAsync(request, attemptCts.Token);

                    statusCode = (int)response.StatusCode;
                    isSuccess = response.IsSuccessStatusCode;
                    responseBody = await response.Content.ReadAsStringAsync(attemptCts.Token);

                    if (isSuccess)
                    {
                        return (statusCode, true, responseBody);
                    }

                    bool canRetryFallback = hasFallback && statusCode is 400 or 404 or 408 or 429 or 500 or 502 or 503 or 504;
                    if (canRetryFallback)
                    {
                        logger.LogWarning(
                            "[{LogTag}] {Target} trả về HTTP {StatusCode} tại {Endpoint}; tự động chuyển sang {FallbackEndpoint}.",
                            logTag, itemLabel ?? "Gemini", statusCode, url, endpoints[i + 1]);
                        continue;
                    }

                    break;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    statusCode = 408;
                    responseBody = $"Timeout sau {GeminiRequestTimeout.TotalSeconds:0}s tại {url}";
                    if (hasFallback) continue;
                    break;
                }
                catch (HttpRequestException ex)
                {
                    statusCode = 0;
                    responseBody = ex.Message;
                    if (hasFallback) continue;
                    break;
                }
            }

            return (statusCode, isSuccess, responseBody);
        }

        private static string? ExtractGeminiCandidateText(string responseBody, ILogger? logger = null, string? fileName = null)
        {
            using var doc = JsonDocument.Parse(responseBody);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                if (root.GetArrayLength() == 0) return null;
                root = root[0];
            }

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("candidates", out var candidates) ||
                candidates.ValueKind != JsonValueKind.Array ||
                candidates.GetArrayLength() == 0)
            {
                logger?.LogWarning("[AI Search] Gemini không trả về candidates cho '{FileName}'.", fileName ?? "(query)");
                return null;
            }

            var firstCandidate = candidates[0];
            if (!firstCandidate.TryGetProperty("content", out var contentEl) ||
                !contentEl.TryGetProperty("parts", out var partsEl) ||
                partsEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var sb = new StringBuilder();
            foreach (var part in partsEl.EnumerateArray())
            {
                if (part.TryGetProperty("thought", out var thoughtEl) && thoughtEl.ValueKind == JsonValueKind.True)
                    continue;
                if (!part.TryGetProperty("text", out var textEl)) continue;
                var val = textEl.GetString();
                if (!string.IsNullOrWhiteSpace(val)) sb.Append(val);
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }

        private static string CleanGeminiJsonText(string raw)
        {
            var text = raw.Trim();
            text = Regex.Replace(text, @"^```(?:json)?\s*", "", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\s*```$", "", RegexOptions.IgnoreCase);
            text = text.Trim();

            int start = text.IndexOf('{');
            int end = text.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                return text.Substring(start, end - start + 1);
            }

            return text;
        }

        internal static AiCriteria ParseFallback(string moTa)
        {
            var criteria = new AiCriteria();
            var norm = NormalizeText(moTa);

            if (string.IsNullOrWhiteSpace(norm))
            {
                criteria.LaYeuCauHopLe = false;
                return criteria;
            }

            // 1. Khu vực / Quận / Viết tắt sinh viên TP.HCM (thu thập tất cả khu vực được nhắc)
            foreach (var (pattern, tenChuan) in KhuVucPatterns)
            {
                if (Regex.IsMatch(norm, pattern) &&
                    !criteria.KhuVuc.Any(k => k.Equals(tenChuan, StringComparison.OrdinalIgnoreCase)))
                {
                    criteria.KhuVuc.Add(tenChuan);
                }
            }

            // Nếu nhắc trường đại học mà chưa chỉ định khu vực cụ thể, tự suy ra các khu vực cơ sở trường (VD: HUTECH -> Bình Thạnh, Thủ Đức, Quận 9).
            var matchedSchoolKeywords = new List<string>();
            foreach (var (kw, _, defaultAreas, _) in TruongMappings)
            {
                if (ContainsWholePhrase(norm, kw))
                {
                    matchedSchoolKeywords.Add(kw);
                    if (criteria.KhuVuc.Count == 0)
                    {
                        foreach (var area in defaultAreas)
                        {
                            if (!criteria.KhuVuc.Any(k => k.Equals(area, StringComparison.OrdinalIgnoreCase)))
                                criteria.KhuVuc.Add(area);
                        }
                    }
                }
            }

            // 2. Giá thuê + Sắp xếp theo mức giá/thời gian
            ExtractSortFallback(norm, criteria);
            ExtractPricesFallback(norm, criteria);

            // 3. Diện tích tối thiểu (số m2 hoặc suy luận từ "rộng rãi", "ở 3-4 người")
            var areaMatch = Regex.Match(norm, @"(\d+(?:[.,]\d+)?)\s*(?:m2|met\s*vuong)\b");
            if (areaMatch.Success &&
                double.TryParse(areaMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var dt) &&
                dt > 0 && dt <= 500)
            {
                criteria.DienTichMin = dt;
            }
            else if (Regex.IsMatch(norm, @"\b(rong\s*rai|phong\s*rong|khong\s*gian\s*rong)\b") ||
                     Regex.IsMatch(norm, @"\b(?:o|nhom|cho)\s*(?:[3-9]|\d+\s*[-den\s]+\s*[3-9])\s*(?:nguoi|ban|sv|sinh\s*vien)\b") ||
                     Regex.IsMatch(norm, @"\b[3-9]\s*(?:[-den\s]+\s*[4-9])?\s*(?:nguoi|ban)\s*o\b"))
            {
                criteria.DienTichMin = 25;
            }

            // 4. Loại hình phòng (hỗ trợ cả phủ định và từ lóng sinh viên)
            if (Regex.IsMatch(norm, @"\b(khong|ko|k|khong\s*muon|khong\s*thich|tranh|bo|ngoai\s*tru)\s*(?:o\s*|thue\s*|tim\s*)?(ky\s*tuc\s*xa|ktx|o\s*ghep|giuong\s*tang|sleep\s*box|sleepbox|dorm)\b"))
            {
                criteria.LoaiHinh = nameof(LoaiHinhPhong.PhongRieng);
            }
            else if (Regex.IsMatch(norm, @"\b(phong\s*rieng|can\s*ho\s*mini|chmn|studio|nguyen\s*can|khep\s*kin|o\s*(?:1|mot)\s*minh|rieng\s*tu|o\s*rieng|khong\s*o\s*ghep|ko\s*o\s*ghep)\b"))
            {
                criteria.LoaiHinh = nameof(LoaiHinhPhong.PhongRieng);
            }
            else if (Regex.IsMatch(norm, @"\b(ky\s*tuc\s*xa|ktx|giuong\s*tang|sleep\s*box|sleepbox|o\s*ghep|dorm)\b"))
            {
                criteria.LoaiHinh = nameof(LoaiHinhPhong.KyTucXa);
            }

            // 5. Tiện ích suy luận trực tiếp + gián tiếp
            var ngaiDungChungToilet =
                Regex.IsMatch(norm, @"\b(ngai|khong|ko|tranh|so)\s*(?:phai\s*)?(?:dung\s*chung|xai\s*chung|o\s*chung|share)\s*(?:nha\s*)?(?:ve\s*sinh|vs|wc|toilet)\b") ||
                Regex.IsMatch(norm, @"\b(khong|ko)\s*(?:nha\s*)?(?:ve\s*sinh|vs|wc|toilet)\s*chung\b");
            var vsRieng = Regex.IsMatch(norm, @"\b(ve\s*sinh\s*rieng|vs\s*rieng|wc\s*rieng|toilet\s*rieng|nha\s*ve\s*sinh\s*rieng|nvs\s*rieng|nha\s*tam\s*rieng|khep\s*kin|co\s*nha\s*ve\s*sinh|co\s*wc\s*rieng)\b");
            if (ngaiDungChungToilet || (vsRieng && !Regex.IsMatch(norm, @"\b(ve\s*sinh\s*chung|vs\s*chung|wc\s*chung|toilet\s*chung)\b")))
            {
                criteria.CoNhaVeSinh = true;
            }

            if (Regex.IsMatch(norm, @"\b(ban\s*cong|lo\s*gia|phoi\s*do|cho\s*phoi|phoi\s*quan\s*ao|hong\s*gio)\b") &&
                !Regex.IsMatch(norm, @"\b(khong\s*ban\s*cong|ko\s*ban\s*cong|khong\s*can\s*ban\s*cong)\b"))
            {
                criteria.CoBanCong = true;
            }

            if (Regex.IsMatch(norm, @"\b(may\s*lanh|dieu\s*hoa|inverter|nong\s*qua|troi\s*nong|so\s*nong|chong\s*nong|lam\s*mat)\b") &&
                !Regex.IsMatch(norm, @"\b(khong\s*may\s*lanh|ko\s*may\s*lanh|khong\s*dieu\s*hoa|khong\s*can\s*may\s*lanh)\b"))
            {
                criteria.CoMayLanh = true;
            }

            if (Regex.IsMatch(norm, @"\b(gac\s*lung|co\s*gac|gac\s*xep|gac\s*cao|tang\s*lung)\b") &&
                !Regex.IsMatch(norm, @"\b(khong\s*gac|ko\s*gac)\b"))
            {
                criteria.CoGacLung = true;
            }

            if (Regex.IsMatch(norm, @"\b(cho\s*de\s*xe|de\s*xe|gui\s*xe|bai\s*xe|nha\s*xe|ham\s*xe|cho\s*xe|co\s*xe\s*may|xe\s*may|di\s*xe|chay\s*xe|xe\s*dap\s*dien)\b") &&
                !Regex.IsMatch(norm, @"\b(khong\s*co\s*xe|ko\s*co\s*xe|khong\s*can\s*cho\s*de\s*xe)\b"))
            {
                criteria.CoChoDeXe = true;
            }

            // 6. Từ khóa bổ sung (không chung chủ, giờ giấc tự do, gần chợ...)
            var extractedKeywords = new List<string>();
            foreach (var kw in ExtraAmenityKeywords)
            {
                var kwNorm = NormalizeText(kw);
                if (ContainsWholePhrase(norm, kwNorm) &&
                    !extractedKeywords.Any(existing => NormalizeText(existing).Contains(kwNorm)))
                {
                    extractedKeywords.Add(kw);
                }
            }

            if (extractedKeywords.Count > 0)
            {
                criteria.TuKhoa = string.Join(", ", extractedKeywords.Take(5));
            }

            // 7. Đánh giá tính hợp lệ của yêu cầu (LaYeuCauHopLe)
            criteria.LaYeuCauHopLe = IsValidSearchQuery(norm, criteria, matchedSchoolKeywords.Count > 0);
            return criteria;
        }

        private static bool IsValidSearchQuery(string norm, AiCriteria c, bool hasMatchedSchool)
        {
            var hasHousingIntent = Regex.IsMatch(
                norm,
                @"\b(phong|tro|phong\s*tro|nha\s*tro|ktx|ky\s*tuc\s*xa|can\s*ho|chmn|studio|sleep\s*box|sleepbox|giuong\s*tang|o\s*ghep|nguyen\s*can|cho\s*o|thue|chung\s*chu|gio\s*giac|gac|ban\s*cong|may\s*lanh|dieu\s*hoa|ve\s*sinh|toilet|wc|de\s*xe|noi\s*that)\b");

            var isExplicitOffTopic = Regex.IsMatch(
                norm,
                @"\b(nguoi\s*yeu|an\s*gi|uong\s*gi|sao\s*hoa|thoi\s*tiet|xo\s*so|bong\s*da|giai\s*toan|viet\s*van|kiem\s*ban\s*gai|kiem\s*ban\s*trai)\b");

            if (isExplicitOffTopic && !hasHousingIntent)
                return false;

            if (hasHousingIntent || hasMatchedSchool)
                return true;

            var hasAnyStructuredFilter =
                c.KhuVuc.Count > 0 ||
                c.GiaMin.HasValue ||
                c.GiaMax.HasValue ||
                c.DienTichMin.HasValue ||
                !string.IsNullOrWhiteSpace(c.LoaiHinh) ||
                c.CoNhaVeSinh == true ||
                c.CoBanCong == true ||
                c.CoMayLanh == true ||
                c.CoGacLung == true ||
                c.CoChoDeXe == true ||
                c.SapXep != "mac_dinh" ||
                !string.IsNullOrWhiteSpace(c.TuKhoa);

            return hasAnyStructuredFilter;
        }

        private static void ExtractSortFallback(string norm, AiCriteria criteria)
        {
            if (Regex.IsMatch(norm, @"\b(dat\s*nhat|mac\s*nhat|xin\s*nhat|cao\s*cap|gia\s*cao\s*nhat|gia\s*giam|tu\s*cao\s*den\s*thap|sang\s*nhat)\b"))
            {
                criteria.SapXep = "gia_giam";
            }
            else if (Regex.IsMatch(norm, @"\b(re\s*nhat|gia\s*thap\s*nhat|thap\s*nhat|tiet\s*kiem\s*nhat|beo\s*nhat|gia\s*tang|tu\s*thap\s*den\s*cao)\b"))
            {
                criteria.SapXep = "gia_tang";
            }
            else if (Regex.IsMatch(norm, @"\b(moi\s*dang|moi\s*nhat|vua\s*dang|gan\s*day\s*nhat)\b"))
            {
                criteria.SapXep = "moi_nhat";
            }
        }

        private static void ExtractPricesFallback(string norm, AiCriteria criteria)
        {
            // "800k den 1tr2" từng bị loại vì vế sau "1tr2" dính (?!\s*(?:2|et)) áp lên mọi đơn vị.
            // Chỉ "m" cần chốt đó để "25m2" không đọc thành giá; áp cho "trieu"/"k" thì cả dải
            // 800.000đ - 1.200.000đ bị bỏ.
            var rangeMatch = Regex.Match(
                norm,
                @"(?:tu\s+)?(\d+(?:[.,]\d+)?(?:\s*(?:tr|trieu|cu|chai|dong|m(?!\s*(?:2|et))|xi|k))?(?:\s*(?:ruoi|\d{1,3}))?)\s*(?:-|den|toi)\s*(\d+(?:[.,]\d+)?\s*(?:tr|trieu|cu|chai|dong|m(?!\s*(?:2|et))|xi|k)(?:\s*(?:ruoi|\d{1,3}))?|\d{6,8})\b");

            if (rangeMatch.Success)
            {
                var minStr = rangeMatch.Groups[1].Value;
                var maxStr = rangeMatch.Groups[2].Value;

                // "từ 1,2 đến 1,8 triệu" chỉ ghi đơn vị ở vế trái cuối câu, vế đầu trần số.
                // Không mượn thì "1.2" bị đọc thành 12 rồi nhân triệu lên 12.000.000đ.
                var donViVeiSau = Regex.Match(maxStr, @"(?:tr|trieu|cu|chai|dong|m|xi|k).*$").Value;
                if (donViVeiSau.Length > 0 && !Regex.IsMatch(minStr, "[a-z]"))
                    minStr += " " + donViVeiSau;

                var maxVal = ParseVietnameseMoney(maxStr);
                var minVal = ParseVietnameseMoney(minStr);
                if (minVal.HasValue && minVal.Value < 100 && maxVal.HasValue)
                {
                    if (Regex.IsMatch(maxStr, @"\bxi\b"))
                        minVal = minVal.Value * 100_000m;
                    else if (maxVal.Value >= 500_000m)
                        minVal = minVal.Value * 1_000_000m;
                }

                if (minVal.HasValue && maxVal.HasValue && minVal >= 100_000m && maxVal >= 100_000m)
                {
                    if (minVal > maxVal) (minVal, maxVal) = (maxVal, minVal);
                    criteria.GiaMin = minVal;
                    criteria.GiaMax = maxVal;
                    return;
                }
            }

            // "1.000.000đ" về "1.000.000d" nên không còn ranh giới từ giữa "0" và "d": các nhánh
            // thuần số ("x.yyy[.zzz]", "3000000") dùng (?![0-9]) thay cho \b. Vẫn giữ \b cho nhánh
            // đơn vị chữ, nếu bỏ thì "1 trieu" khớp sớm thành "1 tr" và bị đọc là 1.000.000đ.
            var priceMatches = Regex.Matches(
                norm,
                @"(?:(duoi|toi\s*da|khong\s*qua|nho\s*hon|re\s*hon|<=|<|tren|toi\s*thieu|tu|lon\s*hon|>=|>|hon|khoang|tam|chung|gia)\s*)?((?:\d+(?:[.,]\d+)?\s*(?:tr|trieu|cu|chai|dong|m(?!\s*(?:2|et)))(?:\s*(?:ruoi|\d{1,3}))?|\d+(?:[.,]\d+)?\s*(?:xi|k))\b|\d{1,3}(?:[.,]\d{3}){1,2}(?![0-9])|\d{6,8}(?![0-9]))(?:\s*(quay\s*dau|tro\s*xuong|tro\s*lai|do\s*lai|tro\s*len))?");

            foreach (Match m in priceMatches)
            {
                var prefix = m.Groups[1].Value.Trim();
                var rawAmount = m.Groups[2].Value.Trim();
                var suffix = m.Groups[3].Value.Trim();
                var amount = ParseVietnameseMoney(rawAmount);
                if (!amount.HasValue || amount.Value < 100_000m || amount.Value > 100_000_000m) continue;

                if (suffix == "tro len" || prefix is "tren" or "toi thieu" or "tu" or "lon hon" or "hon" or ">=" or ">")
                {
                    criteria.GiaMin = amount.Value;
                }
                else if (suffix is "quay dau" or "tro xuong" or "tro lai" or "do lai" ||
                         prefix is "duoi" or "toi da" or "khong qua" or "nho hon" or "re hon" or "<=" or "<")
                {
                    criteria.GiaMax = amount.Value;
                }
                else if (prefix is "khoang" or "tam" or "chung")
                {
                    criteria.GiaMin = Math.Max(0m, amount.Value - 500_000m);
                    criteria.GiaMax = amount.Value + 500_000m;
                }
                else
                {
                    criteria.GiaMax = amount.Value;
                }
            }

            // Tính từ mô tả giá rẻ mơ hồ: "rẻ", "giá mềm", "hạt dẻ", "sinh viên nghèo", "bình dân"
            // -> GiaMax = 2.500.000 và SapXep = "gia_tang" (trừ khi người dùng chỉ nói "rẻ nhất" để so sánh hoặc đã chọn sort khác).
            if (!criteria.GiaMin.HasValue && !criteria.GiaMax.HasValue &&
                Regex.IsMatch(norm, @"\b(gia\s*re|gia\s*mem|hat\s*de|binh\s*dan|sinh\s*vien\s*ngheo|tiet\s*kiem|beo|re)\b") &&
                !Regex.IsMatch(norm, @"\b(re\s*nhat|tiet\s*kiem\s*nhat|beo\s*nhat)\b"))
            {
                criteria.GiaMax = 2_500_000m;
                if (criteria.SapXep == "mac_dinh")
                {
                    criteria.SapXep = "gia_tang";
                }
            }
        }

        private static decimal? ParseVietnameseMoney(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var s = raw.Trim();

            var splitUnit = Regex.Match(s, @"^(\d+(?:[.,]\d+)?)\s*(tr|trieu|cu|chai|dong|m)(?:\s*(ruoi|\d{1,3}))?$");
            if (splitUnit.Success)
            {
                if (!decimal.TryParse(splitUnit.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var baseNum))
                    return null;

                var extra = splitUnit.Groups[3].Value;
                if (extra == "ruoi")
                {
                    baseNum += 0.5m;
                }
                else if (!string.IsNullOrEmpty(extra) && decimal.TryParse(extra, NumberStyles.Any, CultureInfo.InvariantCulture, out var extraNum))
                {
                    var divisor = extra.Length == 1 ? 10m : (decimal)Math.Pow(10, extra.Length);
                    baseNum += extraNum / divisor;
                }

                return Math.Round(baseNum * 1_000_000m);
            }

            var xiMatch = Regex.Match(s, @"^(\d+(?:[.,]\d+)?)\s*xi$");
            if (xiMatch.Success &&
                decimal.TryParse(xiMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var xiVal))
            {
                return Math.Round(xiVal * 100_000m);
            }

            var kMatch = Regex.Match(s, @"^(\d+(?:[.,]\d+)?)\s*k$");
            if (kMatch.Success &&
                decimal.TryParse(kMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var kVal))
            {
                return Math.Round(kVal * 1_000m);
            }

            var digits = Regex.Replace(s, @"[.,\s]", "");
            if (decimal.TryParse(digits, NumberStyles.Any, CultureInfo.InvariantCulture, out var plain))
            {
                return plain;
            }

            return null;
        }

        private static void NormalizeCriteria(AiCriteria c)
        {
            if (!c.LaYeuCauHopLe)
            {
                c.KhuVuc.Clear();
                c.GiaMin = null;
                c.GiaMax = null;
                c.DienTichMin = null;
                c.LoaiHinh = null;
                c.CoNhaVeSinh = null;
                c.CoBanCong = null;
                c.CoMayLanh = null;
                c.CoGacLung = null;
                c.CoChoDeXe = null;
                c.SapXep = "mac_dinh";
                c.TuKhoa = null;
                return;
            }

            c.KhuVuc = NormalizeAreas(c.KhuVuc);

            if (c.GiaMin.HasValue)
            {
                if (c.GiaMin.Value > 0 && c.GiaMin.Value < 1000m)
                    c.GiaMin = c.GiaMin.Value * 1_000_000m;
                else if (c.GiaMin.Value >= 1000m && c.GiaMin.Value < 50_000m)
                    c.GiaMin = c.GiaMin.Value * 1_000m;
            }

            if (c.GiaMax.HasValue)
            {
                if (c.GiaMax.Value > 0 && c.GiaMax.Value < 1000m)
                    c.GiaMax = c.GiaMax.Value * 1_000_000m;
                else if (c.GiaMax.Value >= 1000m && c.GiaMax.Value < 50_000m)
                    c.GiaMax = c.GiaMax.Value * 1_000m;
            }

            if (c.GiaMin.HasValue && c.GiaMax.HasValue && c.GiaMin > c.GiaMax)
            {
                (c.GiaMin, c.GiaMax) = (c.GiaMax, c.GiaMin);
            }

            if (!string.IsNullOrWhiteSpace(c.LoaiHinh))
            {
                var lhNorm = NormalizeText(c.LoaiHinh);
                if (lhNorm.Contains("ky tuc") || lhNorm.Contains("ktx"))
                    c.LoaiHinh = nameof(LoaiHinhPhong.KyTucXa);
                else if (lhNorm.Contains("phong rieng") || lhNorm.Contains("phongrieng"))
                    c.LoaiHinh = nameof(LoaiHinhPhong.PhongRieng);
                else if (!Enum.TryParse<LoaiHinhPhong>(c.LoaiHinh, true, out _))
                    c.LoaiHinh = null;
            }

            var sapXepNorm = NormalizeText(c.SapXep ?? "").Replace(" ", "_");
            c.SapXep = sapXepNorm switch
            {
                "gia_giam" => "gia_giam",
                "gia_tang" => "gia_tang",
                "moi_nhat" => "moi_nhat",
                _ => "mac_dinh"
            };

            var khuVucNorms = c.KhuVuc.Select(NormalizeText).Where(x => !string.IsNullOrEmpty(x)).ToList();
            var redundant = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "phong", "phong tro", "nha tro", "tro", "gia re", "sinh vien",
                "ve sinh rieng", "nha ve sinh", "ban cong", "may lanh", "dieu hoa",
                "gac lung", "cho de xe", "de xe", "gui xe", "ky tuc xa", "phong rieng",
                "hutech", "kcnc", "td", "bt", "gv", "q9"
            };

            var cleanKeywords = SplitKeywords(c.TuKhoa)
                .Where(k =>
                {
                    var kn = NormalizeText(k);
                    if (kn.Length < 2) return false;
                    if (redundant.Contains(kn)) return false;
                    if (khuVucNorms.Any(kv => kn == kv || kv.Contains(kn))) return false;
                    return true;
                })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToList();

            c.TuKhoa = cleanKeywords.Count > 0 ? string.Join(", ", cleanKeywords) : null;
        }

        private static List<string> NormalizeAreas(IEnumerable<string> areas)
        {
            var result = new List<string>();
            void AddUnique(string val)
            {
                if (!string.IsNullOrWhiteSpace(val) &&
                    !result.Any(x => x.Equals(val, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(val);
                }
            }

            foreach (var raw in areas)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var norm = NormalizeText(raw);
                if (norm == "hutech")
                {
                    AddUnique("Bình Thạnh");
                    AddUnique("Thủ Đức");
                    AddUnique("Quận 9");
                    continue;
                }
                if (norm is "td" or "thu duc") { AddUnique("Thủ Đức"); continue; }
                if (norm is "bt" or "binh thanh") { AddUnique("Bình Thạnh"); continue; }
                if (norm is "gv" or "go vap") { AddUnique("Gò Vấp"); continue; }
                if (norm is "kcnc" or "khu cong nghe cao") { AddUnique("Khu Công Nghệ Cao"); continue; }

                var qMatch = Regex.Match(norm, @"^(?:quan|q)\s*(\d{1,2})$");
                if (qMatch.Success)
                {
                    AddUnique($"Quận {qMatch.Groups[1].Value}");
                    continue;
                }

                AddUnique(raw.Trim());
            }

            return result;
        }

        private static List<string> BuildCriteriaChips(AiCriteria c, bool daNoiLong = false)
        {
            var chips = new List<string>();

            if (c.KhuVuc.Count > 0)
                chips.Add($"Khu vực: {string.Join(", ", c.KhuVuc)}");

            if (c.GiaMin.HasValue && c.GiaMax.HasValue)
                chips.Add($"Giá: {FormatVnd(c.GiaMin.Value)} - {FormatVnd(c.GiaMax.Value)}");
            else if (c.GiaMax.HasValue)
                chips.Add($"Giá ≤ {FormatVnd(c.GiaMax.Value)}");
            else if (c.GiaMin.HasValue)
                chips.Add($"Giá ≥ {FormatVnd(c.GiaMin.Value)}");

            if (c.DienTichMin.HasValue && c.DienTichMin.Value > 0)
                chips.Add($"Diện tích ≥ {c.DienTichMin.Value:0.##} m²");

            if (c.LoaiHinh == nameof(LoaiHinhPhong.KyTucXa))
                chips.Add("Loại: Ký túc xá");
            else if (c.LoaiHinh == nameof(LoaiHinhPhong.PhongRieng))
                chips.Add("Loại: Phòng riêng");

            if (c.CoNhaVeSinh == true) chips.Add("Vệ sinh riêng");
            if (c.CoBanCong == true) chips.Add("Có ban công");
            if (c.CoMayLanh == true) chips.Add("Máy lạnh");
            if (c.CoGacLung == true) chips.Add("Gác lửng");
            if (c.CoChoDeXe == true) chips.Add("Chỗ để xe");

            if (c.SapXep == "gia_giam") chips.Add("Sắp xếp: Giá cao → thấp");
            else if (c.SapXep == "gia_tang") chips.Add("Sắp xếp: Giá thấp → cao");
            else if (c.SapXep == "moi_nhat") chips.Add("Sắp xếp: Mới nhất");

            foreach (var tk in SplitKeywords(c.TuKhoa))
                chips.Add($"Từ khóa: {tk}");

            if (chips.Count == 0 && c.GeminiCacTieuChi.Count > 0)
            {
                chips.AddRange(c.GeminiCacTieuChi.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(6));
            }

            if (daNoiLong && !chips.Contains("Đã nới lỏng tiêu chí"))
            {
                chips.Add("Đã nới lỏng tiêu chí");
            }

            return chips;
        }

        private async Task<(
            List<RoomMatch> Matches,
            List<string> CacTieuChi,
            string ThongBao,
            bool DaNoiLong,
            string Intent,
            string? LastTruongKey,
            List<string>? LastKhuVuc)> QueryRoomsAsync(
            AiCriteria c,
            string rawQuery,
            AiRoomSearchRequest? request = null,
            UserPreferenceProfile? profile = null)
        {
            var matchedSchools = FindMatchedSchools(c.KhuVuc, c.TuKhoa, rawQuery);
            var resolvedTruongKey = matchedSchools.MatchedKeywords.FirstOrDefault() ?? request?.LastTruongKey;
            var resolvedKhuVuc = c.KhuVuc.Count > 0 ? c.KhuVuc : request?.LastKhuVuc;

            // Tầng 1: Mô tả vô nghĩa / không nhận diện được tiêu chí -> hỏi lại rõ ràng, KHÔNG đổ 6 phòng VIP
            if (!c.LaYeuCauHopLe)
            {
                return (
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Bạn có thể cho tôi biết rõ hơn khu vực (hoặc trường học), mức giá và loại phòng bạn đang tìm không?",
                    false,
                    "clarify",
                    resolvedTruongKey,
                    resolvedKhuVuc);
            }

            var allAvailable = await LoadAvailableRoomsAsync();

            // Tầng 2: Lọc chính xác theo toàn bộ tiêu chí và sắp xếp đúng SapXep
            var exactRooms = FilterRoomsExact(allAvailable, c, matchedSchools);
            if (exactRooms.Count == 0 && !string.IsNullOrWhiteSpace(c.TuKhoa))
            {
                var withoutKw = new AiCriteria
                {
                    LaYeuCauHopLe = c.LaYeuCauHopLe,
                    KhuVuc = c.KhuVuc,
                    GiaMin = c.GiaMin,
                    GiaMax = c.GiaMax,
                    DienTichMin = c.DienTichMin,
                    LoaiHinh = c.LoaiHinh,
                    CoNhaVeSinh = c.CoNhaVeSinh,
                    CoBanCong = c.CoBanCong,
                    CoMayLanh = c.CoMayLanh,
                    CoGacLung = c.CoGacLung,
                    CoChoDeXe = c.CoChoDeXe,
                    SapXep = c.SapXep,
                    TuKhoa = null,
                    GeminiCacTieuChi = c.GeminiCacTieuChi
                };
                exactRooms = FilterRoomsExact(allAvailable, withoutKw, matchedSchools);
            }

            if (exactRooms.Count > 0)
            {
                var sortedExact = SortRooms(exactRooms, c.SapXep, profile);
                var tier2Matches = await BuildRoomMatchesAsync(sortedExact, matchedSchools);
                var chips = BuildCriteriaChips(c);
                var thongBao = $"Tìm thấy {tier2Matches.Count} phòng phù hợp với mô tả của bạn.";
                return (tier2Matches, chips, thongBao, false, "search", resolvedTruongKey, resolvedKhuVuc);
            }

            // Tầng 3: Nới lỏng có điều kiện (chỉ nấc 3a-3c còn khớp KhuVuc hoặc LoaiHinh; KHÔNG đổ bừa 3d)
            var relaxedRooms = FilterRoomsRelaxed(allAvailable, c, matchedSchools);
            if (relaxedRooms.Count > 0)
            {
                var sortedRelaxed = SortRelaxedRooms(relaxedRooms, c, profile).Take(6).ToList();
                var tier3Matches = await BuildRoomMatchesAsync(sortedRelaxed, matchedSchools);
                var tier3Chips = BuildCriteriaChips(c, daNoiLong: true);
                return (tier3Matches, tier3Chips, ThongBaoNoiLong, true, "search", resolvedTruongKey, resolvedKhuVuc);
            }

            var emptyMsg = allAvailable.Count == 0
                ? "Hiện hệ thống chưa có phòng trọ nào đang mở cho thuê."
                : "Chưa tìm thấy phòng phù hợp với tiêu chí của bạn. Bạn thử nới mức giá hoặc chọn khu vực lân cận xem sao nhé!";
            return (
                new List<RoomMatch>(),
                BuildCriteriaChips(c),
                emptyMsg,
                false,
                "empty",
                resolvedTruongKey,
                resolvedKhuVuc);
        }

        private async Task<List<PhongTro>> LoadAvailableRoomsAsync()
        {
            var now = DateTime.Now;
            var rooms = await _db.PhongTro
                .Include(p => p.ChuTro)
                .AsNoTracking()
                .Where(p => p.DaChoThue == false)
                .ToListAsync();

            return rooms
                .Where(p => !p.NgayHetHan.HasValue || p.NgayHetHan.Value >= now)
                .ToList();
        }

        private static List<PhongTro> FilterRoomsExact(
            List<PhongTro> rooms,
            AiCriteria c,
            MatchedSchoolGroup matchedSchools)
        {
            var hasLoaiHinh = Enum.TryParse<LoaiHinhPhong>(c.LoaiHinh, ignoreCase: true, out var loaiHinhPhong);
            var keywords = SplitKeywords(c.TuKhoa);
            var filtered = new List<PhongTro>();

            foreach (var p in rooms)
            {
                if (c.GiaMin.HasValue && p.Gia < c.GiaMin.Value)
                    continue;

                if (c.GiaMax.HasValue && p.Gia > c.GiaMax.Value)
                    continue;

                if (hasLoaiHinh && p.LoaiHinh != loaiHinhPhong)
                    continue;

                if (c.DienTichMin.HasValue && c.DienTichMin.Value > 0)
                {
                    if (!p.ChieuDai.HasValue || !p.ChieuRong.HasValue ||
                        (p.ChieuDai.Value * p.ChieuRong.Value) < c.DienTichMin.Value)
                    {
                        continue;
                    }
                }

                if (c.CoNhaVeSinh == true && !p.CoNhaVeSinh)
                    continue;

                if (c.CoBanCong == true && !p.CoBanCong)
                    continue;

                var diaChiNorm = NormalizeText(p.DiaChi);
                var moTaNorm = NormalizeText(p.MoTa);
                var combinedNorm = $"{diaChiNorm} {moTaNorm}";

                if (!MatchesArea(c.KhuVuc, diaChiNorm, moTaNorm, p, matchedSchools))
                    continue;

                if (c.CoMayLanh == true &&
                    !ContainsAny(moTaNorm, "may lanh", "dieu hoa", "inverter"))
                    continue;

                if (c.CoGacLung == true &&
                    !ContainsAny(moTaNorm, "gac lung", "co gac", "gac xep") &&
                    !Regex.IsMatch(moTaNorm, @"\bgac\b"))
                    continue;

                if (c.CoChoDeXe == true &&
                    !ContainsAny(moTaNorm, "de xe", "gui xe", "bai xe", "nha xe", "ham xe", "cho xe"))
                    continue;

                if (!MatchesKeywords(keywords, combinedNorm, p, matchedSchools))
                    continue;

                filtered.Add(p);
            }

            return filtered;
        }

        private static List<PhongTro> FilterRoomsRelaxed(
            List<PhongTro> rooms,
            AiCriteria c,
            MatchedSchoolGroup matchedSchools)
        {
            var hasArea = c.KhuVuc.Count > 0;
            var hasLoaiHinh = Enum.TryParse<LoaiHinhPhong>(c.LoaiHinh, ignoreCase: true, out var loaiHinhPhong);

            // Bước 3a: Giữ cả KhuVuc và LoaiHinh, bỏ các ràng buộc giá/diện tích/tiện ích/từ khóa chặt
            if (hasArea && hasLoaiHinh)
            {
                var byAreaAndType = rooms.Where(p =>
                    p.LoaiHinh == loaiHinhPhong &&
                    MatchesArea(c.KhuVuc, NormalizeText(p.DiaChi), NormalizeText(p.MoTa), p, matchedSchools)).ToList();
                if (byAreaAndType.Count > 0) return byAreaAndType;
            }

            // Bước 3b: Chỉ giữ KhuVuc
            if (hasArea)
            {
                var byArea = rooms.Where(p =>
                    MatchesArea(c.KhuVuc, NormalizeText(p.DiaChi), NormalizeText(p.MoTa), p, matchedSchools)).ToList();
                if (byArea.Count > 0) return byArea;
            }

            // Bước 3c: Chỉ giữ LoaiHinh
            if (hasLoaiHinh)
            {
                var byType = rooms.Where(p => p.LoaiHinh == loaiHinhPhong).ToList();
                if (byType.Count > 0) return byType;
            }

            // Không rơi xuống 3d đổ bừa phòng không liên quan
            return new List<PhongTro>();
        }

        private static List<PhongTro> SortRooms(
            List<PhongTro> rooms,
            string sapXep,
            UserPreferenceProfile? profile = null)
        {
            return sapXep switch
            {
                "gia_giam" => rooms.OrderByDescending(p => p.Gia).ThenByDescending(p => p.IsVip).ThenByDescending(p => p.Id).ToList(),
                "gia_tang" => rooms.OrderBy(p => p.Gia).ThenByDescending(p => p.IsVip).ThenByDescending(p => p.Id).ToList(),
                "moi_nhat" => rooms.OrderByDescending(p => p.Id).ToList(),
                _ => profile is { HasSignals: true }
                    ? rooms.OrderByDescending(p => p.IsVip)
                           .ThenByDescending(p => ScoreRoomAgainstProfile(p, profile))
                           .ThenByDescending(p => p.Id)
                           .ToList()
                    : rooms.OrderByDescending(p => p.IsVip).ThenByDescending(p => p.Id).ToList()
            };
        }

        private static List<PhongTro> SortRelaxedRooms(
            List<PhongTro> rooms,
            AiCriteria c,
            UserPreferenceProfile? profile = null)
        {
            if (c.SapXep != "mac_dinh")
                return SortRooms(rooms, c.SapXep, profile);

            if (c.GiaMax.HasValue)
            {
                return rooms
                    .OrderBy(p => Math.Abs(p.Gia - c.GiaMax.Value))
                    .ThenByDescending(p => p.IsVip)
                    .ThenByDescending(p => p.Id)
                    .ToList();
            }

            return SortRooms(rooms, "mac_dinh", profile);
        }

        // ================================ INTENT, CÁ NHÂN HÓA & HỎI NỐI ================================

        private static readonly HashSet<string> GreetingPhrases = new(StringComparer.Ordinal)
        {
            "hi", "hello", "hey", "alo", "chao", "xin chao", "chao ban", "chao tro ly"
        };

        private static readonly HashSet<string> VagueIntentPhrases = new(StringComparer.Ordinal)
        {
            "tim phong", "toi muon tim phong", "muon tim phong", "can thue tro",
            "can tim tro", "tim tro", "cho o", "i want to find a room", "find a room", "find room"
        };

        private static readonly string[] FaqPhrases =
        {
            "tim sao", "tim the nao", "tim nhu the nao", "cach tim", "cach dung",
            "cach su dung", "huong dan", "dung sao", "sai sao", "xai sao",
            "help", "how to use", "how to search", "cach tim phong hieu qua",
            "cach xem chi tiet phong", "doi ngon ngu o dau", "where to change language",
            "how to view room details", "how to search effectively"
        };

        private static AiRoomSearchResult? TryHandleFaqOrClarify(string norm)
        {
            if (string.IsNullOrWhiteSpace(norm) || VagueIntentPhrases.Contains(norm))
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Bạn có thể cho tôi biết khu vực (hoặc trường học), mức giá và loại phòng mà bạn muốn tìm không?",
                    false,
                    Intent: "clarify",
                    GoiY: new List<string>
                    {
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng dưới 4 triệu Bình Thạnh",
                        "Ký túc xá giá rẻ gần trường",
                        "Phòng phù hợp với tôi"
                    });
            }

            if (GreetingPhrases.Contains(norm))
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Chào bạn 👋! Bạn hãy nhập khu vực/trường học, mức giá và loại phòng mong muốn, hoặc hỏi \"Phòng phù hợp với tôi\" để mình gợi ý nhanh nhé.",
                    false,
                    Intent: "faq",
                    GoiY: new List<string>
                    {
                        "Phòng phù hợp với tôi",
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng dưới 4 triệu Bình Thạnh",
                        "Ký túc xá giá rẻ gần trường"
                    });
            }

            if (norm.Contains("chi tiet phong") || norm.Contains("room details"))
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Khi trợ lý gợi ý phòng, bạn bấm nút \"Xem chi tiết\" trên thẻ phòng để xem đầy đủ ảnh, giá điện nước, bản đồ, đánh giá và liên hệ chủ trọ.",
                    false,
                    Intent: "faq",
                    GoiY: new List<string>
                    {
                        "Phòng phù hợp với tôi",
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng dưới 4 triệu Bình Thạnh",
                        "Phòng trống mới đăng"
                    });
            }

            if (norm.Contains("ngon ngu") || norm.Contains("language"))
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Bạn có thể đổi ngôn ngữ VI / EN ở nút chuyển ngôn ngữ trên thanh điều hướng (Web) hoặc mục Cá nhân (App). Hệ thống vẫn hiểu và tìm chính xác.",
                    false,
                    Intent: "faq",
                    GoiY: new List<string>
                    {
                        "Phòng phù hợp với tôi",
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng riêng có vệ sinh riêng",
                        "Phòng trống mới đăng"
                    });
            }

            var wordCount = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            var hasCriteriaToken = Regex.IsMatch(
                norm,
                @"(\d|\b(hutech|quan|q\s*\d|thu duc|binh thanh|go vap|tan binh|tan phu|phu nhuan|trieu|tr|cu|gia|duoi|tren|ky tuc xa|ktx|phong rieng|phong trong|moi dang|ve sinh|ban cong|may lanh|gac|studio|noi that|gan truong|phu hop)\b)");

            if (wordCount <= 7 && !hasCriteriaToken && FaqPhrases.Any(p => norm == p || norm.Contains(p)))
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    "Bạn chỉ cần nhập tự nhiên khu vực/trường học, tầm giá và tiện ích (VD: \"Phòng gần HUTECH dưới 3 triệu, vệ sinh riêng\"), hoặc hỏi tiếp về các phòng vừa xem như \"cái nào rẻ nhất?\", \"điện nước bao nhiêu?\".",
                    false,
                    Intent: "faq",
                    GoiY: new List<string>
                    {
                        "Phòng phù hợp với tôi",
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng dưới 4 triệu Bình Thạnh",
                        "Ký túc xá giá rẻ gần trường"
                    });
            }

            return null;
        }

        private static bool IsRecommendIntent(string norm)
        {
            if (string.IsNullOrWhiteSpace(norm)) return false;
            return ContainsAny(
                norm,
                "phu hop voi toi",
                "phu hop voi minh",
                "goi y cho toi",
                "goi y cho minh",
                "hop voi toi",
                "hop voi minh",
                "danh cho toi",
                "danh cho minh",
                "phong nao hop",
                "nen chon phong nao",
                "tu van cho toi",
                "sinh vien nam 1 nen o dau",
                "rooms suited for me",
                "recommended for me");
        }

        private static bool IsFollowupIntent(string norm, AiRoomSearchRequest? request)
        {
            if (string.IsNullOrWhiteSpace(norm) || request == null) return false;
            var hasLastRooms = request.LastRoomIds != null && request.LastRoomIds.Count > 0;
            var hasCheaperContext = hasLastRooms || request.LastGiaMax.HasValue;

            if (hasCheaperContext && ContainsAny(
                    norm,
                    "re hon", "thap hon", "mem hon", "gia re hon", "re hon chut", "phong nao re hon", "cheaper"))
            {
                return true;
            }

            if (!hasLastRooms) return false;

            if (Regex.IsMatch(norm, @"\b(phong\s*(?:dau|thu\s*[1-9]|so\s*[1-9]|cuoi)|cai\s*(?:dau|thu\s*[1-9]|so\s*[1-9]|cuoi)|id\s*\d+)\b"))
            {
                return true;
            }

            return ContainsAny(
                norm,
                "cai nao re nhat", "phong nao re nhat", "re nhat",
                "cai nao dat nhat", "dat nhat", "mac nhat",
                "rong nhat", "lon nhat", "gan nhat", "so sanh",
                "dien nuoc", "gia dien", "gia nuoc", "tien dien", "tien nuoc",
                "tien coc", "dat coc", "giu phong", "bao nhieu m2", "dien tich",
                "tien ich xung quanh", "xung quanh co gi", "gan do co gi",
                "cach bao nhieu", "bao xa", "may km", "bao nhieu km", "khoang cach",
                "co ban cong khong", "co may lanh khong", "co ve sinh rieng khong");
        }

        private async Task<AiRoomSearchResult?> HandleFollowupAsync(
            string rawQuery,
            string norm,
            AiRoomSearchRequest request)
        {
            var lastIds = (request.LastRoomIds ?? new List<int>())
                .Where(id => id > 0)
                .Distinct()
                .Take(15)
                .ToList();

            // Nhánh "rẻ hơn chút đi / có phòng nào rẻ hơn không"
            if (ContainsAny(norm, "re hon", "thap hon", "mem hon", "gia re hon", "cheaper"))
            {
                var allAvailable = await LoadAvailableRoomsAsync();
                decimal? targetMax = null;
                if (lastIds.Count > 0)
                {
                    var prevPrices = await _db.PhongTro
                        .AsNoTracking()
                        .Where(p => lastIds.Contains(p.Id))
                        .Select(p => p.Gia)
                        .ToListAsync();
                    if (prevPrices.Count > 0)
                    {
                        targetMax = Math.Max(500_000m, prevPrices.Min() - 100_000m);
                    }
                }
                else if (request.LastGiaMax.HasValue)
                {
                    targetMax = Math.Max(500_000m, request.LastGiaMax.Value - 500_000m);
                }

                var khuVuc = request.LastKhuVuc != null ? NormalizeAreas(request.LastKhuVuc) : new List<string>();
                var matchedSchools = FindMatchedSchools(khuVuc, request.LastTruongKey, rawQuery);
                if (khuVuc.Count == 0 && !string.IsNullOrWhiteSpace(request.LastTruongKey))
                {
                    foreach (var (kw, _, defaultAreas, _) in TruongMappings)
                    {
                        if (kw.Equals(request.LastTruongKey, StringComparison.OrdinalIgnoreCase))
                        {
                            khuVuc.AddRange(defaultAreas);
                            break;
                        }
                    }
                    khuVuc = NormalizeAreas(khuVuc);
                }

                var cheaperCriteria = new AiCriteria
                {
                    LaYeuCauHopLe = true,
                    KhuVuc = khuVuc,
                    GiaMax = targetMax,
                    SapXep = "gia_tang"
                };

                var found = FilterRoomsExact(allAvailable, cheaperCriteria, matchedSchools);
                var sorted = SortRooms(found, "gia_tang").Take(6).ToList();
                var matches = await BuildRoomMatchesAsync(sorted, matchedSchools);
                var truongKey = matchedSchools.MatchedKeywords.FirstOrDefault() ?? request.LastTruongKey;

                if (matches.Count > 0)
                {
                    var msg = targetMax.HasValue
                        ? $"Tìm thấy {matches.Count} phòng giá rẻ hơn (≤ {FormatVnd(targetMax.Value)}):"
                        : $"Tìm thấy {matches.Count} phòng theo mức giá thấp đến cao:";
                    return new AiRoomSearchResult(
                        matches,
                        BuildCriteriaChips(cheaperCriteria),
                        msg,
                        false,
                        Intent: "followup",
                        GoiY: BuildDynamicSuggestions("followup", cheaperCriteria, matches, truongKey),
                        LastTruongKey: truongKey,
                        LastKhuVuc: khuVuc.Count > 0 ? khuVuc : request.LastKhuVuc);
                }

                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    BuildCriteriaChips(cheaperCriteria),
                    targetMax.HasValue
                        ? $"Chưa có phòng nào còn trống rẻ hơn mức {FormatVnd(targetMax.Value)} ở khu vực vừa rồi."
                        : "Chưa có phòng nào rẻ hơn ở khu vực vừa rồi.",
                    false,
                    Intent: "empty",
                    GoiY: new List<string>
                    {
                        "Ký túc xá giá rẻ gần trường",
                        "Phòng trống gần Thủ Đức",
                        "Phòng phù hợp với tôi",
                        "Phòng trống mới đăng"
                    },
                    LastTruongKey: truongKey,
                    LastKhuVuc: khuVuc.Count > 0 ? khuVuc : request.LastKhuVuc);
            }

            if (lastIds.Count == 0) return null;

            var roomsMap = await _db.PhongTro
                .Include(p => p.ChuTro)
                .AsNoTracking()
                .Where(p => lastIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);

            var orderedRooms = lastIds
                .Where(roomsMap.ContainsKey)
                .Select(id => roomsMap[id])
                .ToList();

            if (orderedRooms.Count == 0) return null;

            var matchedSchoolsFollow = FindMatchedSchools(
                request.LastKhuVuc ?? new List<string>(),
                request.LastTruongKey,
                rawQuery);
            var truongKeyFollow = matchedSchoolsFollow.MatchedKeywords.FirstOrDefault() ?? request.LastTruongKey;
            var matchesAll = await BuildRoomMatchesAsync(orderedRooms, matchedSchoolsFollow);

            // Hỏi so sánh nhanh: rẻ nhất / đắt nhất / rộng nhất / gần nhất
            if (ContainsAny(norm, "re nhat", "gia thap nhat"))
            {
                var best = matchesAll.OrderBy(m => m.PhongTro.Gia).First();
                var text = $"Trong {matchesAll.Count} phòng vừa xem, phòng rẻ nhất là \"{ShortDesc(best.PhongTro.MoTa)}\" với giá {FormatVnd(best.PhongTro.Gia)}/tháng tại {best.PhongTro.DiaChi}.";
                return new AiRoomSearchResult(
                    new List<RoomMatch> { best },
                    new List<string>(),
                    text,
                    false,
                    Intent: "followup",
                    GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), new List<RoomMatch> { best }, truongKeyFollow),
                    LastTruongKey: truongKeyFollow,
                    LastKhuVuc: request.LastKhuVuc);
            }

            if (ContainsAny(norm, "dat nhat", "mac nhat", "gia cao nhat"))
            {
                var best = matchesAll.OrderByDescending(m => m.PhongTro.Gia).First();
                var text = $"Trong {matchesAll.Count} phòng vừa xem, phòng giá cao nhất là \"{ShortDesc(best.PhongTro.MoTa)}\" với giá {FormatVnd(best.PhongTro.Gia)}/tháng.";
                return new AiRoomSearchResult(
                    new List<RoomMatch> { best },
                    new List<string>(),
                    text,
                    false,
                    Intent: "followup",
                    GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), new List<RoomMatch> { best }, truongKeyFollow),
                    LastTruongKey: truongKeyFollow,
                    LastKhuVuc: request.LastKhuVuc);
            }

            if (ContainsAny(norm, "rong nhat", "lon nhat"))
            {
                var withArea = matchesAll
                    .Where(m => m.PhongTro.ChieuDai is > 0 && m.PhongTro.ChieuRong is > 0)
                    .OrderByDescending(m => m.PhongTro.ChieuDai!.Value * m.PhongTro.ChieuRong!.Value)
                    .FirstOrDefault();

                if (withArea == null)
                {
                    return new AiRoomSearchResult(
                        matchesAll,
                        new List<string>(),
                        "Các phòng vừa xem hiện chưa cập nhật kích thước dài × rộng nên chưa so sánh được diện tích.",
                        false,
                        Intent: "followup",
                        GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), matchesAll, truongKeyFollow),
                        LastTruongKey: truongKeyFollow,
                        LastKhuVuc: request.LastKhuVuc);
                }

                var area = withArea.PhongTro.ChieuDai!.Value * withArea.PhongTro.ChieuRong!.Value;
                return new AiRoomSearchResult(
                    new List<RoomMatch> { withArea },
                    new List<string>(),
                    $"Phòng rộng nhất trong danh sách vừa xem là \"{ShortDesc(withArea.PhongTro.MoTa)}\" ({area:0.#} m², giá {FormatVnd(withArea.PhongTro.Gia)}/tháng).",
                    false,
                    Intent: "followup",
                    GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), new List<RoomMatch> { withArea }, truongKeyFollow),
                    LastTruongKey: truongKeyFollow,
                    LastKhuVuc: request.LastKhuVuc);
            }

            if (ContainsAny(norm, "gan nhat"))
            {
                var withDist = matchesAll.Where(m => m.KhoangCach > 0).OrderBy(m => m.KhoangCach).FirstOrDefault();
                if (withDist == null)
                {
                    return new AiRoomSearchResult(
                        matchesAll,
                        new List<string>(),
                        "Chưa có mốc trường học hoặc tọa độ phòng để đo khoảng cách gần nhất. Bạn thử hỏi kèm tên trường (VD: \"cách HUTECH bao nhiêu km\") nhé.",
                        false,
                        Intent: "followup",
                        GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), matchesAll, truongKeyFollow),
                        LastTruongKey: truongKeyFollow,
                        LastKhuVuc: request.LastKhuVuc);
                }

                return new AiRoomSearchResult(
                    new List<RoomMatch> { withDist },
                    new List<string>(),
                    $"Phòng gần trường nhất là \"{ShortDesc(withDist.PhongTro.MoTa)}\" (~{withDist.KhoangCach:0.0} km, giá {FormatVnd(withDist.PhongTro.Gia)}/tháng).",
                    false,
                    Intent: "followup",
                    GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), new List<RoomMatch> { withDist }, truongKeyFollow),
                    LastTruongKey: truongKeyFollow,
                    LastKhuVuc: request.LastKhuVuc);
            }

            // Hỏi chi tiết 1 phòng cụ thể ("phòng đầu", "phòng số 2", "id 5") hoặc top 3 phòng vừa xem
            var targetMatches = SelectReferencedRooms(norm, matchesAll);
            var targetIds = targetMatches.Select(m => m.PhongTro.Id).ToList();
            var amenitiesByRoom = await _db.TienIchXungQuanh
                .AsNoTracking()
                .Where(t => targetIds.Contains(t.PhongTroId))
                .OrderBy(t => t.KhoangCachMet)
                .ToListAsync();

            var lines = new List<string>();
            foreach (var m in targetMatches.Take(3))
            {
                lines.Add(FormatRoomFactsLine(m, norm, amenitiesByRoom.Where(a => a.PhongTroId == m.PhongTro.Id).ToList()));
            }

            return new AiRoomSearchResult(
                targetMatches.Count == 1 ? targetMatches : new List<RoomMatch>(),
                new List<string>(),
                string.Join("\n", lines),
                false,
                Intent: "followup",
                GoiY: BuildDynamicSuggestions("followup", new AiCriteria(), targetMatches, truongKeyFollow),
                LastTruongKey: truongKeyFollow,
                LastKhuVuc: request.LastKhuVuc);
        }

        private static List<RoomMatch> SelectReferencedRooms(string norm, List<RoomMatch> matches)
        {
            var idMatch = Regex.Match(norm, @"\bid\s*(\d+)\b");
            if (idMatch.Success && int.TryParse(idMatch.Groups[1].Value, out var explicitId))
            {
                var found = matches.FirstOrDefault(m => m.PhongTro.Id == explicitId);
                if (found != null) return new List<RoomMatch> { found };
            }

            if (ContainsAny(norm, "phong dau", "cai dau", "phong thu 1", "phong so 1", "cai thu 1", "cai so 1"))
            {
                return new List<RoomMatch> { matches[0] };
            }

            if (ContainsAny(norm, "phong cuoi", "cai cuoi"))
            {
                return new List<RoomMatch> { matches[^1] };
            }

            var ordMatch = Regex.Match(norm, @"\b(?:phong|cai)\s*(?:thu|so)\s*(\d+)\b");
            if (ordMatch.Success && int.TryParse(ordMatch.Groups[1].Value, out var idx) && idx >= 1 && idx <= matches.Count)
            {
                return new List<RoomMatch> { matches[idx - 1] };
            }

            // Nếu câu hỏi về 1 phòng mà không nói số thứ tự, lấy tối đa 3 phòng đầu để trả lời gọn
            return matches.Take(3).ToList();
        }

        private static string FormatRoomFactsLine(RoomMatch m, string norm, List<TienIchXungQuanh> amenities)
        {
            var p = m.PhongTro;
            var parts = new List<string>();

            var askUtility = ContainsAny(norm, "dien nuoc", "gia dien", "gia nuoc", "tien dien", "tien nuoc");
            var askDeposit = ContainsAny(norm, "tien coc", "dat coc", "giu phong");
            var askArea = ContainsAny(norm, "dien tich", "bao nhieu m2", "rong");
            var askDist = ContainsAny(norm, "cach bao nhieu", "bao xa", "may km", "bao nhieu km", "khoang cach");
            var askAmenities = ContainsAny(norm, "tien ich xung quanh", "xung quanh", "gan do co gi");
            var askFeatures = ContainsAny(norm, "ban cong", "may lanh", "dieu hoa", "ve sinh");

            if (askUtility || (!askDeposit && !askArea && !askDist && !askAmenities && !askFeatures))
            {
                var dien = p.GiaDien is > 0 ? $"{FormatVnd(p.GiaDien.Value)}/kWh" : "chưa cập nhật";
                var nuoc = p.GiaNuoc is > 0 ? $"{FormatVnd(p.GiaNuoc.Value)}/m³" : "chưa cập nhật";
                parts.Add($"Điện: {dien}, Nước: {nuoc}");
            }

            if (askDeposit)
            {
                var coc = p.TienCoc is > 0 ? FormatVnd(p.TienCoc.Value) : "chưa cập nhật";
                var giu = p.SoNgayGiuPhong is > 0 ? $"{p.SoNgayGiuPhong.Value} ngày" : "chưa cập nhật";
                parts.Add($"Tiền cọc hiện tại: {coc} (giữ phòng: {giu})");
            }

            if (askArea)
            {
                var dt = (p.ChieuDai is > 0 && p.ChieuRong is > 0)
                    ? $"{(p.ChieuDai.Value * p.ChieuRong.Value):0.#} m² ({p.ChieuDai:0.#}×{p.ChieuRong:0.#}m)"
                    : "chưa cập nhật";
                parts.Add($"Diện tích: {dt}");
            }

            if (askDist)
            {
                var kc = m.KhoangCach > 0
                    ? $"~{m.KhoangCach:0.0} km"
                    : "chưa cập nhật (thiếu tọa độ hoặc mốc trường)";
                parts.Add($"Cách trường: {kc}");
            }

            if (askFeatures)
            {
                var moTaNorm = NormalizeText(p.MoTa);
                var mayLanh = ContainsAny(moTaNorm, "may lanh", "dieu hoa", "inverter") ? "có nhắc trong mô tả" : "chưa cập nhật trong mô tả";
                parts.Add($"Vệ sinh riêng: {(p.CoNhaVeSinh ? "Có" : "Không")}, Ban công: {(p.CoBanCong ? "Có" : "Không")}, Máy lạnh: {mayLanh}");
            }

            if (askAmenities)
            {
                if (amenities.Count == 0)
                {
                    parts.Add("Tiện ích xung quanh: chưa cập nhật");
                }
                else
                {
                    var top = amenities
                        .Take(4)
                        .Select(a => $"{(string.IsNullOrWhiteSpace(a.Ten) ? a.Loai : a.Ten)} ({a.KhoangCachMet}m)");
                    parts.Add("Xung quanh: " + string.Join(", ", top));
                }
            }

            if (parts.Count == 0)
            {
                parts.Add($"Giá: {FormatVnd(p.Gia)}/tháng");
            }

            return $"• {ShortDesc(p.MoTa)} ({FormatVnd(p.Gia)}/tháng): {string.Join(" | ", parts)}.";
        }

        private async Task<AiRoomSearchResult> HandleRecommendAsync(
            string rawQuery,
            string norm,
            AiRoomSearchRequest? request,
            string? userId)
        {
            AiCriteria explicitCriteria;
            bool usedFallback;
            try
            {
                (explicitCriteria, usedFallback) = await ExtractCriteriaWithFallbackAsync(rawQuery, request?.LichSu);
            }
            catch
            {
                explicitCriteria = SafeParseFallback(rawQuery);
                usedFallback = true;
            }

            var hasExplicit = HasExplicitFilterCriteria(explicitCriteria);
            var profile = !string.IsNullOrWhiteSpace(userId)
                ? await LoadUserPreferenceProfileAsync(userId)
                : UserPreferenceProfile.Empty;

            if (!profile.HasSignals && !hasExplicit)
            {
                var coldMsg = string.IsNullOrWhiteSpace(userId)
                    ? "Mình chưa có dữ liệu sở thích vì bạn chưa đăng nhập. Hãy đăng nhập (hoặc cho mình biết khu vực/trường học, tầm giá và loại phòng) để mình gợi ý chuẩn hơn nhé!"
                    : "Tài khoản của bạn chưa có dữ liệu sở thích (hồ sơ ở ghép, phòng theo dõi hoặc lịch xem phòng). Hãy cho mình biết khu vực/trường học, tầm giá và loại phòng bạn muốn nhé!";
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    new List<string>(),
                    coldMsg,
                    usedFallback,
                    Intent: "clarify",
                    GoiY: new List<string>
                    {
                        "Phòng gần HUTECH dưới 3 triệu",
                        "Phòng dưới 4 triệu Bình Thạnh",
                        "Ký túc xá giá rẻ gần trường",
                        "Phòng riêng có vệ sinh riêng"
                    });
            }

            var allAvailable = await LoadAvailableRoomsAsync();
            var matchedSchools = FindMatchedSchools(explicitCriteria.KhuVuc, explicitCriteria.TuKhoa, rawQuery);

            var candidates = hasExplicit
                ? FilterRoomsExact(allAvailable, explicitCriteria, matchedSchools)
                : allAvailable;

            if (candidates.Count == 0 && hasExplicit)
            {
                candidates = FilterRoomsRelaxed(allAvailable, explicitCriteria, matchedSchools);
            }

            if (candidates.Count == 0)
            {
                return new AiRoomSearchResult(
                    new List<RoomMatch>(),
                    BuildCriteriaChips(explicitCriteria),
                    "Chưa tìm thấy phòng phù hợp với tiêu chí bạn vừa kết hợp. Bạn thử nới mức giá hoặc đổi khu vực nhé!",
                    usedFallback,
                    Intent: "empty",
                    GoiY: BuildDynamicSuggestions("empty", explicitCriteria, new List<RoomMatch>(), null));
            }

            var rankedRooms = profile.HasSignals
                ? candidates
                    .OrderByDescending(p => ScoreRoomAgainstProfile(p, profile))
                    .ThenByDescending(p => p.IsVip)
                    .ThenByDescending(p => p.Id)
                    .Take(6)
                    .ToList()
                : SortRooms(candidates, explicitCriteria.SapXep).Take(6).ToList();

            var matches = await BuildRoomMatchesAsync(rankedRooms, matchedSchools);
            var lyDo = profile.HasSignals ? profile.BuildReasonText() : null;
            var thongBao = profile.HasSignals
                ? $"Dựa trên hồ sơ của bạn, mình gợi ý {matches.Count} phòng phù hợp nhất:"
                : $"Tìm thấy {matches.Count} phòng phù hợp với mô tả của bạn:";

            if (!usedFallback && matches.Count > 0)
            {
                var apiKey = ResolveGeminiApiKey(_configuration);
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    var advised = await TryRankAndAdviseWithGeminiAsync(
                        rawQuery,
                        matches,
                        false,
                        apiKey,
                        profile.HasSignals ? profile.BuildAnonymizedSummary() : null);
                    if (advised != null)
                    {
                        matches = advised.Value.RankedMatches;
                        if (!string.IsNullOrWhiteSpace(advised.Value.ThongBao))
                        {
                            thongBao = advised.Value.ThongBao;
                        }
                    }
                }
            }

            var truongKey = matchedSchools.MatchedKeywords.FirstOrDefault() ?? request?.LastTruongKey;
            var khuVuc = explicitCriteria.KhuVuc.Count > 0
                ? explicitCriteria.KhuVuc
                : (profile.KhuVucs.Count > 0 ? profile.KhuVucs.Take(2).ToList() : request?.LastKhuVuc);

            return new AiRoomSearchResult(
                matches,
                BuildCriteriaChips(explicitCriteria),
                thongBao,
                usedFallback,
                Intent: "recommend",
                GoiY: BuildDynamicSuggestions("recommend", explicitCriteria, matches, truongKey),
                LyDoCaNhanHoa: lyDo,
                LastTruongKey: truongKey,
                LastKhuVuc: khuVuc);
        }

        private static bool HasExplicitFilterCriteria(AiCriteria c)
        {
            return c.KhuVuc.Count > 0 ||
                   c.GiaMin.HasValue ||
                   c.GiaMax.HasValue ||
                   c.DienTichMin.HasValue ||
                   !string.IsNullOrWhiteSpace(c.LoaiHinh) ||
                   c.CoNhaVeSinh == true ||
                   c.CoBanCong == true ||
                   c.CoMayLanh == true ||
                   c.CoGacLung == true ||
                   c.CoChoDeXe == true ||
                   c.SapXep != "mac_dinh" ||
                   !string.IsNullOrWhiteSpace(c.TuKhoa);
        }

        private async Task<UserPreferenceProfile> LoadUserPreferenceProfileAsync(string userId)
        {
            var profile = new UserPreferenceProfile();
            var areaCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var prices = new List<decimal>();
            var loaiHinhCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            void AddAreasFromText(string? text, int weight)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                var n = NormalizeText(text);
                foreach (var (pattern, tenChuan) in KhuVucPatterns)
                {
                    if (Regex.IsMatch(n, pattern))
                    {
                        areaCounts[tenChuan] = areaCounts.GetValueOrDefault(tenChuan) + weight;
                    }
                }
            }

            // 1. HoSoOGheps (tín hiệu trực tiếp nhất về ngân sách & khu vực mong muốn)
            var hoSo = await _db.HoSoOGheps
                .AsNoTracking()
                .FirstOrDefaultAsync(h => h.UserId == userId);

            if (hoSo != null)
            {
                profile.Sources.Add("hồ sơ ở ghép");
                AddAreasFromText(hoSo.KhuVucMongMuon, 3);
                if (hoSo.NganSachToiDa > 0)
                {
                    prices.Add(hoSo.NganSachToiDa);
                    profile.BudgetCap = hoSo.NganSachToiDa;
                }
                else if (hoSo.GiaChiaMoiNguoi is > 0)
                {
                    prices.Add(hoSo.GiaChiaMoiNguoi.Value);
                    profile.BudgetCap = hoSo.GiaChiaMoiNguoi.Value;
                }

                profile.PreferNauAn = hoSo.CoNauAn;
                profile.PreferPet = hoSo.CoNuoiPet;
                if (!hoSo.DaCoPhong)
                {
                    loaiHinhCounts[nameof(LoaiHinhPhong.PhongRieng)] =
                        loaiHinhCounts.GetValueOrDefault(nameof(LoaiHinhPhong.PhongRieng)) + 1;
                }
            }

            // 2. TheoDoiPhongTros (hành vi quan tâm rõ nhất)
            var theoDois = await _db.TheoDoiPhongTros
                .Include(t => t.PhongTro)
                .AsNoTracking()
                .Where(t => t.NguoiDungId == userId && t.PhongTro != null)
                .OrderByDescending(t => t.NgayTao)
                .Take(20)
                .ToListAsync();

            if (theoDois.Count > 0)
            {
                profile.Sources.Add($"{theoDois.Count} phòng đang theo dõi");
                var wcCount = 0;
                var balconyCount = 0;
                var acCount = 0;

                foreach (var td in theoDois)
                {
                    var p = td.PhongTro;
                    profile.FollowedRoomIds.Add(p.Id);
                    prices.Add(p.Gia);
                    AddAreasFromText(p.DiaChi, 2);
                    var lh = p.LoaiHinh.ToString();
                    loaiHinhCounts[lh] = loaiHinhCounts.GetValueOrDefault(lh) + 2;
                    if (p.CoNhaVeSinh) wcCount++;
                    if (p.CoBanCong) balconyCount++;
                    if (ContainsAny(NormalizeText(p.MoTa), "may lanh", "dieu hoa", "inverter")) acCount++;
                }

                if (wcCount * 2 >= theoDois.Count) profile.PreferVeSinh = true;
                if (balconyCount * 2 >= theoDois.Count) profile.PreferBanCong = true;
                if (acCount * 2 >= theoDois.Count) profile.PreferMayLanh = true;
            }

            // 3. LichXemPhongs (tín hiệu quan tâm bổ sung)
            var lichXems = await _db.LichXemPhongs
                .Include(l => l.PhongTro)
                .AsNoTracking()
                .Where(l => l.NguoiDatId == userId && l.PhongTro != null)
                .OrderByDescending(l => l.NgayTao)
                .Take(10)
                .ToListAsync();

            if (lichXems.Count > 0)
            {
                profile.Sources.Add($"{lichXems.Count} lịch xem phòng");
                foreach (var lx in lichXems)
                {
                    var p = lx.PhongTro;
                    prices.Add(p.Gia);
                    AddAreasFromText(p.DiaChi, 1);
                    var lh = p.LoaiHinh.ToString();
                    loaiHinhCounts[lh] = loaiHinhCounts.GetValueOrDefault(lh) + 1;
                }
            }

            // 4. DanhGias >= 4 sao (nếu chưa có 2 nguồn chính hoặc làm tín hiệu phụ)
            var danhGiaCao = await _db.DanhGias
                .Include(d => d.PhongTro)
                .AsNoTracking()
                .Where(d => d.UserId == userId && d.Sao >= 4 && d.PhongTro != null)
                .OrderByDescending(d => d.NgayTao)
                .Take(10)
                .ToListAsync();

            if (danhGiaCao.Count > 0)
            {
                if (profile.Sources.Count == 0) profile.Sources.Add("các phòng bạn đánh giá cao");
                foreach (var dg in danhGiaCao)
                {
                    var p = dg.PhongTro!;
                    prices.Add(p.Gia);
                    AddAreasFromText(p.DiaChi, 1);
                }
            }

            // 5. Fallback yếu nhất: chỉ tách tên quận/huyện từ AppUser.DiaChi (không giữ địa chỉ chi tiết)
            if (areaCounts.Count == 0)
            {
                var userDiaChi = await _db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.DiaChi)
                    .FirstOrDefaultAsync();

                var beforeCount = areaCounts.Count;
                AddAreasFromText(userDiaChi, 1);
                if (areaCounts.Count > beforeCount)
                {
                    profile.Sources.Add("khu vực trong hồ sơ cá nhân");
                }
            }

            profile.KhuVucs = areaCounts
                .OrderByDescending(kv => kv.Value)
                .Select(kv => kv.Key)
                .Take(3)
                .ToList();

            if (prices.Count > 0)
            {
                profile.MinGia = prices.Min();
                profile.MaxGia = prices.Max();
                profile.AvgGia = prices.Average();
            }

            if (loaiHinhCounts.Count > 0)
            {
                profile.LoaiHinh = loaiHinhCounts.OrderByDescending(x => x.Value).First().Key;
            }

            return profile;
        }

        private static double ScoreRoomAgainstProfile(PhongTro p, UserPreferenceProfile profile)
        {
            double score = 0;

            if (profile.KhuVucs.Count > 0)
            {
                var diaChiNorm = NormalizeText(p.DiaChi);
                var moTaNorm = NormalizeText(p.MoTa);
                var matchedIdx = -1;
                for (var i = 0; i < profile.KhuVucs.Count; i++)
                {
                    if (MatchesSingleArea(profile.KhuVucs[i], diaChiNorm, moTaNorm, p, new MatchedSchoolGroup(new(), new(), new())))
                    {
                        matchedIdx = i;
                        break;
                    }
                }
                if (matchedIdx == 0) score += 35;
                else if (matchedIdx > 0) score += 25;
            }

            var targetPrice = profile.BudgetCap ?? profile.AvgGia;
            if (targetPrice is > 0)
            {
                var low = (profile.MinGia ?? targetPrice.Value) * 0.75m;
                var high = (profile.MaxGia ?? targetPrice.Value) * 1.25m;
                if (p.Gia >= low && p.Gia <= high)
                {
                    score += 25;
                    var diffRatio = (double)(Math.Abs(p.Gia - targetPrice.Value) / targetPrice.Value);
                    score += Math.Max(0, 10 * (1.0 - Math.Min(1.0, diffRatio)));
                }
                else if (p.Gia <= targetPrice.Value * 1.4m)
                {
                    score += 8;
                }
            }

            if (!string.IsNullOrEmpty(profile.LoaiHinh) &&
                p.LoaiHinh.ToString().Equals(profile.LoaiHinh, StringComparison.Ordinal))
            {
                score += 15;
            }

            if (profile.PreferVeSinh && p.CoNhaVeSinh) score += 5;
            if (profile.PreferBanCong && p.CoBanCong) score += 5;

            var descNorm = NormalizeText(p.MoTa);
            if (profile.PreferMayLanh && ContainsAny(descNorm, "may lanh", "dieu hoa", "inverter")) score += 4;
            if (profile.PreferNauAn && ContainsAny(descNorm, "nau an", "ke bep", "bep")) score += 4;
            if (profile.PreferPet && ContainsAny(descNorm, "thu cung", "nuoi meo", "nuoi cho", "pet")) score += 4;

            if (!profile.FollowedRoomIds.Contains(p.Id)) score += 8;

            return score;
        }

        private static List<string> BuildDynamicSuggestions(
            string intent,
            AiCriteria criteria,
            List<RoomMatch> matches,
            string? truongKey)
        {
            var list = new List<string>();
            void Add(string s)
            {
                if (!string.IsNullOrWhiteSpace(s) && !list.Contains(s)) list.Add(s);
            }

            if (intent is "search" or "recommend" && matches.Count > 0)
            {
                if (matches.Count >= 2) Add("Cái nào rẻ nhất?");
                Add("Phòng đầu điện nước bao nhiêu?");
                Add("Có phòng nào rẻ hơn không?");
                if (!string.IsNullOrWhiteSpace(truongKey))
                    Add("Phòng đầu cách trường bao nhiêu km?");
                else
                    Add("Phòng phù hợp với tôi");
            }
            else if (intent == "followup")
            {
                Add("Phòng đầu tiền cọc bao nhiêu?");
                Add("Phòng đầu tiện ích xung quanh có gì?");
                Add("Có phòng nào rẻ hơn không?");
                Add("Phòng phù hợp với tôi");
            }
            else if (intent == "empty")
            {
                if (criteria.GiaMax.HasValue)
                {
                    var bumpedM = Math.Ceiling((double)criteria.GiaMax.Value / 1_000_000d + 1d);
                    Add($"Phòng dưới {bumpedM:0} triệu");
                }
                Add("Phòng dưới 4 triệu Bình Thạnh");
                Add("Phòng trống gần Thủ Đức");
                Add("Phòng phù hợp với tôi");
            }
            else
            {
                Add("Phòng phù hợp với tôi");
                Add("Phòng gần HUTECH dưới 3 triệu");
                Add("Phòng dưới 4 triệu Bình Thạnh");
                Add("Ký túc xá giá rẻ gần trường");
            }

            return list.Take(4).ToList();
        }

        private static string BuildAnonymizedHistoryBlock(List<AiChatTurnDto>? lichSu)
        {
            if (lichSu == null || lichSu.Count == 0) return "";
            var recent = lichSu
                .Where(t => !string.IsNullOrWhiteSpace(t.Text))
                .TakeLast(4)
                .Select(t =>
                {
                    var role = t.Role.Equals("user", StringComparison.OrdinalIgnoreCase) ? "User" : "Assistant";
                    var text = t.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                    if (text.Length > 180) text = text[..180] + "...";
                    return $"- {role}: {text}";
                })
                .ToList();

            return recent.Count == 0
                ? ""
                : "Ngữ cảnh hội thoại gần nhất (tối đa 4 lượt):\n" + string.Join("\n", recent) + "\n\n";
        }

        private static string ShortDesc(string? moTa)
        {
            var s = (moTa ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= 55 ? s : s[..52] + "...";
        }

        private sealed class UserPreferenceProfile
        {
            public static readonly UserPreferenceProfile Empty = new();

            public List<string> Sources { get; } = new();
            public List<string> KhuVucs { get; set; } = new();
            public decimal? MinGia { get; set; }
            public decimal? MaxGia { get; set; }
            public decimal? AvgGia { get; set; }
            public decimal? BudgetCap { get; set; }
            public string? LoaiHinh { get; set; }
            public bool PreferVeSinh { get; set; }
            public bool PreferBanCong { get; set; }
            public bool PreferMayLanh { get; set; }
            public bool PreferNauAn { get; set; }
            public bool PreferPet { get; set; }
            public HashSet<int> FollowedRoomIds { get; } = new();

            public bool HasSignals => Sources.Count > 0;

            public string BuildReasonText()
            {
                var hints = new List<string>();
                if (KhuVucs.Count > 0) hints.Add("khu " + string.Join(", ", KhuVucs.Take(2)));
                if (MinGia.HasValue && MaxGia.HasValue)
                {
                    var lowM = (double)MinGia.Value / 1_000_000d;
                    var highM = (double)MaxGia.Value / 1_000_000d;
                    hints.Add(Math.Abs(lowM - highM) < 0.1
                        ? $"tầm {highM:0.#} triệu"
                        : $"tầm {lowM:0.#}–{highM:0.#} triệu");
                }
                var detail = hints.Count > 0 ? $" ({string.Join(", ", hints)})" : "";
                return $"Dựa trên {string.Join(", ", Sources.Take(2))}{detail}";
            }

            public string BuildAnonymizedSummary()
            {
                var parts = new List<string>();
                if (KhuVucs.Count > 0) parts.Add($"Khu vực: {string.Join(", ", KhuVucs)}");
                if (AvgGia.HasValue) parts.Add($"Ngân sách tham khảo: ~{FormatVnd(AvgGia.Value)}");
                if (!string.IsNullOrEmpty(LoaiHinh)) parts.Add($"Loại phòng ưu tiên: {LoaiHinh}");
                if (PreferVeSinh) parts.Add("Ưu tiên vệ sinh riêng");
                if (PreferBanCong) parts.Add("Ưu tiên ban công");
                return string.Join("; ", parts);
            }
        }

        private async Task<List<RoomMatch>> BuildRoomMatchesAsync(
            List<PhongTro> rooms,
            MatchedSchoolGroup matchedSchools)
        {
            var ids = rooms.Select(p => p.Id).ToList();
            var sao = ids.Count == 0
                ? new Dictionary<int, (double Avg, int Count)>()
                : await _db.DanhGias
                    .Where(d => ids.Contains(d.PhongTroId))
                    .GroupBy(d => d.PhongTroId)
                    .Select(g => new { g.Key, Avg = g.Average(d => d.Sao), Count = g.Count() })
                    .ToDictionaryAsync(x => x.Key, x => (x.Avg, x.Count));

            return rooms.Select(p =>
            {
                var (avg, count) = sao.TryGetValue(p.Id, out var v) ? v : (0d, 0);
                var dist = 0d;
                if (matchedSchools.Schools.Count > 0 && p.Latitude.HasValue && p.Longitude.HasValue)
                {
                    dist = matchedSchools.Schools.Min(s =>
                        TruongData.HaversineKm(s.Latitude, s.Longitude, p.Latitude.Value, p.Longitude.Value));
                }
                return new RoomMatch(p, dist, avg, count);
            }).ToList();
        }

        private static bool MatchesArea(
            List<string> khuVucs,
            string diaChiNorm,
            string moTaNorm,
            PhongTro room,
            MatchedSchoolGroup matchedSchools)
        {
            if (khuVucs.Count == 0) return true;

            foreach (var khuVuc in khuVucs)
            {
                if (MatchesSingleArea(khuVuc, diaChiNorm, moTaNorm, room, matchedSchools))
                    return true;
            }

            return false;
        }

        private static bool MatchesSingleArea(
            string khuVuc,
            string diaChiNorm,
            string moTaNorm,
            PhongTro room,
            MatchedSchoolGroup matchedSchools)
        {
            if (string.IsNullOrWhiteSpace(khuVuc)) return true;

            var kvNorm = NormalizeText(khuVuc);
            var variants = new HashSet<string>(StringComparer.Ordinal) { kvNorm };

            var qMatch = Regex.Match(kvNorm, @"^(?:quan|q)\s*(\d{1,2})$");
            if (qMatch.Success)
            {
                var so = qMatch.Groups[1].Value;
                variants.Add($"quan {so}");
                variants.Add($"q{so}");
                variants.Add($"q {so}");
            }

            if (kvNorm.Contains("khu cong nghe cao") || kvNorm == "kcnc")
            {
                variants.Add("khu cong nghe cao");
                variants.Add("kcnc");
                variants.Add("duong d1");
                variants.Add("hiep phu");
                variants.Add("tang nhon phu");
            }
            else if (kvNorm.Contains("quan 9") || kvNorm == "q9")
            {
                variants.Add("quan 9");
                variants.Add("q9");
                variants.Add("khu cong nghe cao");
                variants.Add("hiep phu");
                variants.Add("tang nhon phu");
                variants.Add("duong d1");
            }
            else if (kvNorm.Contains("thu duc") || kvNorm.Contains("quan 2"))
            {
                variants.Add("thu duc");
                variants.Add("quan 9");
                variants.Add("q9");
                variants.Add("linh trung");
                variants.Add("linh chieu");
                variants.Add("linh tay");
                variants.Add("truong tho");
                variants.Add("hiep phu");
                variants.Add("hiep binh");
                variants.Add("tang nhon phu");
                variants.Add("vo van ngan");
                variants.Add("hoang dieu 2");
                variants.Add("khu cong nghe cao");
                variants.Add("cho thu duc");
                variants.Add("kha van can");
            }

            if (variants.Any(v => ContainsWholePhrase(diaChiNorm, v) || ContainsWholePhrase(moTaNorm, v)))
                return true;

            if (matchedSchools.Schools.Count > 0 && room.Latitude.HasValue && room.Longitude.HasValue)
            {
                // Chỉ xét khoảng cách theo các cơ sở trường có quận khớp với khuVuc đang kiểm tra (nếu trường có nhiều cơ sở).
                var scopedSchools = matchedSchools.Schools
                    .Where(s =>
                    {
                        var sq = NormalizeText(s.Quan);
                        return sq == kvNorm || variants.Any(v => sq.Contains(v) || v.Contains(sq));
                    })
                    .ToList();

                var schoolsToCheck = scopedSchools.Count > 0 ? scopedSchools : matchedSchools.Schools;
                if (schoolsToCheck.Any(s =>
                    TruongData.HaversineKm(s.Latitude, s.Longitude, room.Latitude.Value, room.Longitude.Value) <= 5.0))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesKeywords(
            List<string> tuKhoa,
            string combinedNorm,
            PhongTro room,
            MatchedSchoolGroup matchedSchools)
        {
            foreach (var rawKw in tuKhoa)
            {
                var kwNorm = NormalizeText(rawKw);
                if (string.IsNullOrEmpty(kwNorm)) continue;

                if (ContainsWholePhrase(combinedNorm, kwNorm)) continue;

                // Tránh trùng chữ "cho" (cho thuê/sinh viên) với "chợ" khi người dùng tìm "gần chợ".
                if (kwNorm is "gan cho" or "cho")
                {
                    var hasCho =
                        (room.DiaChi?.Contains("chợ", StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (room.MoTa?.Contains("chợ", StringComparison.OrdinalIgnoreCase) ?? false);
                    if (hasCho) continue;
                }

                var isSchoolKw = matchedSchools.MatchedKeywords.Any(k => kwNorm.Contains(k) || k.Contains(kwNorm));
                if (isSchoolKw)
                {
                    if (matchedSchools.AreaAliases.Any(alias => ContainsWholePhrase(combinedNorm, alias)))
                        continue;

                    if (room.Latitude.HasValue && room.Longitude.HasValue &&
                        matchedSchools.Schools.Any(s =>
                            TruongData.HaversineKm(s.Latitude, s.Longitude, room.Latitude.Value, room.Longitude.Value) <= 5.0))
                        continue;
                }

                return false;
            }
            return true;
        }

        private static MatchedSchoolGroup FindMatchedSchools(List<string> khuVuc, string? tuKhoa, string rawQuery)
        {
            var probe = NormalizeText($"{string.Join(" ", khuVuc)} {tuKhoa} {rawQuery}");
            var allSchools = TruongData.GetAll();

            var schools = new List<TruongDaiHoc>();
            var aliases = new HashSet<string>(StringComparer.Ordinal);
            var keywords = new HashSet<string>(StringComparer.Ordinal);

            foreach (var (kw, schoolIds, _, areaAliases) in TruongMappings)
            {
                if (ContainsWholePhrase(probe, kw))
                {
                    keywords.Add(kw);
                    foreach (var id in schoolIds)
                    {
                        var found = allSchools.FirstOrDefault(t => t.Id == id);
                        if (found != null && schools.All(s => s.Id != found.Id))
                        {
                            schools.Add(found);
                        }
                    }
                    foreach (var a in areaAliases) aliases.Add(a);
                }
            }

            return new MatchedSchoolGroup(schools, aliases, keywords);
        }

        private static List<string> SplitKeywords(string? tuKhoa)
        {
            if (string.IsNullOrWhiteSpace(tuKhoa)) return new List<string>();
            return tuKhoa
                .Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(k => k.Trim())
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool ContainsAny(string haystackNorm, params string[] needles)
            => needles.Any(n => ContainsWholePhrase(haystackNorm, n));

        private static bool ContainsWholePhrase(string haystackNorm, string needleNorm)
        {
            if (string.IsNullOrEmpty(haystackNorm) || string.IsNullOrEmpty(needleNorm)) return false;
            return Regex.IsMatch(haystackNorm, $@"(?<![a-z0-9]){Regex.Escape(needleNorm)}(?![a-z0-9])");
        }

        internal static string NormalizeText(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            var normalized = input.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            for (var i = 0; i < normalized.Length; i++)
            {
                var ch = normalized[i];
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;

                // Dấu chấm/phẩy kẹp giữa hai chữ số là phần thập phân hoặc phân cách hàng
                // nghìn ("1.5 triệu", "1.000.000đ") -> phải giữ, nếu không máy đọc "1.5 trieu"
                // thành "1 5 trieu" rồi chỉ bắt được "5 trieu" = 5.000.000đ.
                if ((ch == '.' || ch == ',')
                    && i > 0 && i < normalized.Length - 1
                    && char.IsDigit(normalized[i - 1]) && char.IsDigit(normalized[i + 1]))
                {
                    sb.Append(ch);
                    continue;
                }

                sb.Append(ch switch
                {
                    'đ' => 'd',
                    'Đ' => 'd',
                    '²' => '2',
                    '.' or ',' or ';' or ':' or '/' or '\\' or '(' or ')' or '[' or ']' => ' ',
                    _ => char.ToLowerInvariant(ch)
                });
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        private static string FormatVnd(decimal amount) => $"{amount.ToString("N0", ViCulture)}đ";

        private static string? GetString(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.String) return null;
            var s = el.GetString()?.Trim();
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }

        private static decimal? GetDecimal(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null) return null;
            if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var num)) return num;
            if (el.ValueKind == JsonValueKind.String &&
                decimal.TryParse(el.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return null;
        }

        private static double? GetDouble(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null) return null;
            if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var num)) return num;
            if (el.ValueKind == JsonValueKind.String &&
                double.TryParse(el.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return null;
        }

        private static bool? GetBool(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el)) return null;
            return el.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String when bool.TryParse(el.GetString()?.Trim(), out var b) => b,
                _ => null
            };
        }

        private static List<string> GetStringOrList(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el)) return new List<string>();
            if (el.ValueKind == JsonValueKind.Array) return GetStringList(obj, prop);
            if (el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(s))
                {
                    return s.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim())
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .ToList();
                }
            }
            return new List<string>();
        }

        private static string? GetJoinedKeywords(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el)) return null;
            if (el.ValueKind == JsonValueKind.String)
            {
                var s = el.GetString()?.Trim();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            if (el.ValueKind == JsonValueKind.Array)
            {
                var list = GetStringList(obj, prop);
                return list.Count > 0 ? string.Join(", ", list) : null;
            }
            return null;
        }

        private static List<string> GetStringList(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out var el) || el.ValueKind != JsonValueKind.Array) return new List<string>();
            var list = new List<string>();
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var s = item.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
                }
            }
            return list;
        }

        private sealed record MatchedSchoolGroup(
            List<TruongDaiHoc> Schools,
            HashSet<string> AreaAliases,
            HashSet<string> MatchedKeywords);

        internal sealed class AiCriteria
        {
            public bool LaYeuCauHopLe { get; set; } = true;
            public List<string> KhuVuc { get; set; } = new();
            public decimal? GiaMin { get; set; }
            public decimal? GiaMax { get; set; }
            public double? DienTichMin { get; set; }
            public string? LoaiHinh { get; set; }
            public bool? CoNhaVeSinh { get; set; }
            public bool? CoBanCong { get; set; }
            public bool? CoMayLanh { get; set; }
            public bool? CoGacLung { get; set; }
            public bool? CoChoDeXe { get; set; }
            public string SapXep { get; set; } = "mac_dinh";
            public string? TuKhoa { get; set; }
            public List<string> GeminiCacTieuChi { get; set; } = new();
        }
    }
}
