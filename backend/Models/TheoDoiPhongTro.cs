using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Do_an_co_so.Models
{
    /// <summary>
    /// Một bài đăng phòng mà sinh viên bấm "Theo dõi". Khi bài đăng trở lại trạng
    /// thái còn slot (người cọc hủy, cọc hết hạn, chủ trọ mở lại phòng) thì mọi
    /// người đang theo dõi nhận được thông báo trong hộp thư.
    /// </summary>
    public class TheoDoiPhongTro
    {
        [Key]
        public int Id { get; set; }

        public int PhongTroId { get; set; }
        [ForeignKey("PhongTroId")]
        public PhongTro PhongTro { get; set; }

        public string NguoiDungId { get; set; }
        [ForeignKey("NguoiDungId")]
        public AppUser NguoiDung { get; set; }

        public DateTime NgayTao { get; set; } = DateTime.Now;
    }
}
