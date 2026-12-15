using System;
using System.Linq;
using Do_an_co_so.Models;

namespace Do_an_co_so.Services
{
    /// <summary>
    /// Định nghĩa "slot" của một bài đăng, dùng chung cho trang web, tầng API và
    /// thông báo "còn slot" để ba chỗ không tự suy ra ba kết quả khác nhau.
    ///
    /// Mỗi bài đăng có đúng một slot: người thuê chiếm nó khi đặt cọc (tạm giữ tới
    /// HanDatCoc) hoặc khi thanh toán xong (DaChoThue). Hết hạn cọc thì slot tự trống lại.
    /// Bài đăng hết hạn hiển thị (NgayHetHan) thì ẩn khỏi mọi danh sách, không phải là hết slot.
    /// </summary>
    public static class PhongSlot
    {
        public const string ConTrong = "ConTrong";
        public const string DangGiuCho = "DangGiuCho";
        public const string DaChoThue = "DaChoThue";
        public const string HetHienThi = "HetHienThi";

        /// Mã trạng thái mà app Flutter và web cùng đọc để chọn nhãn/badge.
        public static string TrangThai(PhongTro p, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            if (p.DaChoThue) return DaChoThue;
            if (DangGiuCoc(p, now)) return DangGiuCho;
            if (HetHanHienThi(p, now)) return HetHienThi;
            return ConTrong;
        }

        public static bool ConSlot(PhongTro p, DateTime? lucNay = null)
            => TrangThai(p, lucNay) == ConTrong;

        /// Bản EF-translatable của điều kiện "còn slot", để dùng trong query mà không
        /// bị dịch sang truy vấn toàn bảng rồi lọc trong bộ nhớ.
        public static IQueryable<PhongTro> ChiConSlot(this IQueryable<PhongTro> query, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return query.Where(p => p.NgayHetHan == null || p.NgayHetHan >= now)
                        .Where(p => !p.DaChoThue)
                        .Where(p => p.NguoiDatCocId == null || p.HanDatCoc == null || p.HanDatCoc < now);
        }

        /// Bản EF-translatable của điều kiện "bài đăng còn được hiển thị" (không tính slot).
        public static IQueryable<PhongTro> ChiConHienThi(this IQueryable<PhongTro> query, DateTime? lucNay = null)
        {
            var now = lucNay ?? DateTime.Now;
            return query.Where(p => p.NgayHetHan == null || p.NgayHetHan >= now);
        }

        private static bool DangGiuCoc(PhongTro p, DateTime now)
            => !string.IsNullOrEmpty(p.NguoiDatCocId) && p.HanDatCoc > now;

        private static bool HetHanHienThi(PhongTro p, DateTime now)
            => p.NgayHetHan.HasValue && p.NgayHetHan.Value < now;
    }
}
