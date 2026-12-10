using System.ComponentModel.DataAnnotations;

namespace QuanLyKhoWeb.Models.ViewModels
{
    public class DonHangItemVm
    {
        public int MaSku { get; set; }
        public string MaCodeSku { get; set; } = string.Empty;
        public string TenSanPham { get; set; } = string.Empty;
        public decimal DonGia { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Số lượng phải >= 1")]
        public int SoLuong { get; set; } = 1;
    }

    public class DonHangCreateVm
    {
        // Mã đơn tự sinh - hiển thị readonly, không nhập
        public string MaDonHienThi => "(Tự động sinh)";

        // Mỗi đơn áp được nhiều chương trình khuyến mãi (chọn từ listdown rồi bấm Thêm).
        [Display(Name = "Mã giảm giá")]
        public List<int> MaKhuyenMais { get; set; } = new();

        [Display(Name = "Hình thức nhận hàng")]
        public string HinhThucNhanHang { get; set; } = "GIAO_HANG";

        // Chỉ dùng khi hình thức là Giao hàng: gán nhân viên giao ngay lúc tạo đơn.
        [Display(Name = "Nhân viên giao hàng")]
        public int? MaNhanVienGiaoHang { get; set; }

        public decimal PhiVanChuyen { get; set; } = 0;

        // Chọn ô "Áp dụng thuế VAT 8%" khi tạo đơn; không chọn thì đơn không cộng thuế.
        [Display(Name = "Áp dụng thuế VAT 8%")]
        public bool ApDungThueVat { get; set; }

        // Giá bán thực tế sau khi thương lượng với khách (trước khuyến mãi).
        // Nhân viên gõ số tiền đã chốt với khách; mã khuyến mãi sẽ giảm trên
        // chính số này. Để trống = giữ nguyên giá bán niêm yết.
        [Display(Name = "Giá sau thương lượng")]
        public decimal? GiaThuongLuong { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập tên khách hàng")]
        [Display(Name = "Tên khách hàng")]
        public string? TenKhachHangGiao { get; set; }
        [Required(ErrorMessage = "Vui lòng nhập số điện thoại")]
        [Display(Name = "Số điện thoại")]
        public string? SdtKhachHangGiao { get; set; }
        [Required(ErrorMessage = "Vui lòng nhập địa chỉ")]
        [Display(Name = "Địa chỉ")]
        public string? DiaChiGiaoHang { get; set; }

        public string? GhiChu { get; set; }

        public List<DonHangItemVm> Items { get; set; } = new();
    }
}
