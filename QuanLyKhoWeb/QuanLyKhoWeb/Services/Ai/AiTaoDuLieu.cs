namespace QuanLyKhoWeb.Services.Ai
{
    // Dữ liệu nhà cung cấp trợ lý chuẩn bị tạo (chưa ghi cho tới khi người dùng xác nhận).
    public class NhaCungCapTaoMoi
    {
        public string Ten { get; set; } = string.Empty;
        public string? SoDienThoai { get; set; }
        public string? DiaChi { get; set; }
        public string? Email { get; set; }
    }

    // Dữ liệu một sản phẩm mới. sp_TaoSanPham bắt buộc chất liệu, màu sắc, ngày lô hàng,
    // nên các trường này luôn có giá trị mặc định hợp lý thay vì để trống.
    public class SanPhamTaoMoi
    {
        public string Ten { get; set; } = string.Empty;
        public decimal GiaBan { get; set; }
        public decimal GiaVon { get; set; }
        public string? DanhMuc { get; set; }
        public string? NhanHieu { get; set; }
        public string? LoaiSanPham { get; set; }
        public string? MoTa { get; set; }
        public string ChatLieu { get; set; } = "Tổng hợp";
        public string MauSac { get; set; } = "Nhiều màu";
        public DateOnly NgayLoHang { get; set; }
    }

    // Một dòng hàng trong phiếu nhập nháp. Nếu MaSku có giá trị thì dùng sản phẩm sẵn có;
    // nếu không, SanPham chứa thông tin sản phẩm mới sẽ được tạo cùng lúc với phiếu.
    public class DongNhapTaoMoi
    {
        public int? MaSku { get; set; }
        public string TenSanPham { get; set; } = string.Empty;
        public int SoLuong { get; set; }
        public decimal DonGia { get; set; }
        public decimal GiaBan { get; set; }
        public SanPhamTaoMoi? SanPhamMoi { get; set; }
    }

    public class PhieuNhapTaoMoi
    {
        public int? MaNhaCungCap { get; set; }
        public string? TenNhaCungCap { get; set; }
        public NhaCungCapTaoMoi? NhaCungCapMoi { get; set; }
        public DateTime NgayNhap { get; set; }
        public string? GhiChu { get; set; }
        public List<DongNhapTaoMoi> Dongs { get; set; } = new();
    }

    // Một tệp/link tải về mà trợ lý trả kèm câu trả lời.
    public class TepKetQua
    {
        public string Ten { get; set; } = string.Empty;
        public string DuongDan { get; set; } = string.Empty;
    }

    public class TaiLieuDinhKem
    {
        public string Ten { get; set; } = string.Empty;
        public string NoiDung { get; set; } = string.Empty;
    }
}
