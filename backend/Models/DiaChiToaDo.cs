using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Do_an_co_so.Models
{
    // Tọa độ OpenStreetMap của một địa chỉ chủ trọ đã gõ, do Nominatim phân tích.
    // Mỗi địa chỉ chỉ tốn một lần gọi dịch vụ; các lần đăng sau đọc lại từ bảng này.
    public class DiaChiToaDo
    {
        [Key]
        public int Id { get; set; }

        // SHA-256 hex của địa chỉ đã chuẩn hóa — khóa tra cứu và chống trùng.
        [Required, MaxLength(64)]
        public string MaHash { get; set; } = "";

        [Column(TypeName = "nvarchar(max)")]
        public string DiaChiGoc { get; set; } = "";

        public double Latitude { get; set; }

        public double Longitude { get; set; }

        // true = ghim tới đúng số nhà/đường, false = chỉ tới giữa phường (đã bỏ số nhà).
        public bool ChinhXac { get; set; }

        // Tên khu vực Nominatim trả về, vd "Phường 25, Bình Thạnh", để chủ trọ biết
        // ghim đang nằm ở đâu khi kết quả chỉ chính xác tới cấp phường.
        [MaxLength(300)]
        public string TenKhuVuc { get; set; } = "";

        public DateTime NgayTao { get; set; } = DateTime.Now;

        // Loại kết quả Nominatim ("administrative", "residential"...) chỉ dùng lúc
        // vừa phân tích xong để quyết định ChinhXac, không lưu xuống database.
        [NotMapped]
        public string? LoaiKetQua { get; set; }
    }
}
