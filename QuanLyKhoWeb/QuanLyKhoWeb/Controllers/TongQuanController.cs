using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Data;

namespace QuanLyKhoWeb.Controllers
{
    [Microsoft.AspNetCore.Authorization.Authorize(Policy = "XemTongQuan")]
    public class TongQuanController : Controller
    {
        private readonly DoAnQlkContext _context;
        public TongQuanController(DoAnQlkContext context) => _context = context;

        // Tổng quan: thẻ thống kê + xem đơn hàng từng ngày bằng ô chọn lịch
        // (mặc định hôm nay; chọn ngày khác chỉ hiện đơn ngày đó)
        public async Task<IActionResult> Index(string? search, DateOnly? ngay)
        {
            ViewData["SearchValue"] = search;
            var ngayXem = ngay ?? DateOnly.FromDateTime(DateTime.Today);
            ViewBag.NgayXem = ngayXem.ToString("yyyy-MM-dd");
            ViewBag.NgayXemHienThi = ngayXem.ToString("dd/MM/yyyy");
            var dauNgay = ngayXem.ToDateTime(TimeOnly.MinValue);
            var cuoiNgay = dauNgay.AddDays(1);

            if (QuyenNguoiDung.XemTonKho(User))
            {
                ViewBag.TongTonKho = await _context.SanPhamSkus.SumAsync(s => (int?)s.SoLuong) ?? 0;
                ViewBag.SanPhamSapHet = await _context.SanPhamSkus.CountAsync(s => s.SoLuong <= 5);
            }
            if (!QuyenNguoiDung.CoQuyen(User, "don_hang.xem")) return View();

            // Nhân viên giao hàng chỉ thấy đơn có vận đơn gán cho chính mình.
            var laGiaoHang = QuyenNguoiDung.LaNhanVienGiaoHang(User);
            var toiLaAi = QuyenNguoiDung.MaNguoiDung(User);
            ViewBag.LaGiaoHang = laGiaoHang;

            var qDon = _context.DonHangs
                .Where(d => d.NgayDatHang >= dauNgay && d.NgayDatHang < cuoiNgay
                    && d.TrangThai != "CANCELLED");
            if (laGiaoHang)
            {
                qDon = toiLaAi.HasValue
                    ? qDon.Where(d => d.TrangThai != "CHO_XAC_NHAN" && d.VanDon != null && d.VanDon.MaNhanVienGiaoHang == toiLaAi.Value)
                    : qDon.Where(d => false);
            }
            var donTrongNgay = await qDon.ToListAsync();

            // Ô tìm kiếm của trang chỉ lọc bảng đơn bên dưới, số liệu tổng quan giữ nguyên cả ngày.
            var donHienThi = donTrongNgay;
            if (!string.IsNullOrWhiteSpace(search))
                donHienThi = donTrongNgay.Where(d => (d.MaCodeDonHang ?? "").Contains(search)
                    || (d.TenKhachHangGiao ?? "").Contains(search)
                    || (d.SdtKhachHangGiao ?? "").Contains(search)).ToList();

            ViewBag.DonHomNay = donTrongNgay.Count;
            // Doanh thu chỉ tính đơn đã hoàn tất (đơn Chờ xác nhận chưa thu tiền)
            if (QuyenNguoiDung.XemBaoCao(User))
                ViewBag.DoanhThuHomNay = donTrongNgay.Where(d => d.TrangThai == "COMPLETED").Sum(d => d.ThanhTien);
            ViewBag.DonMoiNhat = donHienThi.OrderByDescending(d => d.NgayDatHang).Take(30).ToList();

            return View();
        }
    }
}
