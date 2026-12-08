using Do_an_co_so.Models;

namespace Do_an_co_so.ViewComponents
{
    /// <summary>
    /// Ô "Tiện ích xung quanh" trong trang chi tiết phòng. Đọc snapshot đã lưu khi quét
    /// OpenStreetMap, không gọi lại Overpass lúc xem trang.
    /// </summary>
    public class TienIchXungQuanhViewModel
    {
        public int PhongTroId { get; set; }
        public List<TienIchXungQuanh> TienIch { get; set; } = new();
        public DateTime? QuetNgay { get; set; }
        public int BanKinhMet { get; set; }
        public bool CoTheQuet { get; set; }

        // Toa do cua phong, de view ve tam tron ban duoi ma khong phai goi API.
        public double? ViDo { get; set; }
        public double? KinhDo { get; set; }
    }
}
