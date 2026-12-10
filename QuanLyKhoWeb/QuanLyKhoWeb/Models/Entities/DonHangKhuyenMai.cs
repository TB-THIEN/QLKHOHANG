using System;

namespace QuanLyKhoWeb.Models.Entities;

// Mỗi dòng = một chương trình khuyến mãi đã áp cho đơn hàng.
// Đơn mới có thể áp nhiều chương trình nên danh sách nằm ở bảng này,
// cột don_hang.ma_khuyen_mai chỉ còn dùng cho đơn cũ.
public partial class DonHangKhuyenMai
{
    public int MaDonHang { get; set; }

    public int MaKhuyenMai { get; set; }

    // Số tiền chương trình này đã giảm cho đơn (0 với loại tặng hàng).
    public decimal SoTienGiam { get; set; }

    public virtual DonHang MaDonHangNavigation { get; set; } = null!;

    public virtual KhuyenMai MaKhuyenMaiNavigation { get; set; } = null!;
}
