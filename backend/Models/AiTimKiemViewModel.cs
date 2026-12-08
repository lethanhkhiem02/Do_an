namespace Do_an_co_so.Models
{
    /// <summary>Kết quả tìm phòng bằng mô tả tự nhiên: AI nêu tiêu chí rồi liệt kê phòng khớp.</summary>
    public class AiTimKiemViewModel
    {
        public string MoTa { get; set; } = "";
        public string? ThongBao { get; set; }
        public string? Loi { get; set; }
        public List<string> CacTieuChi { get; set; } = new();
        public List<AiKetQuaPhong> KetQua { get; set; } = new();
    }

    public class AiKetQuaPhong
    {
        public int PhongTroId { get; set; }
        public string TenPhong { get; set; } = "";
        public string DiaChi { get; set; } = "";
        public decimal Gia { get; set; }
        public string? Anh { get; set; }
        public double KhoangCach { get; set; }
        public double TrungBinhSao { get; set; }
        public int SoDanhGia { get; set; }
    }
}
