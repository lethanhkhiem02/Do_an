using Do_an_co_so.Api.Dtos;

namespace Do_an_co_so.Models
{
    /// <summary>
    /// Dữ liệu trang Ví: số dư hiện tại và hai chiều giao dịch của chính người xem
    /// (tiền đã trả khi thuê phòng, tiền nhận được khi là chủ trọ).
    /// </summary>
    public class ViWebViewModel
    {
        public decimal SoDu { get; set; }
        public bool LaChuTro { get; set; }
        public List<ViGiaoDich> GiaoDich { get; set; } = new();
    }

    public class ViGiaoDich
    {
        public InvoiceDto HoaDon { get; set; } = new();

        /// true: tiền vào ví (chủ trọ nhận), false: tiền từ ví của mình đã trả.
        public bool LaThu { get; set; }
    }
}
