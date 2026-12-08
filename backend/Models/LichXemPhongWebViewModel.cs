using System;
using System.Collections.Generic;

namespace Do_an_co_so.Models
{
    /// <summary>
    /// Dữ liệu trang "Lịch hẹn xem phòng" trên web: một bên là lịch sinh viên đã đặt,
    /// bên kia là yêu cầu chủ trọ cần trả lời.
    /// </summary>
    public class LichXemPhongWebViewModel
    {
        public List<LichXemPhong> CuaSinhVien { get; set; } = new();
        public List<LichXemPhong> CuaChuTro { get; set; } = new();
        public bool LaSinhVien { get; set; }
        public bool LaChuTro { get; set; }

        /// Hàm dịch nội dung tiếng Việt trong DB sang ngôn ngữ đang xem.
        public Func<string?, string> Dich { get; set; } = vanBan => vanBan ?? "";
    }
}
