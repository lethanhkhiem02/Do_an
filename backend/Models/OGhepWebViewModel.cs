using Do_an_co_so.Api.Dtos;

namespace Do_an_co_so.Models
{
    /// <summary>Dữ liệu trang tìm bạn ở ghép trên web: hồ sơ của mình và danh sách gợi ý đã chấm điểm.</summary>
    public class OGhepWebViewModel
    {
        public HoSoOGhepDto? CuaMinh { get; set; }
        public List<GoiYOGhepDto> GoiY { get; set; } = new();
        public string? LoaiNhuCau { get; set; }
        public string? KhuVuc { get; set; }
        public decimal? GiaToiDa { get; set; }
    }
}
