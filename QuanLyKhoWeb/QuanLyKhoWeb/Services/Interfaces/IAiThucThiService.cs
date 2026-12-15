using QuanLyKhoWeb.Services.Ai;

namespace QuanLyKhoWeb.Services.Interfaces
{
    // Thực thi các bản nháp do trợ lý AI chuẩn bị, CHỈ sau khi người dùng bấm xác nhận.
    public interface IAiThucThiService
    {
        Task<(bool ThanhCong, string? Loi, string? Ma)> TaoNhaCungCapAsync(
            NhaCungCapTaoMoi yeuCau, string? nguoiTao, CancellationToken ct = default);

        Task<(bool ThanhCong, string? Loi, int MaSku, string? MaCode)> TaoSanPhamAsync(
            SanPhamTaoMoi yeuCau, int? maNguoiThucHien, CancellationToken ct = default);

        Task<(bool ThanhCong, string? Loi, int MaPhieu, string? MaCode)> TaoPhieuNhapAsync(
            PhieuNhapTaoMoi yeuCau, int? maNguoiTao, string? nguoiTao,
            CancellationToken ct = default);
    }
}
