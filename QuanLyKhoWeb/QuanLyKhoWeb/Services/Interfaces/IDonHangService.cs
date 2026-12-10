namespace QuanLyKhoWeb.Services.Interfaces
{
    // sp_TaoDonHang (bản mới nhất) chỉ nhận ma_sku + so_luong trong ChiTietDonHang_Type;
    // đơn giá được SP tự lấy từ gia_tien tại thời điểm bán, không nhận từ client.
    public class TaoDonHangItem
    {
        public int MaSku { get; set; }
        public int SoLuong { get; set; }
    }

    public interface IDonHangService
    {
        Task<(bool ThanhCong, string ThongBao)> HuyDonHangAsync(int maDonHang, int maNguoiThucHien, string? lyDoHuy);

        // Chốt đơn đang Chờ xác nhận: nhận tại shop -> Hoàn tất + Đã thanh toán;
        // giao hàng -> Đã xác nhận (chờ giao, giao xong trigger tự hoàn tất).
        Task<(bool ThanhCong, string ThongBao)> XacNhanDonHangAsync(int maDonHang);

        // Trả hàng: chỉ đơn đã giao cho khách (COMPLETED). SP kiểm tra quyền +
        // (với đơn giao hàng) vận đơn phải đã được xác nhận Đã giao; hoàn tồn kho.
        Task<(bool ThanhCong, string ThongBao)> TraHangAsync(int maDonHang, int maNguoiThucHien, string? lyDoTra);

        // Khớp đúng chữ ký sp_TaoDonHang mới nhất: tên/SĐT/địa chỉ khách được SP lưu
        // trực tiếp vào đơn (ten_khach_hang_giao/sdt_khach_hang_giao/dia_chi_giao_hang);
        // tiền giảm giá do SP tự tính theo danh sách chương trình khuyến mãi, không
        // truyền từ client. giaThuongLuong = giá bán sau khi thương lượng với khách
        // (trước khuyến mãi; null = giữ giá niêm yết).
        Task<(bool ThanhCong, string ThongBao, int? MaDonHang)> TaoDonHangAsync(
            int maNhanVien, int? maKhachHang,
            string? tenKhachHang, string? sdtKhachHang, string? diaChiGiaoHang,
            List<int> maKhuyenMais, decimal phiVanChuyen, string hinhThucNhanHang,
            string? ghiChu, List<TaoDonHangItem> chiTiet, decimal? giaThuongLuong,
            int? maNhanVienGiaoHang = null, bool apDungThueVat = false);
    }
}