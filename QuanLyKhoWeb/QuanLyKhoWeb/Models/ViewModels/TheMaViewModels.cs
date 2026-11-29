namespace QuanLyKhoWeb.Models.ViewModels
{
    // Một đoạn của mã "sống" (mã SKU dự kiến): Khoa dùng cho data-part để JS cập nhật,
    // Chu là chữ mẫu hiển thị trước khi người dùng nhập.
    public record PhanMa(string Khoa, string Chu);

    // Thẻ hiển thị mã dùng chung cho các trang tạo mới (đơn hàng, sản phẩm, khuyến mãi,
    // nhà cung cấp, phiếu nhập) để 5 màn hình có cùng một kiểu khối mã, gọn và thống nhất.
    public class TheMaVm
    {
        // Nhãn nhỏ phía trên, VD: "Mã đơn", "Mã SKU dự kiến".
        public string Nhan { get; set; } = string.Empty;

        // Icon bootstrap-icons, không kèm tiền tố "bi ".
        public string Icon { get; set; } = "bi-upc-scan";

        // Mã đã biết (mã sắp tạo) — bỏ trống khi ChoSinh = true.
        public string? Ma { get; set; }

        // Mã "sống": các đoạn được cập nhật theo ô nhập (chỉ trang Tạo sản phẩm).
        public IReadOnlyList<PhanMa>? Phan { get; set; }

        // Dấu phân cách giữa các đoạn (mặc định "-").
        public Func<int, string>? DauNoi { get; set; }

        // true: chưa có mã, hệ thống cấp sau khi lưu.
        public bool ChoSinh { get; set; }

        // Dòng giải thích ngắn dưới mã (tùy chọn).
        public string? GhiChu { get; set; }

        // id của phần tử mã (JS bám vào để cập nhật, VD: skuPreview).
        public string? Id { get; set; }
    }
}
