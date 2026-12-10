namespace QuanLyKhoWeb.Models.ViewModels
{
    /// <summary>Dữ liệu một tháng của biểu đồ doanh thu.</summary>
    public class ThangDoanhThuVm
    {
        public int Thang { get; set; }
        public int SoDon { get; set; }

        /// <summary>Tổng số hàng (cộng số lượng trên các dòng của đơn hoàn tất) trong tháng.</summary>
        public int TongSoHang { get; set; }

        public decimal DoanhThu { get; set; }
    }

    /// <summary>Dữ liệu một tháng của biểu đồ đơn hàng.</summary>
    public class ThangDonHangVm
    {
        public int Thang { get; set; }
        public int TongDon { get; set; }
        public int HoanTat { get; set; }
        public int DaHuy { get; set; }
        public int DaTra { get; set; }
        public int ChoXuLy { get; set; }
        public decimal GiaTri { get; set; }
    }

    /// <summary>Dòng trong bảng xếp hạng sản phẩm bán chạy.</summary>
    public class TopSanPhamVm
    {
        public int MaSku { get; set; }
        public string MaCodeSku { get; set; } = "";
        public string TenSanPham { get; set; } = "";
        public string? HinhAnh { get; set; }
        public int SoLuong { get; set; }
        public decimal DoanhThu { get; set; }
    }

    /// <summary>Một dòng hàng của đơn, dùng cho sheet Excel chi tiết đơn đầy đủ.</summary>
    public class DonHangDongVm
    {
        public string MaCodeSku { get; set; } = "";
        public string TenSanPham { get; set; } = "";
        public string QuyCach { get; set; } = "";
        public int SoLuong { get; set; }
        public decimal DonGia { get; set; }
        public decimal GiaVon { get; set; }
        public decimal ThanhTienDong { get; set; }

        /// <summary>Dòng hàng tặng của chương trình "Mua X tặng Y" (đơn giá 0).</summary>
        public bool LaHangTang { get; set; }
    }

    /// <summary>Một đơn hàng chi tiết dùng cho bảng kê của tháng.</summary>
    public class DonHangChiTietVm
    {
        public int MaDonHang { get; set; }
        public string MaCodeDonHang { get; set; } = "";
        public DateTime NgayDat { get; set; }
        public string KhachHang { get; set; } = "";
        public string DienThoai { get; set; } = "";
        public string DiaChi { get; set; } = "";
        public string NhanVien { get; set; } = "";
        public string HinhThuc { get; set; } = "";
        public int SoDong { get; set; }
        public int SoLuong { get; set; }
        public decimal TongHang { get; set; }
        public decimal GiamGia { get; set; }
        public decimal PhiVanChuyen { get; set; }

        /// <summary>Tiền thuế VAT 8% của đơn (0 nếu đơn không áp thuế).</summary>
        public decimal TienThueVat { get; set; }

        public decimal ThanhTien { get; set; }
        public string TrangThai { get; set; } = "";
        public string ThanhToan { get; set; } = "";
        public string SanPham { get; set; } = "";

        /// <summary>Các chương trình khuyến mãi đã áp (nhiều chương trình/đơn).</summary>
        public string KhuyenMai { get; set; } = "";

        /// <summary>Tổng giá vốn của các dòng hàng trong đơn (hàng tặng tính theo giá vốn).</summary>
        public decimal GiaVon { get; set; }

        /// <summary>Lợi nhuận gộp = thành tiền khách trả − thuế VAT − phí ship − giá vốn (hàng tặng vẫn tính giá vốn).</summary>
        public decimal LoiNhuan { get; set; }

        public string GhiChu { get; set; } = "";

        public List<DonHangDongVm> DongHangs { get; set; } = new();
    }

    /// <summary>Một tháng của phần thống kê trả hàng (đơn đã trả, hàng đã nhập lại kho, tiền hoàn).</summary>
    public class ThangTraHangVm
    {
        public int Thang { get; set; }
        public int SoDonTra { get; set; }
        public int SoLuongTra { get; set; }
        public decimal TienHoan { get; set; }
    }

    /// <summary>Một đơn đã trả hàng, dùng cho bảng chi tiết tháng của chế độ Trả hàng.</summary>
    public class DonTraVm
    {
        public int MaDonHang { get; set; }
        public string MaCodeDonHang { get; set; } = "";
        public DateTime NgayTra { get; set; }
        public string KhachHang { get; set; } = "";
        public string DienThoai { get; set; } = "";
        public string NhanVien { get; set; } = "";
        public int SoLuong { get; set; }
        public decimal TienHoan { get; set; }
        public string LyDoTra { get; set; } = "";
        public string SanPham { get; set; } = "";
    }

    /// <summary>Một phiếu nhập chi tiết dùng cho bảng nhập kho của tháng.</summary>
    public class PhieuNhapChiTietVm
    {
        public int MaPhieuNhap { get; set; }
        public string MaCodePhieuNhap { get; set; } = "";
        public DateTime NgayNhap { get; set; }
        public string NhaCungCap { get; set; } = "";
        public string NguoiTao { get; set; } = "";
        public int SoDong { get; set; }
        public int SoLuong { get; set; }
        public decimal TongTien { get; set; }
        public string TrangThai { get; set; } = "";
    }

    /// <summary>Toàn bộ dữ liệu của trang Báo cáo, dùng chung cho giao diện và file Excel.</summary>
    public class BaoCaoVm
    {
        public string CheDo { get; set; } = "doanhthu";
        public int Nam { get; set; }
        public int? Thang { get; set; }

        /// <summary>Quý đang xuất (1-4). Chỉ dùng cho file Excel xuất theo quý.</summary>
        public int? Quy { get; set; }

        /// <summary>Các năm có dữ liệu bán hàng/nhập kho (mới nhất trước).</summary>
        public List<int> NamCoDuLieu { get; set; } = new();

        public List<int> DanhSachNam { get; set; } = new();

        public List<ThangDoanhThuVm> DoanhThuThang { get; set; } = new();
        public List<ThangDonHangVm> DonHangThang { get; set; } = new();
        public List<TopSanPhamVm> TopSanPham { get; set; } = new();

        public decimal DoanhThuCaNam { get; set; }
        public int SoDonCaNam { get; set; }
        public int TongSoHangCaNam { get; set; }

        public List<DonHangChiTietVm> DonHangChiTiet { get; set; } = new();
        public List<PhieuNhapChiTietVm> PhieuNhapChiTiet { get; set; } = new();

        /// <summary>Thống kê trả hàng theo tháng trong năm đang chọn.</summary>
        public List<ThangTraHangVm> TraHangThang { get; set; } = new();

        /// <summary>Danh sách đơn đã trả của tháng đang chọn (chế độ Trả hàng).</summary>
        public List<DonTraVm> DonTraChiTiet { get; set; } = new();

        public int SoDonTraCaNam { get; set; }
        public int SoLuongTraCaNam { get; set; }
        public decimal TienHoanCaNam { get; set; }
    }
}
