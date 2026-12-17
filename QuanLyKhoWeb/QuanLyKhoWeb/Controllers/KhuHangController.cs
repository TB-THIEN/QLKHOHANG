using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Models.Entities;
using QuanLyKhoWeb.Models.ViewModels;
using QuanLyKhoWeb.Services.Interfaces;
using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Security.Claims;

namespace QuanLyKhoWeb.Controllers
{
    [Authorize(Policy = "XemKhuHang")]
    public class KhuHangController : Controller
    {
        private readonly DoAnQlkContext _context;
        private readonly IDbConnectionFactory _factory;
        public KhuHangController(DoAnQlkContext context, IDbConnectionFactory factory)
        {
            _context = context;
            _factory = factory;
        }

        public async Task<IActionResult> Index(string? search)
        {
            var khus = await _context.KhuVucKhos
                .Include(k => k.KeHangs)
                    .ThenInclude(ke => ke.TonKhoKeHangs)
                        .ThenInclude(t => t.MaSkuNavigation)
                            .ThenInclude(s => s.MaMauSanPhamNavigation)
                .Include(k => k.TonKhoKhus)
                    .ThenInclude(t => t.MaSkuNavigation)
                        .ThenInclude(s => s.MaMauSanPhamNavigation)
                .OrderBy(k => k.TenKhuVuc)
                .ToListAsync();

            var vm = new KhuHangIndexVm { Search = search?.Trim(), KhuChonDich = khus };

            if (!string.IsNullOrWhiteSpace(vm.Search))
            {
                var s = vm.Search;

                // Kết quả tìm hàng hóa: khớp trực tiếp hoặc đang nằm trong khu/kệ khớp từ khóa.
                var skuTrongKhuKhop = khus
                    .Where(k => k.TenKhuVuc.Contains(s, StringComparison.OrdinalIgnoreCase)
                        || k.KeHangs.Any(ke => ke.TenKeHang.Contains(s, StringComparison.OrdinalIgnoreCase)))
                    .SelectMany(k => k.TonKhoKhus.Select(t => t.MaSku)
                        .Concat(k.KeHangs.SelectMany(ke => ke.TonKhoKeHangs.Select(t => t.MaSku))))
                    .Distinct()
                    .ToList();

                var skus = await _context.SanPhamSkus
                    .Include(x => x.MaMauSanPhamNavigation)
                    .Where(x => x.MaCodeSku.Contains(s)
                        || x.MaMauSanPhamNavigation.TenSanPham.Contains(s)
                        || skuTrongKhuKhop.Contains(x.MaSku))
                    .OrderBy(x => x.MaMauSanPhamNavigation.TenSanPham)
                    .Take(100)
                    .ToListAsync();

                foreach (var sku in skus)
                {
                    var kq = new HangTimKiemVm
                    {
                        MaSku = sku.MaSku,
                        TenSanPham = sku.MaMauSanPhamNavigation?.TenSanPham ?? "",
                        MaCodeSku = sku.MaCodeSku,
                        HinhAnh = sku.MaMauSanPhamNavigation?.DuongDanHinhAnh,
                        GiaTien = sku.GiaTien,
                        SoLuongTon = sku.SoLuong
                    };
                    foreach (var khu in khus)
                    {
                        var slKhu = khu.TonKhoKhus.FirstOrDefault(t => t.MaSku == sku.MaSku)?.SoLuong ?? 0;
                        if (slKhu > 0) kq.ViTri.Add($"{khu.TenKhuVuc} (chưa xếp kệ): {slKhu}");
                        foreach (var ke in khu.KeHangs)
                        {
                            var slKe = ke.TonKhoKeHangs.FirstOrDefault(t => t.MaSku == sku.MaSku)?.SoLuong ?? 0;
                            if (slKe > 0) kq.ViTri.Add($"{khu.TenKhuVuc} / {ke.TenKeHang}: {slKe}");
                        }
                    }
                    vm.KetQua.Add(kq);
                }

                // Sơ đồ chỉ giữ khu/kệ có liên quan tới từ khóa.
                vm.Khus = khus.Where(k =>
                    k.TenKhuVuc.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                    k.KeHangs.Any(ke => ke.TenKeHang.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                        ke.TonKhoKeHangs.Any(t => TenSku(t.MaSkuNavigation).Contains(s, StringComparison.OrdinalIgnoreCase))) ||
                    k.TonKhoKhus.Any(t => TenSku(t.MaSkuNavigation).Contains(s, StringComparison.OrdinalIgnoreCase))
                ).ToList();
            }
            else
            {
                vm.Khus = khus;
            }

            return View(vm);
        }

