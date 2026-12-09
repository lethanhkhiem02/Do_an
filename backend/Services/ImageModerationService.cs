using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Do_an_co_so.Services
{
    public class ForensicsAnalysisResult
    {
        public bool IsSuspicious { get; set; }
        public string ViolationType { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public int Confidence { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public class ExifMetadataResult
    {
        public string? Make { get; set; }
        public string? Model { get; set; }
        public string? DateTimeOriginal { get; set; }
        public string? Software { get; set; }
        public bool HasCameraExif { get; set; }
    }

    public class ModerationCheckResult
    {
        public bool IsSuccess { get; set; } = true;
        public string? ErrorMessage { get; set; }

        public List<string> ProcessedFileNames { get; set; } = new();
        public List<string> ProcessedHashes { get; set; } = new();

        public List<CanhBaoBatThuong> Warnings { get; set; } = new();
    }

    public class ImageModerationService
    {
        private readonly ApplicationDbContext _db;
        private readonly ILogger<ImageModerationService> _logger;

        private static readonly HashSet<string> DuocPhep = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".jfif", ".png", ".webp", ".bmp", ".gif"
        };

        private static readonly string[] AiBinaryMarkers =
        {
            "c2pa", "jumbf", "trainedalgorithmicmedia", "made with google ai",
            "midjourney", "dall-e", "stable diffusion", "comfyui", "automatic1111",
            "adobe firefly", "black forest labs", "flux.1", "ideogram", "leonardo.ai", "novelai"
        };

        private static readonly string[] Render3dMarkers =
        {
            "3ds max", "v-ray", "corona renderer", "sketchup", "blender",
            "lumion", "enscape", "octane render"
        };

        private static readonly string[] WebDomainMarkers =
        {
            "shutterstock", "istockphoto", "gettyimages", "dreamstime",
            "123rf", "vecteezy", "freepik", "chotot", "batdongsan",
            "alonhadat", "phongtro123"
        };

        private static readonly string[] RealCameraBrands =
        {
            "apple", "iphone", "ipad", "samsung", "sm-", "xiaomi", "redmi", "poco",
            "oppo", "vivo", "realme", "oneplus", "huawei", "honor", "pixel",
            "sony", "canon", "nikon", "fujifilm", "olympus", "panasonic",
            "leica", "asus", "nokia", "motorola", "vsmart", "tecno", "infinix", "itel"
        };

        private static readonly HashSet<(int W, int H)> StandardAiResolutions = new()
        {
            (1024, 1024), (512, 512), (768, 768),
            (1024, 1792), (1792, 1024),
            (1344, 768), (768, 1344),
            (1152, 896), (896, 1152),
            (1216, 832), (832, 1216),
            (1536, 1024), (1024, 1536),
            (1408, 768), (768, 1408),
            (1280, 896), (896, 1280)
        };

        public ImageModerationService(
            ApplicationDbContext db,
            ILogger<ImageModerationService> logger)
        {
            _db = db;
            _logger = logger;
        }

        #region 1. Giải mã ảnh, dHash 64-bit & Đọc EXIF

        /// <summary>
        /// Tính mã băm dHash (Difference Hash) 64-bit:
        /// Thu nhỏ ảnh về 9 cột x 8 dòng (thang xám), so sánh chênh lệch ánh sáng các pixel liền kề.
        /// Hỗ trợ JPG, JPEG, JFIF, PNG, BMP, GIF và WEBP qua Windows WIC.
        /// </summary>
        public ulong ComputeDHash(Stream stream)
        {
            if (stream.CanSeek) stream.Position = 0;
            byte[] bytes = ReadAllBytes(stream);
            var (w, h, bgra) = DecodeToBgraPixels(bytes);

            // Thu nhỏ ảnh bằng lấy mẫu song tuyến (bilinear) trực tiếp trên buffer BGRA
            int[,] gray = new int[9, 8];
            for (int ty = 0; ty < 8; ty++)
            {
                double sy = (ty + 0.5) * h / 8.0 - 0.5;
                int y0 = Math.Clamp((int)Math.Floor(sy), 0, h - 1);
                int y1 = Math.Clamp(y0 + 1, 0, h - 1);
                double fy = Math.Clamp(sy - y0, 0, 1);

                for (int tx = 0; tx < 9; tx++)
                {
                    double sx = (tx + 0.5) * w / 9.0 - 0.5;
                    int x0 = Math.Clamp((int)Math.Floor(sx), 0, w - 1);
                    int x1 = Math.Clamp(x0 + 1, 0, w - 1);
                    double fx = Math.Clamp(sx - x0, 0, 1);

                    double c00 = GetLuma(bgra, w, x0, y0);
                    double c10 = GetLuma(bgra, w, x1, y0);
                    double c01 = GetLuma(bgra, w, x0, y1);
                    double c11 = GetLuma(bgra, w, x1, y1);

                    double val = (c00 * (1 - fx) + c10 * fx) * (1 - fy) +
                                 (c01 * (1 - fx) + c11 * fx) * fy;
                    gray[tx, ty] = (int)Math.Round(val);
                }
            }

            ulong hash = 0;
            int bit = 0;
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    if (gray[x, y] > gray[x + 1, y])
                    {
                        hash |= (1UL << bit);
                    }
                    bit++;
                }
            }

            return hash;
        }

        private static (int Width, int Height, byte[] Bgra) DecodeToBgraPixels(byte[] bytes)
        {
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    return WicImageDecoder.DecodeToBgra(bytes);
                }
                catch
                {
                    return DecodeWithGdiPlus(bytes);
                }
            }

            throw new PlatformNotSupportedException("Giải mã pixel ảnh yêu cầu môi trường Windows WIC.");
        }

        [SupportedOSPlatform("windows")]
        private static (int Width, int Height, byte[] Bgra) DecodeWithGdiPlus(byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            using var original = new Bitmap(ms);
            using var argb = new Bitmap(original.Width, original.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(argb))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(original, 0, 0, original.Width, original.Height);
            }

            int w = argb.Width;
            int h = argb.Height;
            var rect = new Rectangle(0, 0, w, h);
            var data = argb.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bgra = new byte[checked(w * h * 4)];
                Marshal.Copy(data.Scan0, bgra, 0, bgra.Length);
                return (w, h, bgra);
            }
            finally
            {
                argb.UnlockBits(data);
            }
        }

        private static byte[] ReadAllBytes(Stream stream)
        {
            if (stream is MemoryStream ms && ms.TryGetBuffer(out var seg))
            {
                return seg.ToArray();
            }

            using var copy = new MemoryStream();
            if (stream.CanSeek) stream.Position = 0;
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        private static double GetLuma(byte[] bgra, int width, int x, int y)
        {
            int idx = (y * width + x) * 4;
            return bgra[idx] * 0.114 + bgra[idx + 1] * 0.587 + bgra[idx + 2] * 0.299;
        }

        /// <summary>
        /// Tính phần trăm tương đồng giữa hai chuỗi dHash 64-bit dựa trên khoảng cách Hamming (0 - 100%).
        /// </summary>
        public double CalculateSimilarity(ulong hash1, ulong hash2)
        {
            int distance = BitOperations.PopCount(hash1 ^ hash2);
            return ((64.0 - distance) / 64.0) * 100.0;
        }

        public string HashToHex(ulong hash) => hash.ToString("x16");

        public bool TryParseHex(string? hex, out ulong hash)
        {
            hash = 0;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            return ulong.TryParse(hex.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hash);
        }

        /// <summary>
        /// Đọc thẻ EXIF gốc từ camera (Make, Model, DateTimeOriginal, Software).
        /// </summary>
        public ExifMetadataResult ReadExifMetadata(byte[] bytes, string? fileName = null)
        {
            var exif = new ExifMetadataResult();
            if (bytes == null || bytes.Length == 0 || !OperatingSystem.IsWindows())
            {
                return exif;
            }

            try
            {
                using var ms = new MemoryStream(bytes, writable: false);
                using var image = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: false);

                foreach (var prop in image.PropertyItems)
                {
                    switch (prop.Id)
                    {
                        case 0x010F: // Camera Make
                            exif.Make ??= DecodeExifPropertyString(prop.Value);
                            break;
                        case 0x0110: // Camera Model
                            exif.Model ??= DecodeExifPropertyString(prop.Value);
                            break;
                        case 0x9003: // DateTimeOriginal
                            exif.DateTimeOriginal ??= DecodeExifPropertyString(prop.Value);
                            break;
                        case 0x0131: // Software
                            exif.Software ??= DecodeExifPropertyString(prop.Value);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "[EXIF] Không thể đọc PropertyItems cho '{FileName}'.", fileName ?? "(stream)");
            }

            exif.HasCameraExif = !string.IsNullOrWhiteSpace(exif.Make) || !string.IsNullOrWhiteSpace(exif.Model);
            return exif;
        }

        private static string? DecodeExifPropertyString(byte[]? raw)
        {
            if (raw == null || raw.Length == 0) return null;
            var text = Encoding.UTF8.GetString(raw).Replace("\0", string.Empty).Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        #endregion

        #region 2. Chuẩn hóa định dạng & Pháp chứng ảnh thuần C# (Algorithmic Image Forensics)

        private static string DetectMimeType(byte[] bytes, string? fileName, string? declaredContentType)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
                return "image/jpeg";

            if (bytes.Length >= 8 &&
                bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
                bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
                return "image/png";

            if (bytes.Length >= 12 &&
                bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
                return "image/webp";

            if (bytes.Length >= 6 &&
                bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38)
                return "image/gif";

            if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D)
                return "image/bmp";

            var ext = Path.GetExtension(fileName ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".jpg":
                case ".jpeg":
                case ".jfif":
                    return "image/jpeg";
                case ".png":
                    return "image/png";
                case ".webp":
                    return "image/webp";
                case ".gif":
                    return "image/gif";
                case ".bmp":
                    return "image/bmp";
            }

            var ct = (declaredContentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
            if (ct is "image/jpg" or "image/pjpeg") return "image/jpeg";
            if (ct is "image/x-webp") return "image/webp";
            if (ct is "image/jpeg" or "image/png" or "image/webp" or "image/gif" or "image/bmp")
                return ct;

            return "image/jpeg";
        }

        private static string ExtensionFromMimeType(string mimeType) => mimeType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            "image/bmp" => ".bmp",
            _ => ".jpg"
        };

        private static bool IsKnownImageMagic(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return true;
            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true;
            if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50) return true;
            if (bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38) return true;
            if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D) return true;
            return false;
        }

        /// <summary>
        /// Phân tích pháp chứng hình ảnh thuần C# qua 2 lớp độc lập với dịch vụ ngoài:
        /// - Lớp 2: Quét chữ ký nhị phân (C2PA/JUMBF/AI/3D/tên miền BĐS) + xác thực EXIF camera thật (thiếu EXIF không bị phạt).
        /// - Lớp 3: Phân tích ma trận pixel WIC (kích thước AI chuẩn, phương sai nhiễu bề mặt & độ bão hòa màu, dấu sao/logo 4 góc, kích thước thumbnail web).
        /// </summary>
        public ForensicsAnalysisResult AnalyzeImageForensics(byte[] bytes, string? fileName = null, ExifMetadataResult? exif = null)
        {
            exif ??= ReadExifMetadata(bytes, fileName);

            var aiScore = 0;
            var webScore = 0;
            var aiSignals = new List<string>();
            var webSignals = new List<string>();

            // Kiểm tra EXIF thiết bị chụp thật (chỉ cộng điểm tin cậy ảnh thật, không trừ điểm khi thiếu EXIF)
            bool hasRealCameraBrand = IsKnownRealCamera(exif);

            // Lớp 2: Quét chữ ký nhị phân C2PA / XMP / AI / phần mềm 3D / watermark domain trong byte thô
            var rawText = Encoding.Latin1.GetString(bytes);
            var matchedAi = FindMatchingMarkers(rawText, AiBinaryMarkers);
            var matched3d = FindMatchingMarkers(rawText, Render3dMarkers);
            var matchedWeb = FindMatchingMarkers(rawText, WebDomainMarkers);

            if (matchedAi.Count > 0)
            {
                aiScore += 85;
                aiSignals.Add($"chữ ký metadata AI ({string.Join(", ", matchedAi)})");
            }
            if (matched3d.Count > 0)
            {
                aiScore += 80;
                aiSignals.Add($"chữ ký phần mềm 3D ({string.Join(", ", matched3d)})");
            }
            if (matchedWeb.Count > 0)
            {
                webScore += 75;
                webSignals.Add($"metadata trang web/stock ({string.Join(", ", matchedWeb)})");
            }

            // Lớp 3: Phân tích ma trận pixel bằng Windows WIC
            int width = 0, height = 0;
            try
            {
                byte[] bgra;
                (width, height, bgra) = DecodeToBgraPixels(bytes);

                AnalyzePixelMatrix(
                    width, height, bgra, bytes.Length, hasRealCameraBrand,
                    ref aiScore, ref webScore, aiSignals, webSignals);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "[Forensics] Không thể giải mã pixel cho '{FileName}'.", fileName ?? "(stream)");
            }

            // Nếu có EXIF camera/điện thoại thật và không có chữ ký nhị phân AI/3D/web, giảm nhẹ nghi ngờ pixel
            if (hasRealCameraBrand && matchedAi.Count == 0 && matched3d.Count == 0 && matchedWeb.Count == 0)
            {
                aiScore = Math.Max(0, aiScore - 30);
                webScore = Math.Max(0, webScore - 30);
            }

            if (aiScore >= 50)
            {
                int conf = Math.Clamp(aiScore, 55, 99);
                return new ForensicsAnalysisResult
                {
                    IsSuspicious = true,
                    ViolationType = "Ảnh AI / 3D / Có watermark",
                    Confidence = conf,
                    Width = width,
                    Height = height,
                    Reason = $"Phân tích thuật toán nội bộ phát hiện dấu hiệu ảnh AI / 3D / watermark: {string.Join("; ", aiSignals)} (Độ tin cậy: {conf}%)."
                };
            }

            if (webScore >= 50)
            {
                int conf = Math.Clamp(webScore, 55, 95);
                return new ForensicsAnalysisResult
                {
                    IsSuspicious = true,
                    ViolationType = "Nghi ngờ ảnh tải từ mạng",
                    Confidence = conf,
                    Width = width,
                    Height = height,
                    Reason = $"Phân tích thuật toán nội bộ nghi ngờ ảnh tải từ mạng: {string.Join("; ", webSignals)} (Độ tin cậy: {conf}%)."
                };
            }

            return new ForensicsAnalysisResult
            {
                IsSuspicious = false,
                Width = width,
                Height = height,
                Confidence = 0
            };
        }

        private static void AnalyzePixelMatrix(
            int w,
            int h,
            byte[] bgra,
            int byteLength,
            bool hasRealCameraBrand,
            ref int aiScore,
            ref int webScore,
            List<string> aiSignals,
            List<string> webSignals)
        {
            if (w < 32 || h < 32) return;

            // 1. Kích thước khung hình AI chuẩn (chỉ xét khi không có EXIF thiết bị thật)
            if (!hasRealCameraBrand && StandardAiResolutions.Contains((w, h)))
            {
                aiScore += 60;
                aiSignals.Add($"độ phân giải chuẩn đầu ra AI ({w}x{h})");
            }

            // 2. Đo phương sai nhiễu cảm biến ở vùng phẳng (high-frequency Laplacian) + độ bão hòa màu & tương phản
            var blockVars = new List<double>();
            int stepBy = Math.Max(14, h / 16);
            int stepBx = Math.Max(14, w / 16);
            for (int by = 16; by < h - 20; by += stepBy)
            {
                for (int bx = 16; bx < w - 20; bx += stepBx)
                {
                    double sum = 0, sum2 = 0, gradSum = 0;
                    int cnt = 0;
                    for (int y = by + 1; y < by + 11; y++)
                    {
                        for (int x = bx + 1; x < bx + 11; x++)
                        {
                            double c = GetLuma(bgra, w, x, y);
                            double lap = 4 * c - GetLuma(bgra, w, x - 1, y) - GetLuma(bgra, w, x + 1, y)
                                               - GetLuma(bgra, w, x, y - 1) - GetLuma(bgra, w, x, y + 1);
                            gradSum += Math.Abs(GetLuma(bgra, w, x + 1, y) - c) + Math.Abs(GetLuma(bgra, w, x, y + 1) - c);
                            sum += lap;
                            sum2 += lap * lap;
                            cnt++;
                        }
                    }

                    if (cnt > 0 && gradSum / cnt < 18.0)
                    {
                        double mean = sum / cnt;
                        blockVars.Add(sum2 / cnt - mean * mean);
                    }
                }
            }

            double flatNoiseP10 = -1, flatNoiseP25 = -1, flatNoiseMed = -1;
            if (blockVars.Count > 0)
            {
                blockVars.Sort();
                flatNoiseP10 = blockVars[blockVars.Count / 10];
                flatNoiseP25 = blockVars[blockVars.Count / 4];
                flatNoiseMed = blockVars[blockVars.Count / 2];
            }

            int stepX = Math.Max(1, w / 300);
            int stepY = Math.Max(1, h / 300);
            double satSum = 0, lSum = 0, l2Sum = 0;
            int pcnt = 0;
            for (int y = 0; y < h; y += stepY)
            {
                for (int x = 0; x < w; x += stepX)
                {
                    int idx = (y * w + x) * 4;
                    int b = bgra[idx], g = bgra[idx + 1], r = bgra[idx + 2];
                    int mx = Math.Max(r, Math.Max(g, b));
                    int mn = Math.Min(r, Math.Min(g, b));
                    satSum += mx > 0 ? (double)(mx - mn) / mx : 0;
                    double lum = r * 0.299 + g * 0.587 + b * 0.114;
                    lSum += lum;
                    l2Sum += lum * lum;
                    pcnt++;
                }
            }

            double avgSat = satSum / Math.Max(1, pcnt);
            double lumStd = Math.Sqrt(Math.Max(0, l2Sum / Math.Max(1, pcnt) - Math.Pow(lSum / Math.Max(1, pcnt), 2)));

            if (!hasRealCameraBrand && avgSat >= 0.295 && flatNoiseP25 >= 0 && flatNoiseP25 < 14.0)
            {
                aiScore += 40;
                aiSignals.Add($"độ bão hòa màu cao ({avgSat:F2}) kèm bề mặt mịn kiểu AI (nhiễu={flatNoiseP25:F1})");
            }

            // Tỷ lệ khung hình màn hình điện thoại dài (~19:9 trở lên) khi resize qua Zalo/app thường có độ mịn nén cao; loại trừ để tránh báo giả.
            double aspect = (double)Math.Max(w, h) / Math.Max(1, Math.Min(w, h));
            bool isTallPhoneAspect = aspect >= 1.90;

            if (!hasRealCameraBrand && !isTallPhoneAspect && blockVars.Count >= 30 &&
                flatNoiseP10 >= 0 && flatNoiseP10 <= 0.35 && flatNoiseP25 <= 1.2 && flatNoiseMed <= 15.0)
            {
                aiScore += lumStd < 40.0 ? 55 : 40;
                aiSignals.Add($"phương sai nhiễu cảm biến cực thấp kiểu render 3D/AI (P10={flatNoiseP10:F2}, P25={flatNoiseP25:F2}, độ lệch sáng={lumStd:F1})");
            }

            // 3. Quét dấu watermark ngôi sao 4 cánh (Gemini/Imagen) ở vùng góc dưới phải & góc dưới trái (8% x 8%)
            int sw = Math.Max(24, (int)(w * 0.08));
            int sh = Math.Max(24, (int)(h * 0.08));
            int brSparkle = CountCornerSparklePeaks(bgra, w, h, w - sw, h - sh, sw, sh);
            int blSparkle = CountCornerSparklePeaks(bgra, w, h, 0, h - sh, sw, sh);
            int maxSparkle = Math.Max(brSparkle, blSparkle);

            if (!hasRealCameraBrand && maxSparkle >= 50)
            {
                aiScore += 60;
                aiSignals.Add($"phát hiện dấu hiệu watermark góc ảnh (chỉ số góc={maxSparkle})");
            }

            // 4. Mật độ biên tương phản cục bộ ở 3 góc (TL, BL, BR) + kích thước thumbnail / ảnh nén lại từ web
            int cw = Math.Max(24, w / 10);
            int ch = Math.Max(24, h / 10);
            double tlEdge = ComputeCornerEdgeDensity(bgra, w, h, 0, 0, cw, ch);
            double blEdge = ComputeCornerEdgeDensity(bgra, w, h, 0, h - ch, cw, ch);
            double brEdge = ComputeCornerEdgeDensity(bgra, w, h, w - cw, h - ch, cw, ch);
            double maxCornerEdge = Math.Max(tlEdge, Math.Max(blEdge, brEdge));

            if (!hasRealCameraBrand && maxCornerEdge >= 0.085)
            {
                webScore += 30;
                webSignals.Add($"mật độ biên góc ảnh cao bất thường ({maxCornerEdge:P1})");
            }

            int maxDim = Math.Max(w, h);
            double bytesPerPixel = (double)byteLength / Math.Max(1, w * h);

            if (!hasRealCameraBrand)
            {
                if (maxDim <= 640)
                {
                    webScore += 50;
                    webSignals.Add($"kích thước thumbnail web ({w}x{h})");
                }
                else if (maxDim <= 800)
                {
                    webScore += 30;
                    webSignals.Add($"độ phân giải thấp kiểu ảnh xem trước web ({w}x{h})");
                }

                if (bytesPerPixel < 0.095)
                {
                    webScore += 25;
                    webSignals.Add($"tệp ảnh nén lại mức thấp ({bytesPerPixel:F3} B/px)");
                }
            }
        }

        private static int CountCornerSparklePeaks(byte[] bgra, int w, int h, int x0, int y0, int bw, int bh)
        {
            int count = 0;
            int yStart = Math.Max(4, y0 + 4);
            int yEnd = Math.Min(h - 4, y0 + bh);
            int xStart = Math.Max(4, x0 + 4);
            int xEnd = Math.Min(w - 4, x0 + bw);

            for (int y = yStart; y < yEnd; y++)
            {
                for (int x = xStart; x < xEnd; x++)
                {
                    double c = GetLuma(bgra, w, x, y);
                    double bg = (GetLuma(bgra, w, x - 4, y - 4) + GetLuma(bgra, w, x + 4, y - 4) +
                                 GetLuma(bgra, w, x - 4, y + 4) + GetLuma(bgra, w, x + 4, y + 4)) / 4.0;
                    double armH = (GetLuma(bgra, w, x - 2, y) + GetLuma(bgra, w, x + 2, y)) / 2.0;
                    double armV = (GetLuma(bgra, w, x, y - 2) + GetLuma(bgra, w, x, y + 2)) / 2.0;
                    if (c - bg > 28 && armH - bg > 12 && armV - bg > 12)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static double ComputeCornerEdgeDensity(byte[] bgra, int w, int h, int x0, int y0, int cw, int ch)
        {
            int edges = 0, total = 0;
            int yStart = Math.Max(1, y0);
            int yEnd = Math.Min(h - 1, y0 + ch);
            int xStart = Math.Max(1, x0);
            int xEnd = Math.Min(w - 1, x0 + cw);

            for (int y = yStart; y < yEnd; y++)
            {
                for (int x = xStart; x < xEnd; x++)
                {
                    double gx = Math.Abs(GetLuma(bgra, w, x + 1, y) - GetLuma(bgra, w, x - 1, y));
                    double gy = Math.Abs(GetLuma(bgra, w, x, y + 1) - GetLuma(bgra, w, x, y - 1));
                    if (gx + gy > 35) edges++;
                    total++;
                }
            }

            return (double)edges / Math.Max(1, total);
        }

        private static List<string> FindMatchingMarkers(string rawText, string[] markers)
        {
            var matched = new List<string>();
            foreach (var marker in markers)
            {
                if (rawText.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    matched.Add(marker);
                }
            }
            return matched;
        }

        private static bool IsKnownRealCamera(ExifMetadataResult exif)
        {
            if (!exif.HasCameraExif) return false;
            var combined = $"{exif.Make} {exif.Model}".Trim();
            foreach (var brand in RealCameraBrands)
            {
                if (combined.IndexOf(brand, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        #endregion

        #region 3. Quy trình Kiểm duyệt toàn diện khi Upload / Đăng bài

        /// <summary>
        /// Kiểm duyệt danh sách ảnh upload bằng 100% thuật toán nội bộ qua 3 lớp:
        /// 1. Lớp 1 (dHash >= 90%): Trùng nội bộ & trùng chéo CSDL -> hủy đăng bài ngay lập tức và tạo cảnh báo.
        /// 2. Lớp 2 (Binary Header / C2PA / XMP / EXIF): Quét chữ ký AI/3D/domain web, xác thực EXIF camera (thiếu EXIF không phạt).
        /// 3. Lớp 3 (WIC Pixel Forensics): Kích thước AI chuẩn, nhiễu bề mặt & độ bão hòa, dấu watermark góc & thumbnail web -> tạo CanhBaoBatThuong tương ứng.
        /// </summary>
        public async Task<ModerationCheckResult> ProcessAndModerateImagesAsync(
            List<IFormFile> files,
            string userId,
            int? currentRoomId,
            string uploadsFolder)
        {
            var result = new ModerationCheckResult();

            if (files == null || files.Count == 0)
            {
                return result;
            }

            Directory.CreateDirectory(uploadsFolder);

            _logger.LogInformation("[Moderation] Bắt đầu kiểm duyệt thuần C# cho {Count} ảnh (UserId={UserId}).",
                files.Count, userId);

            // Bước 1: Đọc bytes, xác định MIME thực tế, tính dHash và kiểm tra trùng lặp trong cùng bài đăng
            var fileItems = new List<(IFormFile File, byte[] Bytes, string SafeFileName, string MimeType, ulong? Hash, string? Hex)>();

            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];
                if (file == null || file.Length == 0) continue;

                byte[] bytes;
                using (var ms = new MemoryStream())
                {
                    await file.CopyToAsync(ms);
                    bytes = ms.ToArray();
                }

                var rawExt = Path.GetExtension(file.FileName ?? "").ToLowerInvariant();
                var mimeType = DetectMimeType(bytes, file.FileName, file.ContentType);

                if (!string.IsNullOrEmpty(rawExt) && !DuocPhep.Contains(rawExt))
                {
                    _logger.LogWarning("[Moderation] Từ chối định dạng ảnh không hỗ trợ: {FileName} ({Ext})", file.FileName, rawExt);
                    result.IsSuccess = false;
                    result.ErrorMessage = $"Định dạng ảnh '{rawExt}' không được hỗ trợ. Vui lòng chỉ tải lên ảnh JPG, JPEG, JFIF, PNG, WEBP.";
                    return result;
                }

                if (string.IsNullOrEmpty(rawExt) && !IsKnownImageMagic(bytes))
                {
                    _logger.LogWarning("[Moderation] File '{FileName}' không có phần mở rộng và không khớp chữ ký ảnh hợp lệ.", file.FileName);
                    result.IsSuccess = false;
                    result.ErrorMessage = $"Tệp '{file.FileName}' không phải định dạng ảnh hợp lệ (JPG, PNG, WEBP, JFIF).";
                    return result;
                }

                var safeFileName = BuildSafeFileName(file.FileName, ExtensionFromMimeType(mimeType));

                ulong? hash = null;
                string? hex = null;
                try
                {
                    using var hashStream = new MemoryStream(bytes);
                    var computed = ComputeDHash(hashStream);
                    hash = computed;
                    hex = HashToHex(computed);
                    _logger.LogInformation("[Moderation] dHash '{FileName}' (mime={MimeType}): {Hex}",
                        file.FileName, mimeType, hex);
                }
                catch (Exception ex)
                {
                    if (!IsKnownImageMagic(bytes))
                    {
                        _logger.LogWarning(ex, "[Moderation] Không thể giải mã file ảnh hỏng '{FileName}'.", file.FileName);
                        result.IsSuccess = false;
                        result.ErrorMessage = $"Không thể đọc tệp ảnh '{file.FileName}'. Vui lòng kiểm tra lại định dạng ảnh.";
                        return result;
                    }

                    _logger.LogWarning(ex, "[Moderation] Không tính được dHash cho '{FileName}' (mime={MimeType}), tiếp tục phân tích metadata.",
                        file.FileName, mimeType);
                }

                // Kiểm tra trùng lặp nội bộ trong cùng bài đăng
                if (hash.HasValue)
                {
                    for (int j = 0; j < fileItems.Count; j++)
                    {
                        var prev = fileItems[j];
                        if (!prev.Hash.HasValue) continue;
                        double sim = CalculateSimilarity(hash.Value, prev.Hash.Value);
                        if (sim >= 90.0)
                        {
                            _logger.LogWarning("[Moderation] Phát hiện trùng ảnh nội bộ: '{File1}' vs '{File2}' ({Sim:F1}%).",
                                file.FileName, prev.File.FileName, sim);
                            result.IsSuccess = false;
                            result.ErrorMessage = $"Ảnh '{file.FileName}' bị trùng lặp với ảnh '{prev.File.FileName}' trong cùng bài đăng (Độ tương đồng: {sim:F1}%). Hệ thống đã hủy đăng bài, vui lòng loại bỏ ảnh trùng và thử lại.";
                            return result;
                        }
                    }
                }

                fileItems.Add((file, bytes, safeFileName, mimeType, hash, hex));
            }

            if (fileItems.Count == 0)
            {
                return result;
            }

            // Bước 2: So sánh dHash với toàn bộ ảnh phòng trọ đã có trong CSDL (Lớp 1)
            var existingRooms = await _db.PhongTro
                .AsNoTracking()
                .Where(p => (currentRoomId == null || p.Id != currentRoomId) && !string.IsNullOrEmpty(p.ImageHash))
                .Select(p => new { p.Id, p.ChuTroId, p.MoTa, p.ImageHash })
                .ToListAsync();

            var existingHashes = new List<(int RoomId, string TieuDe, string? ChuTroId, ulong Hash)>();
            foreach (var r in existingRooms)
            {
                if (string.IsNullOrWhiteSpace(r.ImageHash)) continue;
                var rawHashes = r.ImageHash.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var rh in rawHashes)
                {
                    if (TryParseHex(rh, out var parsedHash))
                    {
                        existingHashes.Add((r.Id, r.MoTa ?? $"Phòng trọ #{r.Id}", r.ChuTroId, parsedHash));
                    }
                }
            }

            foreach (var item in fileItems)
            {
                if (!item.Hash.HasValue) continue;

                foreach (var ex in existingHashes)
                {
                    double sim = CalculateSimilarity(item.Hash.Value, ex.Hash);
                    if (sim >= 90.0)
                    {
                        var evidenceFileName = $"{Guid.NewGuid()}_evidence_{item.SafeFileName}";
                        var evidencePath = Path.Combine(uploadsFolder, evidenceFileName);
                        try
                        {
                            await File.WriteAllBytesAsync(evidencePath, item.Bytes);
                        }
                        catch (Exception exSave)
                        {
                            _logger.LogWarning(exSave, "[Moderation] Không thể lưu file bằng chứng trùng lặp: {FileName}", item.File.FileName);
                            evidenceFileName = null!;
                        }

                        var loaiViPham = (ex.ChuTroId == userId) ? "SpamNhieuBai" : "AnhTrungLap";
                        var tieuDeRutGon = (ex.TieuDe.Length > 50) ? ex.TieuDe.Substring(0, 50) + "..." : ex.TieuDe;
                        var thongBaoChiTiet = $"Ảnh '{item.File.FileName}' bị trùng lặp với bài đăng phòng trọ '#{ex.RoomId} - {tieuDeRutGon}' đã tồn tại trên hệ thống (Độ tương đồng: {sim:F1}%). Hệ thống đã hủy đăng bài và gửi cảnh báo bất thường cho Admin.";

                        var warning = new CanhBaoBatThuong
                        {
                            UserId = userId,
                            PhongTroId = ex.RoomId,
                            LoaiViPham = loaiViPham,
                            MoTaChiTiet = thongBaoChiTiet,
                            AnhBangChungUrl = string.IsNullOrWhiteSpace(evidenceFileName) ? null : evidenceFileName,
                            DaXuLy = false,
                            NgayTao = DateTime.Now
                        };

                        _db.CanhBaoBatThuongs.Add(warning);
                        await _db.SaveChangesAsync();

                        _logger.LogWarning("[Moderation] Đã lưu cảnh báo trùng ảnh vào CanhBaoBatThuongs (WarningId={WarningId}, Loai={Loai}, RoomId={RoomId}, UserId={UserId}, Sim={Sim:F1}%).",
                            warning.Id, loaiViPham, ex.RoomId, userId, sim);

                        result.IsSuccess = false;
                        result.ErrorMessage = thongBaoChiTiet;
                        return result;
                    }
                }
            }

            // Bước 3: Lưu ảnh hợp lệ, chạy Lớp 2 (Metadata/EXIF) + Lớp 3 (WIC Pixel Forensics)
            foreach (var item in fileItems)
            {
                var uniqueName = $"{Guid.NewGuid()}_{item.SafeFileName}";
                var filePath = Path.Combine(uploadsFolder, uniqueName);
                await File.WriteAllBytesAsync(filePath, item.Bytes);

                result.ProcessedFileNames.Add(uniqueName);
                if (!string.IsNullOrEmpty(item.Hex))
                {
                    result.ProcessedHashes.Add(item.Hex);
                }

                var exifInfo = ReadExifMetadata(item.Bytes, item.File.FileName);
                _logger.LogInformation(
                    "[Moderation][EXIF] Ảnh '{FileName}': Make={Make}, Model={Model}, DateTimeOriginal={DateTimeOriginal}, Software={Software}, hasCameraExif={HasCameraExif}",
                    item.File.FileName,
                    exifInfo.Make ?? "(null)",
                    exifInfo.Model ?? "(null)",
                    exifInfo.DateTimeOriginal ?? "(null)",
                    exifInfo.Software ?? "(null)",
                    exifInfo.HasCameraExif);

                try
                {
                    var forensics = AnalyzeImageForensics(item.Bytes, item.File.FileName, exifInfo);
                    if (forensics.IsSuspicious)
                    {
                        result.Warnings.Add(new CanhBaoBatThuong
                        {
                            UserId = userId,
                            PhongTroId = currentRoomId,
                            LoaiViPham = forensics.ViolationType,
                            MoTaChiTiet = forensics.Reason,
                            AnhBangChungUrl = uniqueName,
                            DaXuLy = false,
                            NgayTao = DateTime.Now
                        });
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Moderation] Lỗi phân tích pháp chứng cho ảnh {FileName}", item.File.FileName);
                }
            }

            if (result.Warnings.Count > 0)
            {
                _db.CanhBaoBatThuongs.AddRange(result.Warnings);
                await _db.SaveChangesAsync();

                var savedIds = string.Join(",", result.Warnings.Select(w => w.Id));
                _logger.LogInformation("[Moderation] Đã lưu {Count} bản ghi cảnh báo vào bảng CanhBaoBatThuongs (Ids=[{Ids}], UserId={UserId}).",
                    result.Warnings.Count, savedIds, userId);
            }

            return result;
        }

        /// <summary>
        /// Gắn PhongTroId sau khi lưu phòng trọ thành công để Admin xem đúng bài đăng liên quan từ cả Web MVC và Mobile API.
        /// </summary>
        public async Task AttachRoomToWarningsAsync(ModerationCheckResult? modResult, int phongTroId)
        {
            if (modResult == null || modResult.Warnings.Count == 0) return;

            foreach (var w in modResult.Warnings)
            {
                w.PhongTroId = phongTroId;
            }
            await _db.SaveChangesAsync();

            var warningIds = string.Join(",", modResult.Warnings.Select(w => w.Id));
            _logger.LogInformation("[Moderation] Đã gắn PhongTroId={RoomId} cho {Count} bản ghi CanhBaoBatThuongs (Ids=[{Ids}]).",
                phongTroId, modResult.Warnings.Count, warningIds);
        }

        public static IQueryable<CanhBaoBatThuong> ApplyViolationFilter(IQueryable<CanhBaoBatThuong> query, string? loaiViPham)
        {
            if (string.IsNullOrWhiteSpace(loaiViPham)) return query;

            var lop = loaiViPham.Trim();
            if (lop == "Ảnh AI / 3D / Có watermark" || lop == "AnhMauTrenMang")
            {
                return query.Where(c => c.LoaiViPham == "Ảnh AI / 3D / Có watermark" || c.LoaiViPham == "AnhMauTrenMang");
            }

            return query.Where(c => c.LoaiViPham == lop);
        }

        public static string? NormalizeEvidenceImagePath(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            var cleaned = raw.Trim().Replace('\\', '/');
            if (cleaned.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                cleaned.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return cleaned;
            }

            if (cleaned.StartsWith("~/", StringComparison.Ordinal))
                cleaned = cleaned.Substring(2);
            cleaned = cleaned.TrimStart('/');

            if (cleaned.StartsWith("images/", StringComparison.OrdinalIgnoreCase))
                cleaned = "images/" + cleaned.Substring("images/".Length).TrimStart('/');
            else
                cleaned = "images/" + cleaned;

            return cleaned == "images/" ? null : cleaned;
        }

        private static string BuildSafeFileName(string? originalFileName, string fallbackExt)
        {
            var rawName = Path.GetFileName(originalFileName ?? "").Trim();
            var ext = Path.GetExtension(rawName);
            if (string.IsNullOrWhiteSpace(ext)) ext = fallbackExt;

            var baseName = Path.GetFileNameWithoutExtension(rawName);
            var safeBase = Regex.Replace(baseName, @"[^A-Za-z0-9._-]", "_").Trim('_');
            if (string.IsNullOrWhiteSpace(safeBase)) safeBase = "image";
            if (safeBase.Length > 80) safeBase = safeBase.Substring(0, 80);

            var safeExt = Regex.Replace(ext.ToLowerInvariant(), @"[^a-z0-9.]", "");
            if (string.IsNullOrWhiteSpace(safeExt) || !safeExt.StartsWith('.')) safeExt = fallbackExt;

            return safeBase + safeExt;
        }

        #endregion
    }

    [SupportedOSPlatform("windows")]
    internal static class WicImageDecoder
    {
        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(
            ref Guid rclsid,
            IntPtr pUnkOuter,
            uint dwClsContext,
            ref Guid riid,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppv);

        [DllImport("shlwapi.dll")]
        private static extern IStream SHCreateMemStream(byte[] pInit, uint cbInit);

        [DllImport("windowscodecs.dll")]
        private static extern int WICConvertBitmapSource(ref Guid dstFormat, IntPtr pISrc, out IntPtr ppIDst);

        [ComImport, Guid("EC5EC8A9-C395-4314-9C77-54D7A935FF70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICImagingFactory
        {
            void CreateDecoderFromFilename(
                [MarshalAs(UnmanagedType.LPWStr)] string wzFilename,
                IntPtr pguidVendor,
                uint dwDesiredAccess,
                uint metadataOptions,
                out IWICBitmapDecoder ppIDecoder);

            void CreateDecoderFromStream(
                IStream pIStream,
                IntPtr pguidVendor,
                uint metadataOptions,
                out IWICBitmapDecoder ppIDecoder);
        }

        [ComImport, Guid("9EDDE9E7-8DEE-47ea-99DF-E6FAF2ED44BF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapDecoder
        {
            void QueryCapability(IStream pIStream, out uint pdwCapability);
            void Initialize(IStream pIStream, uint cacheOptions);
            void GetContainerFormat(out Guid pguidContainerFormat);
            void GetDecoderInfo(out IntPtr ppIDecoderInfo);
            void CopyPalette(IntPtr pIPalette);
            void GetMetadataQueryReader(out IntPtr ppIMetadataQueryReader);
            void GetPreview(out IntPtr ppIBitmapSource);
            void GetColorContexts(uint cCount, IntPtr ppIColorContexts, out uint pcActualCount);
            void GetThumbnail(out IntPtr ppIThumbnail);
            void GetFrameCount(out uint pCount);
            void GetFrame(uint index, out IWICBitmapSource ppIBitmapFrame);
        }

        [ComImport, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IWICBitmapSource
        {
            void GetSize(out uint puiWidth, out uint puiHeight);
            void GetPixelFormat(out Guid pPixelFormat);
            void GetResolution(out double pDpiX, out double pDpiY);
            void CopyPalette(IntPtr pIPalette);
            void CopyPixels(IntPtr prc, uint cbStride, uint cbBufferSize, IntPtr pbBuffer);
        }

        public static (int Width, int Height, byte[] Bgra) DecodeToBgra(byte[] bytes)
        {
            var clsid = new Guid("CACAF262-9370-4615-A13B-9F5539DA4C0A");
            var iid = new Guid("EC5EC8A9-C395-4314-9C77-54D7A935FF70");
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out var factoryObj));

            var factory = (IWICImagingFactory)factoryObj;
            var stream = SHCreateMemStream(bytes, (uint)bytes.Length)
                ?? throw new OutOfMemoryException("Không thể cấp phát bộ nhớ WIC stream.");
            IWICBitmapDecoder? decoder = null;
            IWICBitmapSource? frame = null;
            try
            {
                factory.CreateDecoderFromStream(stream, IntPtr.Zero, 0, out decoder);
                decoder.GetFrame(0, out frame);
                var frameSrcPtr = Marshal.GetComInterfaceForObject(frame, typeof(IWICBitmapSource));
                try
                {
                    var bgraFormat = new Guid("6FDDC324-4E03-4BFE-B185-3D77768DC90F");
                    Marshal.ThrowExceptionForHR(WICConvertBitmapSource(ref bgraFormat, frameSrcPtr, out var convertedPtr));
                    try
                    {
                        var source = (IWICBitmapSource)Marshal.GetObjectForIUnknown(convertedPtr);
                        source.GetSize(out uint w, out uint h);
                        if (w == 0 || h == 0) throw new InvalidDataException("Kích thước ảnh WIC không hợp lệ.");

                        uint stride = w * 4;
                        var pixels = new byte[checked(stride * h)];
                        var gch = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                        try
                        {
                            source.CopyPixels(IntPtr.Zero, stride, (uint)pixels.Length, gch.AddrOfPinnedObject());
                        }
                        finally
                        {
                            gch.Free();
                        }

                        return ((int)w, (int)h, pixels);
                    }
                    finally
                    {
                        Marshal.Release(convertedPtr);
                    }
                }
                finally
                {
                    Marshal.Release(frameSrcPtr);
                }
            }
            finally
            {
                if (frame != null) Marshal.ReleaseComObject(frame);
                if (decoder != null) Marshal.ReleaseComObject(decoder);
                Marshal.ReleaseComObject(stream);
                Marshal.ReleaseComObject(factoryObj);
            }
        }
    }
}
