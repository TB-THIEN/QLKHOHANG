namespace QuanLyKhoWeb.Models.PhanQuyen
{
    // Một mục menu đã được lọc theo quyền của người dùng đang đăng nhập.
    public class MenuHienThi
    {
        public int MaMenu { get; set; }
        public int? MaMenuCha { get; set; }
        public string TenMenu { get; set; } = string.Empty;
        public string? Url { get; set; }
        public string? Icon { get; set; }
        public int ThuTu { get; set; }
        public bool DuocPhep { get; set; }
        public List<MenuHienThi> Con { get; set; } = new();
    }

    public class VaiTroPhanQuyen
    {
        public int MaVaiTro { get; set; }
        public string TenVaiTro { get; set; } = string.Empty;
        public bool CoQuyenHuyDon { get; set; }
        public bool GiaoHang { get; set; }
        public int SoNguoiDung { get; set; }
        public int SoQuyen { get; set; }
    }

    public class HanhDongPhanQuyen
    {
        public int MaHanhDong { get; set; }
        public string MaCode { get; set; } = string.Empty;
        public string TenHanhDong { get; set; } = string.Empty;
        public string? Policy { get; set; }
        public bool DuocPhep { get; set; }
    }

    public class ChucNangPhanQuyen
    {
        public int MaChucNang { get; set; }
        public string MaCode { get; set; } = string.Empty;
        public string TenChucNang { get; set; } = string.Empty;
        public string? Icon { get; set; }
        public List<HanhDongPhanQuyen> HanhDongs { get; set; } = new();
    }
}
