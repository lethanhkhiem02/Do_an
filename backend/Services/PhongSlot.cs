using System;
using System.Collections.Concurrent;
using System.Linq;
using Do_an_co_so.Models;

namespace Do_an_co_so.Services
{
    /// <summary>
    /// Định nghĩa "slot" của một bài đăng, dùng chung cho trang web, tầng API và
    /// thông báo "còn slot" để ba chỗ không tự suy ra ba kết quả khác nhau.
    ///
    /// Mỗi bài đăng có sức chứa SucChua (1..4 người). Người thuê chiếm slot khi
    /// thanh toán xong (tăng SoNguoiDangO +1) hoặc tạm giữ 1 slot khi đặt cọc
    /// (tới HanDatCoc). Hết hạn cọc thì slot giữ tạm tự trống lại.
    /// Phòng chỉ chuyển sang DaChoThue (đầy) khi SoNguoiDangO >= SucChua.
    /// Bài đăng hết hạn hiển thị (NgayHetHan) thì ẩn khỏi mọi danh sách.
    /// </summary>
    public static class PhongSlot
    {
        public const string ConTrong = "ConTrong";
        public const string DangGiuCho = "DangGiuCho";
        public const string DaChoThue = "DaChoThue";
        public const string HetHienThi = "HetHienThi";

        public const string LocTatCa = "all";
        public const string LocConSlot = "con-slot";
        public const string LocHetSlot = "het-slot";

        public static string ChuanHoaTrangThaiSlot(string? trangThaiSlot, bool chiConTrong = false)
        {
            if (!string.IsNullOrWhiteSpace(trangThaiSlot))
            {
                return trangThaiSlot.Trim().ToLowerInvariant() switch
                {
                    LocConSlot or "controng" or "available" => LocConSlot,
                    LocHetSlot or "hetslot" or "full" => LocHetSlot,
                    _ => LocTatCa
                };
            }
            return chiConTrong ? LocConSlot : LocTatCa;
        }

        // Lưu tạm vnp_TxnRef đã xử lý để tránh F5 callback cộng đúp SoNguoiDangO và ví.
        private static readonly ConcurrentDictionary<string, DateTime> _txnDaXuLy = new();

        public static bool DaXuLyTxnRef(string? txnRef)
            => !string.IsNullOrEmpty(txnRef) && _txnDaXuLy.ContainsKey(txnRef);

        public static void DanhDauDaXuLyTxnRef(string? txnRef)
        {
            if (string.IsNullOrEmpty(txnRef)) return;
            var now = DateTime.Now;
            _txnDaXuLy[txnRef] = now;
            if (_txnDaXuLy.Count > 1000)
            {
                var cutoff = now.AddHours(-24);
                foreach (var kv in _txnDaXuLy)
                {
                    if (kv.Value < cutoff) _txnDaXuLy.TryRemove(kv.Key, out _);
                }
            }
        }

        private static int SucChuaHopLe(PhongTro p) => p.SucChua > 0 ? p.SucChua : 1;

        public static bool LaDangGiuCoc(PhongTro p, DateTime? lucNay = null)
            => DangGiuCoc(p, lucNay ?? DateTime.Now);

        public static int SoChoConTrong(PhongTro p, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            if (p.DaChoThue || HetHanHienThi(p, now)) return 0;
            var daGiu = p.SoNguoiDangO + (DangGiuCoc(p, now) ? 1 : 0);
            return Math.Max(0, SucChuaHopLe(p) - daGiu);
        }

        /// Mã trạng thái mà app Flutter và web cùng đọc để chọn nhãn/badge.
        public static string TrangThai(PhongTro p, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            var sucChua = SucChuaHopLe(p);
            if (p.DaChoThue || p.SoNguoiDangO >= sucChua) return DaChoThue;
            if (DangGiuCoc(p, now) && p.SoNguoiDangO + 1 >= sucChua) return DangGiuCho;
            if (HetHanHienThi(p, now)) return HetHienThi;
            return ConTrong;
        }

        public static bool ConSlot(PhongTro p, DateTime? lucNay = null)
            => TrangThai(p, lucNay) == ConTrong;

        /// Bản EF-translatable của điều kiện "còn slot", đối xứng tuyệt đối với ChiHetSlot
        /// (xử lý tường minh cả trường hợp HanDatCoc == null và chuỗi rỗng để SQL không bỏ sót dòng).
        public static IQueryable<PhongTro> ChiConSlot(this IQueryable<PhongTro> query, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return query.Where(p => p.NgayHetHan == null || p.NgayHetHan >= now)
                        .Where(p => !p.DaChoThue && p.SoNguoiDangO < (p.SucChua > 0 ? p.SucChua : 1))
                        .Where(p => p.NguoiDatCocId == null
                                    || p.NguoiDatCocId == ""
                                    || p.HanDatCoc == null
                                    || p.HanDatCoc <= now
                                    || p.SoNguoiDangO + 1 < (p.SucChua > 0 ? p.SucChua : 1));
        }

        /// Bản EF-translatable của điều kiện "hết slot" (phòng đã đủ người hoặc slot cuối đang giữ cọc).
        /// Luôn bù tuyệt đối với ChiConSlot trên tập ChiConHienThi (All == ConSlot + HetSlot).
        public static IQueryable<PhongTro> ChiHetSlot(this IQueryable<PhongTro> query, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return query.Where(p => p.NgayHetHan == null || p.NgayHetHan >= now)
                        .Where(p => p.DaChoThue
                                    || p.SoNguoiDangO >= (p.SucChua > 0 ? p.SucChua : 1)
                                    || (p.NguoiDatCocId != null
                                        && p.NguoiDatCocId != ""
                                        && p.HanDatCoc != null
                                        && p.HanDatCoc > now
                                        && p.SoNguoiDangO + 1 >= (p.SucChua > 0 ? p.SucChua : 1)));
        }

        public static IQueryable<PhongTro> LocTheoTrangThaiSlot(
            this IQueryable<PhongTro> query,
            string? trangThaiSlot,
            bool chiConTrong = false,
            DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return ChuanHoaTrangThaiSlot(trangThaiSlot, chiConTrong) switch
            {
                LocConSlot => query.ChiConSlot(now),
                LocHetSlot => query.ChiHetSlot(now),
                _ => query.ChiConHienThi(now)
            };
        }

        /// Bản EF-translatable của điều kiện "bài đăng còn được hiển thị" (không tính slot).
        public static IQueryable<PhongTro> ChiConHienThi(this IQueryable<PhongTro> query, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return query.Where(p => p.NgayHetHan == null || p.NgayHetHan >= now);
        }

        private static bool DangGiuCoc(PhongTro p, DateTime now)
            => !string.IsNullOrEmpty(p.NguoiDatCocId) && p.HanDatCoc.HasValue && p.HanDatCoc.Value > now;

        private static bool HetHanHienThi(PhongTro p, DateTime now)
            => p.NgayHetHan.HasValue && p.NgayHetHan.Value < now;
    }
}