        private static string TenSku(SanPhamSku? sku)
            => sku == null ? "" : $"{sku.MaCodeSku} {sku.MaMauSanPhamNavigation?.TenSanPham}";

        // Tạo/sửa/xóa khu-kệ và xếp/gỡ hàng: Quản lý + NV kho + NV bán hàng (chặn NV giao hàng).
        // Xem sơ đồ thì mọi tài khoản đăng nhập đều được.
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> TaoKhu(string tenKhu)
        {
            if (string.IsNullOrWhiteSpace(tenKhu))
            {
                TempData["Loi"] = "Vui lòng nhập tên khu hàng.";
                return RedirectToAction(nameof(Index));
            }
            if (await _context.KhuVucKhos.AnyAsync(k => k.TenKhuVuc == tenKhu))
            {
                TempData["Loi"] = "Tên khu hàng đã tồn tại.";
                return RedirectToAction(nameof(Index));
            }
            _context.KhuVucKhos.Add(new KhuVucKho { TenKhuVuc = tenKhu.Trim(), LoaiKhuVuc = "STORAGE", TrangThaiHoatDong = true });
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = $"Đã tạo {tenKhu}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> TaoKe(int maKhuVuc, string tenKe)
        {
            if (string.IsNullOrWhiteSpace(tenKe))
            {
                TempData["Loi"] = "Vui lòng nhập tên kệ.";
                return RedirectToAction(nameof(Index));
            }
            if (await _context.KeHangs.AnyAsync(k => k.MaKhuVuc == maKhuVuc && k.TenKeHang == tenKe))
            {
                TempData["Loi"] = "Tên kệ đã tồn tại trong khu này.";
                return RedirectToAction(nameof(Index));
            }
            _context.KeHangs.Add(new KeHang { MaKhuVuc = maKhuVuc, TenKeHang = tenKe.Trim(), NgayTao = DateTime.Now });
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = $"Đã tạo {tenKe}.";
            return RedirectToAction(nameof(Index));
        }

        // Tìm sản phẩm để thêm vào kệ (hiển thị hình + tên).
        // Không nhập gì -> trả tối đa 60 món để lướt chọn; có từ khóa -> 10 gợi ý khớp nhất
        public async Task<IActionResult> TimSanPham(string term)
        {
            var layBaoNhieu = string.IsNullOrEmpty(term) ? 60 : 10;
            var list = await _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation)
                .Where(s => string.IsNullOrEmpty(term) ||
                    s.MaCodeSku.Contains(term) ||
                    s.MaMauSanPhamNavigation.TenSanPham.Contains(term))
                .Take(layBaoNhieu)
                .Select(s => new
                {
                    s.MaSku,
                    s.MaCodeSku,
                    ten = s.MaMauSanPhamNavigation.TenSanPham,
                    hinh = s.MaMauSanPhamNavigation.DuongDanHinhAnh,
                    s.GiaTien
                }).ToListAsync();
            return Json(list);
        }

