using QuanLyKhoWeb.Models.Entities;

namespace QuanLyKhoWeb.Models.ViewModels
{
    // Trang "Đơn hàng và Vận chuyển" gồm 3 tab:
    //  - shop  : đơn nhận tại shop
    //  - giao  : đơn giao hàng (có vận đơn)
    //  - nvgiao: thống kê nhân viên giao hàng
    public class DonHangIndexVm
    {
        public const string TabShop = "shop";
        public const string TabGiao = "giao";
        public const string TabNhanVienGiao = "nvgiao";

        public string Tab { get; set; } = TabShop;

        // Nhân viên giao hàng chỉ thấy tab Đơn giao.
        public bool LaGiaoHang { get; set; }

        // Nhân viên kho: xem được cả 3 tab nhưng chỉ đọc.
        public bool ChiDoc { get; set; }

        // Trang riêng "Đơn của nhân viên giao": vào từ cột Chức năng ở tab Nhân viên giao.
        // Khi bật, giao diện ẩn 3 tab, chỉ hiện danh sách đơn giao + nút Quay lại + bộ lọc.
        public bool XemTheoNhanVienGiao { get; set; }
        public string? TenNhanVienGiao { get; set; }

        public List<DonHang> DonHangs { get; set; } = new();

        public List<NhanVienGiaoHangVm> NhanVienGiaoHangs { get; set; } = new();

        // Danh sách nhân viên giao đang hoạt động: dùng cho bộ lọc và trang Tạo đơn.
        public List<NguoiDung> DanhSachNvGiao { get; set; } = new();

        public string? Search { get; set; }
        public string? TuNgay { get; set; }
        public string? DenNgay { get; set; }
        public string? TrangThai { get; set; }

        // null = tất cả; 0 = chưa phân công; > 0 = mã nhân viên giao.
        public int? MaNhanVienGiao { get; set; }

        public int Trang { get; set; } = 1;
        public int TotalPage { get; set; } = 1;
        public int Total { get; set; }
        public int PageSize { get; set; } = 30;
    }

    public class NhanVienGiaoHangVm
    {
        public int MaNguoiDung { get; set; }
        public string HoTen { get; set; } = string.Empty;
        public string? SoDienThoai { get; set; }

        // Số đơn đã giao trong kỳ lọc (theo ngày giao thành công).
        public int SoDonDaGiao { get; set; }

        // Số đơn đang giao hiện tại (không phụ thuộc kỳ lọc).
        public int SoDonDangGiao { get; set; }

        public bool DangGiao => SoDonDangGiao > 0;
    }
}
