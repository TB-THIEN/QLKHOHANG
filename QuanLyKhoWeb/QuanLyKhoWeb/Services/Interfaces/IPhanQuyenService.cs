using QuanLyKhoWeb.Models.PhanQuyen;

namespace QuanLyKhoWeb.Services.Interfaces
{
    public interface IPhanQuyenService
    {
        // Danh sách mã hành động (vd. "ton_kho.nhap") mà người dùng được phép.
        Task<List<string>> LayQuyenAsync(int maNguoiDung, CancellationToken ct = default);

        // Menu đã lọc theo quyền, sẵn sàng dựng cây cha/con.
        Task<List<MenuHienThi>> LayMenuAsync(System.Security.Claims.ClaimsPrincipal user, CancellationToken ct = default);

        Task<List<VaiTroPhanQuyen>> LayVaiTroAsync(CancellationToken ct = default);

        Task<VaiTroPhanQuyen?> LayVaiTroAsync(int maVaiTro, CancellationToken ct = default);

        // Ma trận chức năng + hành động, kèm trạng thái đã tick cho vai trò.
        Task<List<ChucNangPhanQuyen>> LayMaTranQuyenAsync(int maVaiTro, CancellationToken ct = default);

        Task LuuQuyenAsync(int maVaiTro, IEnumerable<int> maHanhDongs,
            bool giaoHang, bool duocHuyDon, string? nguoiCapNhat, CancellationToken ct = default);

        Task<int> TaoVaiTroAsync(string tenVaiTro, bool coQuyenHuyDon, bool giaoHang,
            string? nguoiCapNhat, CancellationToken ct = default);

        Task<bool> XoaVaiTroAsync(int maVaiTro, CancellationToken ct = default);
    }
}