        // Xếp hàng lên kệ với số lượng nhập tay: gọi sp_ThemSkuVaoKe để upsert an toàn khi
        // có đụng độ đồng thời và tự ghi nhật ký tồn kho (CHUYEN_KE), thay vì sửa EF trực tiếp.
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ThemHangVaoKe(int maKeHang, int maSku, int soLuong = 1)
        {
            if (soLuong <= 0)
            {
                TempData["Loi"] = "Số lượng xếp lên kệ phải lớn hơn 0.";
                return RedirectToAction(nameof(Index));
            }
            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                var p = new DynamicParameters();
                p.Add("@ma_sku", maSku);
                p.Add("@ma_ke_hang", maKeHang);
                p.Add("@so_luong", soLuong);
                p.Add("@ma_nguoi_thuc_hien", maNguoi);
                await conn.OpenAsync();
                await conn.ExecuteAsync("sp_ThemSkuVaoKe", p, commandType: CommandType.StoredProcedure);
                TempData["ThongBao"] = $"Đã thêm {soLuong} sản phẩm vào kệ.";
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        // Xếp hàng trực tiếp vào khu (dùng khi khu chưa có kệ hoặc không muốn chọn kệ).
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ThemHangVaoKhu(int maKhuVuc, int maSku, int soLuong = 1)
        {
            if (soLuong <= 0)
            {
                TempData["Loi"] = "Số lượng xếp vào khu phải lớn hơn 0.";
                return RedirectToAction(nameof(Index));
            }
            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                var p = new DynamicParameters();
                p.Add("@ma_sku", maSku);
                p.Add("@ma_khu_vuc", maKhuVuc);
                p.Add("@so_luong", soLuong);
                p.Add("@ma_nguoi_thuc_hien", maNguoi);
                await conn.OpenAsync();
                await conn.ExecuteAsync("sp_ThemSkuVaoKhu", p, commandType: CommandType.StoredProcedure);
                TempData["ThongBao"] = $"Đã thêm {soLuong} sản phẩm vào khu.";
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        // Xóa sản phẩm RA KHỎI KHU (chỉ gỡ vị trí xếp, không xóa sản phẩm/tồn kho).
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaHangKhoiKhu(int maKhuVuc, int maSku)
        {
            // Chỉ tầng SQL được xóa dòng xếp hàng; SP chặn khi đơn còn tham chiếu.
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                var p = new DynamicParameters();
                p.Add("@ma_sku", maSku);
                p.Add("@loai_vi_tri", "KHU");
                p.Add("@ma_khu_vuc", maKhuVuc);
                await conn.OpenAsync();
                await conn.ExecuteAsync("sp_GoHangKhoiViTri", p, commandType: CommandType.StoredProcedure);
                TempData["ThongBao"] = "Đã xóa sản phẩm ra khỏi khu.";
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        // Xóa sản phẩm RA KHỎI KỆ (chỉ gỡ vị trí xếp, không xóa sản phẩm khỏi hệ thống,
        // không đổi tổng tồn trên SKU vì hàng vẫn còn trong kho, chỉ chưa xếp kệ)
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaHangKhoiKe(int maKeHang, int maSku)
        {
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                var p = new DynamicParameters();
                p.Add("@ma_sku", maSku);
                p.Add("@loai_vi_tri", "KE");
                p.Add("@ma_ke_hang", maKeHang);
                await conn.OpenAsync();
                await conn.ExecuteAsync("sp_GoHangKhoiViTri", p, commandType: CommandType.StoredProcedure);
                TempData["ThongBao"] = "Đã xóa sản phẩm ra khỏi kệ hàng.";
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        // Chuyển hàng sang vị trí khác: hỗ trợ cả 4 hướng khu→khu, khu→kệ, kệ→kệ, kệ→khu.
        // Đích chọn theo 2 cột: Khu hàng (bắt buộc) và Kệ hàng (tuỳ chọn, chỉ gồm kệ của khu đó).
        // Chọn khu mà không chọn kệ thì hàng về khu (chưa xếp kệ).
        // Chuyển một phần hoặc toàn bộ số lượng; chỉ đổi vị trí xếp, không đổi tổng tồn SKU.
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> ChuyenHang(int maSku, string? nguon, int? maKhuNguon, int? maKeNguon,
            int? maKhuDich, int? maKeDich, int soLuong)
        {
            var laKhuNguon = string.Equals(nguon, "khu", StringComparison.OrdinalIgnoreCase);
            var laKeNguon = string.Equals(nguon, "ke", StringComparison.OrdinalIgnoreCase);

            if (!(laKhuNguon || laKeNguon))
            {
                TempData["Loi"] = "Vị trí nguồn không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }
            if (soLuong <= 0)
            {
                TempData["Loi"] = "Số lượng chuyển phải lớn hơn 0.";
                return RedirectToAction(nameof(Index));
            }
            if ((laKhuNguon && maKhuNguon == null) || (laKeNguon && maKeNguon == null) || maKhuDich == null)
            {
                TempData["Loi"] = "Vui lòng chọn khu hàng cần chuyển đến.";
                return RedirectToAction(nameof(Index));
            }

            // Khu đích phải tồn tại; nếu có chọn kệ thì kệ đó phải thuộc đúng khu đích.
            var khuDich = await _context.KhuVucKhos.FirstOrDefaultAsync(k => k.MaKhuVuc == maKhuDich);
            if (khuDich == null)
            {
                TempData["Loi"] = "Khu hàng đích không tồn tại.";
                return RedirectToAction(nameof(Index));
            }

            var laKeDich = maKeDich.HasValue;
            if (laKeDich)
            {
                var keDich = await _context.KeHangs.FirstOrDefaultAsync(k => k.MaKeHang == maKeDich);
                if (keDich == null || keDich.MaKhuVuc != maKhuDich)
                {
                    TempData["Loi"] = "Kệ hàng đích không thuộc khu hàng đã chọn.";
                    return RedirectToAction(nameof(Index));
                }
            }

            // Không cho chuyển vào đúng vị trí đang đứng.
            if (laKhuNguon && !laKeDich && maKhuNguon == maKhuDich)
            {
                TempData["Loi"] = "Khu hàng đích phải khác khu hàng hiện tại.";
                return RedirectToAction(nameof(Index));
            }
            if (laKeNguon && laKeDich && maKeNguon == maKeDich)
            {
                TempData["Loi"] = "Kệ hàng đích phải khác kệ hàng hiện tại.";
                return RedirectToAction(nameof(Index));
            }

            // Kiểm tra nguồn (chỉ đọc) để báo lỗi thân thiện; SP kiểm tra lại nguyên tử.
            int soLuongNguon;
            if (laKhuNguon)
            {
                var nguonKhu = await _context.TonKhoKhus.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.MaSku == maSku && t.MaKhuVuc == maKhuNguon!.Value);
                if (nguonKhu == null)
                {
                    TempData["Loi"] = "Sản phẩm không còn nằm trong khu hàng này.";
                    return RedirectToAction(nameof(Index));
                }
                soLuongNguon = nguonKhu.SoLuong;
            }
            else
            {
                var nguonKe = await _context.TonKhoKeHangs.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.MaSku == maSku && t.MaKeHang == maKeNguon!.Value);
                if (nguonKe == null)
                {
                    TempData["Loi"] = "Sản phẩm không còn nằm trên kệ hàng này.";
                    return RedirectToAction(nameof(Index));
                }
                soLuongNguon = nguonKe.SoLuong;
            }
            if (soLuong > soLuongNguon)
            {
                TempData["Loi"] = $"Số lượng chuyển vượt quá số lượng đang có ở vị trí hiện tại ({soLuongNguon}).";
                return RedirectToAction(nameof(Index));
            }

            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
            var moTaDich = laKeDich
                ? $"kệ hàng ({khuDich.TenKhuVuc})"
                : $"khu hàng {khuDich.TenKhuVuc}";
            try
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                var conn = _context.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open) await conn.OpenAsync();
                var p = new DynamicParameters();
                p.Add("@ma_sku", maSku);
                p.Add("@loai_nguon", laKeNguon ? "KE" : "KHU");
                p.Add("@ma_khu_nguon", laKhuNguon ? maKhuNguon : null);
                p.Add("@ma_ke_nguon", laKeNguon ? maKeNguon : null);
                p.Add("@ma_khu_dich", maKhuDich);
                p.Add("@ma_ke_dich", laKeDich ? maKeDich : null);
                p.Add("@so_luong", soLuong);
                p.Add("@ma_nguoi_thuc_hien", maNguoi);
                await conn.ExecuteAsync("sp_ChuyenHangKho", p,
                    transaction: tx.GetDbTransaction(), commandType: CommandType.StoredProcedure);
                await tx.CommitAsync();
                TempData["ThongBao"] = $"Đã chuyển {soLuong} sản phẩm sang {moTaDich} mới.";
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            catch (DbUpdateException)
            {
                TempData["Loi"] = "Không thể chuyển hàng lúc này. Vui lòng thử lại.";
            }
            return RedirectToAction(nameof(Index));
        }

        // Xóa kệ: chỉ xóa được kệ trống (còn hàng thì từ chối để khỏi mất vị trí tồn).
        // Kệ còn dòng phân bổ xuất kho của đơn đang xử lý thì chặn — chỉ trigger
        // đơn hàng mới được xóa 2 bảng phân bổ đó.
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaKe(int maKeHang)
        {
            var ke = await _context.KeHangs
                .Include(k => k.TonKhoKeHangs)
                .FirstOrDefaultAsync(k => k.MaKeHang == maKeHang);
            if (ke == null) return NotFound();
            if (ke.TonKhoKeHangs.Any())
            {
                TempData["Loi"] = $"Không thể xóa {ke.TenKeHang} vì kệ còn hàng. Hãy chuyển hết hàng đi trước.";
                return RedirectToAction(nameof(Index));
            }
            if (await _context.PhanBoXuatKhoTheoKes.AnyAsync(p => p.MaKeHang == maKeHang))
            {
                TempData["Loi"] = $"Không thể xóa {ke.TenKeHang} vì đang có đơn xuất kho tham chiếu. Hãy xử lý/hủy đơn trước.";
                return RedirectToAction(nameof(Index));
            }
            if (await _context.ChiTietPhieuNhapKhos.AnyAsync(c => c.MaKeHang == maKeHang
                    && (c.MaPhieuNhapNavigation.TrangThai == "PENDING" || c.MaPhieuNhapNavigation.TrangThai == "RECEIVING")))
            {
                TempData["Loi"] = $"Không thể xóa {ke.TenKeHang} vì đang có phiếu nhập chờ xếp hàng vào kệ này. Hãy hoàn tất hoặc hủy phiếu trước.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                // DB không còn khóa ngoại: gỡ tham chiếu kệ khỏi nhật ký tồn kho
                // (trước đây FK ON DELETE SET NULL làm việc này tự động).
                var nhatKy = await _context.NhatKyTonKhos
                    .Where(n => n.MaKeHang == maKeHang)
                    .ToListAsync();
                foreach (var nk in nhatKy)
                    nk.MaKeHang = null;

                _context.KeHangs.Remove(ke);
                await _context.SaveChangesAsync();
                TempData["ThongBao"] = $"Đã xóa {ke.TenKeHang}.";
            }
            catch (DbUpdateException)
            {
                TempData["Loi"] = $"Không thể xóa {ke.TenKeHang} vì kệ đang được dữ liệu khác tham chiếu.";
            }
            return RedirectToAction(nameof(Index));
        }

        // Xóa khu: cho phép khi khu không còn hàng xếp trực tiếp và mọi kệ con đều trống.
        // Kệ trống trong khu sẽ được xóa kèm; khu/kệ còn phân bổ xuất kho của đơn
        // đang xử lý thì chặn (chỉ trigger đơn hàng được xóa các dòng đó).
        [HttpPost, Authorize(Policy = "SuaKhuHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaKhu(int maKhuVuc)
        {
            var khu = await _context.KhuVucKhos
                .Include(k => k.KeHangs)
                    .ThenInclude(ke => ke.TonKhoKeHangs)
                .Include(k => k.TonKhoKhus)
                .FirstOrDefaultAsync(k => k.MaKhuVuc == maKhuVuc);
            if (khu == null) return NotFound();

            if (khu.TonKhoKhus.Any())
            {
                TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì còn {khu.TonKhoKhus.Count} mặt hàng xếp trực tiếp. Hãy chuyển hết hàng đi trước.";
                return RedirectToAction(nameof(Index));
            }
            var keConHang = khu.KeHangs.Where(ke => ke.TonKhoKeHangs.Any()).ToList();
            if (keConHang.Count > 0)
            {
                TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì {string.Join(", ", keConHang.Select(k => k.TenKeHang))} còn hàng. Hãy chuyển hết hàng đi trước.";
                return RedirectToAction(nameof(Index));
            }

            // Chỉ trigger đơn hàng được xóa dòng phân bổ (kệ và khu); còn phân bổ
            // của đơn đang xử lý thì chặn để không mất vị trí xuất kho.
            var maKesKhu = khu.KeHangs.Select(k => k.MaKeHang).ToList();
            if (maKesKhu.Count > 0
                && await _context.PhanBoXuatKhoTheoKes.AnyAsync(p => maKesKhu.Contains(p.MaKeHang)))
            {
                TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì có kệ đang được đơn xuất kho tham chiếu. Hãy xử lý/hủy đơn trước.";
                return RedirectToAction(nameof(Index));
            }
            using (var connKt = _factory.CreateConnection())
            {
                var soPhanBoKhu = await connKt.ExecuteScalarAsync<int>(
                    "SELECT COUNT(1) FROM phan_bo_xuat_kho_theo_khu WHERE ma_khu_vuc = @ma",
                    new { ma = maKhuVuc });
                if (soPhanBoKhu > 0)
                {
                    TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì đang có đơn xuất kho tham chiếu. Hãy xử lý/hủy đơn trước.";
                    return RedirectToAction(nameof(Index));
                }
            }
            if (await _context.ChiTietPhieuNhapKhos.AnyAsync(c =>
                    (c.MaKhuVuc == maKhuVuc || (c.MaKeHang != null && maKesKhu.Contains(c.MaKeHang.Value)))
                    && (c.MaPhieuNhapNavigation.TrangThai == "PENDING" || c.MaPhieuNhapNavigation.TrangThai == "RECEIVING")))
            {
                TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì đang có phiếu nhập chờ xếp hàng vào khu/kệ này. Hãy hoàn tất hoặc hủy phiếu trước.";
                return RedirectToAction(nameof(Index));
            }

            var soKeXoa = khu.KeHangs.Count;
            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // DB không còn khóa ngoại: gỡ tham chiếu kệ khỏi nhật ký tồn kho
                // rồi xóa tường minh các kệ trống trước khi xóa khu.
                if (maKesKhu.Count > 0)
                {
                    var nhatKy = await _context.NhatKyTonKhos
                        .Where(n => n.MaKeHang != null && maKesKhu.Contains(n.MaKeHang.Value))
                        .ToListAsync();
                    foreach (var nk in nhatKy)
                        nk.MaKeHang = null;
                }

                _context.KeHangs.RemoveRange(khu.KeHangs);
                _context.KhuVucKhos.Remove(khu);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                TempData["ThongBao"] = soKeXoa > 0
                    ? $"Đã xóa {khu.TenKhuVuc} cùng {soKeXoa} kệ trống."
                    : $"Đã xóa {khu.TenKhuVuc}.";
            }
            catch (DbUpdateException)
            {
                await tx.RollbackAsync();
                TempData["Loi"] = $"Không thể xóa {khu.TenKhuVuc} vì khu đang được dữ liệu khác tham chiếu.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
