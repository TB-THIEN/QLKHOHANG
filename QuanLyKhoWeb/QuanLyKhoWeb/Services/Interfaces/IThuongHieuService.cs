namespace QuanLyKhoWeb.Services.Interfaces
{
    // Thương hiệu hiển thị ngoài giao diện: tên cửa hàng + logo lấy từ "Thông tin cửa hàng".
    // Tách khỏi CauHinhCuaHangService (dùng cho chứng từ) để sidebar / trang đăng nhập
    // chỉ cần đúng 2 trường này và được cache, không truy vấn DB mỗi lần render.
    public record ThuongHieu(string TenCuaHang, string? DuongDanLogo)
    {
        // Tên mặc định khi bảng cấu hình trống hoặc DB chưa sẵn sàng.
        public const string TenMacDinh = "Sổ Kho";

        public static ThuongHieu MacDinh => new(TenMacDinh, null);
    }

    public interface IThuongHieuService
    {
        Task<ThuongHieu> LayAsync();

        // Gọi sau khi lưu "Thông tin cửa hàng" để lần render kế tiếp thấy ngay tên/logo mới.
        void LamMoi();
    }
}
