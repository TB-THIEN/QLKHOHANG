using System.Security.Claims;

namespace QuanLyKhoWeb.Authorization
{
    // Phân quyền theo vai trò + quyền động.
    // - Quyền động: mỗi quyền là một claim "Quyen" với mã hành động (vd. "ton_kho.nhap"),
    //   được nạp lúc đăng nhập từ bảng quyen_vai_tro.
    // Tên vai trò chỉ xác định phạm vi giao hàng, không tự cấp lại quyền đã thu hồi.
    public static class QuyenNguoiDung
    {
        public const string QuanLy = "Quản lý";
        public const string NhanVienKho = "Nhân viên kho";
        public const string NhanVienBanHang = "Nhân viên bán hàng";
        public const string NhanVienGiaoHang = "Nhân viên giao hàng";

        public const string ClaimQuyen = "Quyen";

        public static string TenVaiTro(ClaimsPrincipal? u) => u?.FindFirst("VaiTro")?.Value ?? "";

        // Người dùng có một trong các mã hành động được truyền vào hay không.
        public static bool CoQuyen(ClaimsPrincipal? u, params string[] maHanhDong)
        {
            if (u?.Identity?.IsAuthenticated != true) return false;
            var ds = u.FindAll(ClaimQuyen).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return maHanhDong.Any(ma => ds.Contains(ma));
        }

        public static bool LaQuanLy(ClaimsPrincipal? u) => TenVaiTro(u) == QuanLy;
        public static bool LaNhanVienKho(ClaimsPrincipal? u) => TenVaiTro(u) == NhanVienKho;
        public static bool LaNhanVienBanHang(ClaimsPrincipal? u) => TenVaiTro(u) == NhanVienBanHang;

        // Nhân viên giao hàng: vai trò chuẩn, hoặc vai trò tự tạo có bật cờ giao_hang.
        public static bool LaNhanVienGiaoHang(ClaimsPrincipal? u)
        {
            if (LaQuanLy(u) || LaNhanVienKho(u) || LaNhanVienBanHang(u)) return false;
            if (TenVaiTro(u) == NhanVienGiaoHang) return true;
            return u?.FindFirst("GiaoHang")?.Value == "True";
        }

        public static bool LaVaiTroGiaoHangChuan(string? tenVaiTro)
            => string.Equals((tenVaiTro ?? "").Trim(), NhanVienGiaoHang, StringComparison.OrdinalIgnoreCase);

        // ---- Quyền theo nhóm chức năng ----

        public static bool XemBaoCao(ClaimsPrincipal? u)
            => CoQuyen(u, "bao_cao.xem");

        public static bool XuatBaoCao(ClaimsPrincipal? u)
            => XemBaoCao(u) && CoQuyen(u, "bao_cao.xuat");

        public static bool QuanLyNhanVien(ClaimsPrincipal? u)
            => CoQuyen(u, "nhan_vien.xem");

        public static bool SuaNhanVien(ClaimsPrincipal? u)
            => QuanLyNhanVien(u) && CoQuyen(u, "nhan_vien.quan_ly");

        public static bool SuaKhuyenMai(ClaimsPrincipal? u)
            => CoQuyen(u, "khuyen_mai.sua");

        public static bool SuaDonHang(ClaimsPrincipal? u)
            => CoQuyen(u, "don_hang.tao");

        public static bool HuyDon(ClaimsPrincipal? u)
            => CoQuyen(u, "don_hang.huy");

        public static bool TraHang(ClaimsPrincipal? u)
            => CoQuyen(u, "don_hang.tra");

        public static bool SuaVanChuyen(ClaimsPrincipal? u)
            => CoQuyen(u, "van_chuyen.sua");

        public static bool XacNhanGiao(ClaimsPrincipal? u)
            => CoQuyen(u, "van_chuyen.xac_nhan");

        public static bool SuaNhaCungCap(ClaimsPrincipal? u)
            => CoQuyen(u, "nha_cung_cap.sua");

        public static bool SuaCauHinhCuaHang(ClaimsPrincipal? u)
            => CoQuyen(u, "cau_hinh.sua");

        public static bool InChungTu(ClaimsPrincipal? u)
            => CoQuyen(u, "chung_tu.in");

        public static bool SuaSanPham(ClaimsPrincipal? u)
            => CoQuyen(u, "san_pham.sua");

        public static bool SuaKhuHang(ClaimsPrincipal? u)
            => CoQuyen(u, "khu_hang.sua");

        public static bool NhapKho(ClaimsPrincipal? u)
            => XemTonKho(u) && CoQuyen(u, "ton_kho.nhap");

        public static bool XemTonKho(ClaimsPrincipal? u)
            => CoQuyen(u, "ton_kho.xem");

        public static bool XuatBaoCaoTonKho(ClaimsPrincipal? u)
            => XemTonKho(u) && CoQuyen(u, "ton_kho.xuat_bao_cao");

        // ---- Phân quyền động / quản trị ----

        public static bool XemPhanQuyen(ClaimsPrincipal? u)
            => CoQuyen(u, "vai_tro.xem", "vai_tro.quan_ly", "he_thong.quan_ly");

        public static bool PhanQuyen(ClaimsPrincipal? u)
            => CoQuyen(u, "vai_tro.quan_ly", "he_thong.quan_ly");

        public static bool QuanTriHeThong(ClaimsPrincipal? u)
            => CoQuyen(u, "he_thong.quan_ly");

        // ---- Trợ lý AI ----

        public static bool DungTroLyAi(ClaimsPrincipal? u)
            => CoQuyen(u, "ai.su_dung");

        public static bool AiTraCuu(ClaimsPrincipal? u)
            => DungTroLyAi(u) && CoQuyen(u, "ai.tra_cuu");

        public static bool AiTaoPhieuNhap(ClaimsPrincipal? u)
            => NhapKho(u) && CoQuyen(u, "ai.tao_phieu_nhap");

        public static bool AiTaoNhaCungCap(ClaimsPrincipal? u)
            => CoQuyen(u, "nha_cung_cap.xem") && CoQuyen(u, "ai.tao_nha_cung_cap");

        public static bool AiTaoSanPham(ClaimsPrincipal? u)
            => SuaSanPham(u) && CoQuyen(u, "san_pham.xem") && CoQuyen(u, "ai.tao_san_pham");

        public static bool AiTaoNhanVien(ClaimsPrincipal? u)
            => SuaNhanVien(u) && CoQuyen(u, "ai.tao_nhan_vien");

        public static bool AiXuatBaoCao(ClaimsPrincipal? u)
            => CoQuyen(u, "ai.xuat_bao_cao") && (XuatBaoCao(u) || XuatBaoCaoTonKho(u));

        public static int? MaNguoiDung(ClaimsPrincipal? u) =>
            int.TryParse(u?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    }
}
