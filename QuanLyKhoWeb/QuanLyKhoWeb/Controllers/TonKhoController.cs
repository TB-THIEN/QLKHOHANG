using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Models.Entities;
using QuanLyKhoWeb.Services;
using QuanLyKhoWeb.Services.Interfaces;
using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Security.Claims;
using System.Globalization;

namespace QuanLyKhoWeb.Controllers
{
    [Authorize(Policy = "XemTonKho")]
    public class TonKhoController : Controller
    {
        private readonly DoAnQlkContext _context;
        private readonly IDbConnectionFactory _factory;
        public TonKhoController(DoAnQlkContext context, IDbConnectionFactory factory)
        {
            _context = context;
            _factory = factory;
        }

        // Quản lí kho (tách khỏi Báo cáo): danh sách tồn + bộ lọc
        public async Task<IActionResult> Index(string? search, string loc = "TATCA", int trang = 1)
        {
            ViewData["SearchValue"] = search;
            ViewBag.Loc = loc;
            var q = _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation)
                .Include(s => s.TonKhoKeHangs).ThenInclude(t => t.MaKeHangNavigation).ThenInclude(k => k.MaKhuVucNavigation)
                .Include(s => s.TonKhoKhus).ThenInclude(t => t.MaKhuVucNavigation)
                .AsQueryable();

            // Tìm theo SKU, tên hàng, và cả khu/kệ đang chứa hàng đó.
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(s => s.MaCodeSku.Contains(search)
                    || s.MaMauSanPhamNavigation.TenSanPham.Contains(search)
                    || s.TonKhoKeHangs.Any(t => t.MaKeHangNavigation.TenKeHang.Contains(search)
                        || t.MaKeHangNavigation.MaKhuVucNavigation.TenKhuVuc.Contains(search))
                    || s.TonKhoKhus.Any(t => t.MaKhuVucNavigation.TenKhuVuc.Contains(search)));

            q = loc switch
            {
                "SAPHET" => q.Where(s => s.SoLuong > 0 && s.SoLuong <= 5),
                "HETHANG" => q.Where(s => s.SoLuong == 0),
                "CONHANG" => q.Where(s => s.SoLuong > 0),
                _ => q
            };

            const int pageSize = 60;
            var total = await q.CountAsync();
            if (trang < 1) trang = 1;
            var totalPage = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            if (trang > totalPage) trang = totalPage;
            ViewBag.Trang = trang;
            ViewBag.TotalPage = totalPage;
            ViewBag.Total = total;

            var list = await q.OrderBy(s => s.SoLuong)
                .Skip((trang - 1) * pageSize).Take(pageSize).ToListAsync();

            ViewBag.TongNhap = await TongNhapAsync(list);
            return View(list);
        }

        // Danh sách và Excel chỉ tính phiếu đã hoàn tất.
        private async Task<Dictionary<int, int>> TongNhapAsync(IEnumerable<SanPhamSku> list)
        {
            var ids = list.Select(s => s.MaSku).ToList();
            return ids.Count == 0
                ? new Dictionary<int, int>()
                : await _context.ChiTietPhieuNhapKhos
                    .Where(c => ids.Contains(c.MaSku)
                        && c.MaPhieuNhapNavigation.TrangThai == "COMPLETED")
                    .GroupBy(c => c.MaSku)
                    .Select(g => new { MaSku = g.Key, Tong = g.Sum(x => x.SoLuongThucNhan) })
                    .ToDictionaryAsync(x => x.MaSku, x => x.Tong);
        }

        // Xem trước khi quét: trả tên + hình (chưa +tồn)
        public async Task<IActionResult> XemTruoc(string maCode)
        {
            var s = await _context.SanPhamSkus
                .Include(x => x.MaMauSanPhamNavigation)
                .FirstOrDefaultAsync(x => x.MaCodeSku == maCode);
            if (s == null) return Json(new { timThay = false });
            return Json(new
            {
                timThay = true,
                maCodeSku = s.MaCodeSku,
                ten = s.MaMauSanPhamNavigation.TenSanPham,
                hinh = s.MaMauSanPhamNavigation.DuongDanHinhAnh,
                tonHienTai = s.SoLuong
            });
        }

        // Bấm Thêm -> +1 tồn (đã có thì +1), Hủy -> không làm gì. Log QUET_MA.
        // Chỉ Quản lý + NV kho được quét +tồn (NV bán hàng và NV giao hàng chỉ xem).
        [HttpPost, Authorize(Policy = "DuocNhapKho"), ValidateAntiForgeryToken]
        public async Task<IActionResult> QuetMa(string maCodeSku)
        {
            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                var p = new DynamicParameters();
                p.Add("@ma_code_sku", maCodeSku);
                p.Add("@ma_nguoi_thuc_hien", maNguoi);
                await conn.OpenAsync();
                var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    "sp_QuetSkuNhapKho", p, commandType: CommandType.StoredProcedure);
                int tonSau = row?.ton_kho_sau_khi_them ?? 0;
                return Json(new { thanhCong = true, tonSau });
            }
            catch (SqlException ex)
            {
                return Json(new { thanhCong = false, thongBao = ex.Message });
            }
        }

        // Xuất báo cáo tồn kho ra Excel (.xlsx) theo bộ lọc hiện tại.
        // Cấu trúc: khối tổng quan (KPI) -> bảng chi tiết có cột trạng thái tồn
        // -> dòng tổng cộng -> tổng hợp theo trạng thái -> ô chữ ký.
        [Authorize(Policy = "XuatBaoCaoTonKho")]
        public async Task<IActionResult> XuatExcel(string loc = "TATCA")
        {
            var (list, nhanLoc) = await LayTonKhoAsync(loc);
            var tongNhap = await TongNhapAsync(list);
            var vi = ExcelReportBuilder.Vi;

            var b = new ExcelReportBuilder(
                new double[] { 5, 19, 27, 15, 13, 13, 12, 11, 11, 10, 30 },
                "cái")
            {
                TenSheet = "TonKho_" + DateTime.Today.ToString("yyyyMMdd")
            };

            var tongMatHang = list.Count;
            var tongTon = list.Sum(x => x.SoLuong);
            var tongGiaTri = list.Sum(x => x.GiaTien * x.SoLuong);
            var soHetHang = list.Count(x => x.SoLuong == 0);
            var soSapHet = list.Count(x => x.SoLuong > 0 && x.SoLuong <= 5);
            var soConHang = list.Count(x => x.SoLuong > 5);
            var soChuaXepKe = list.Count(x => !x.TonKhoKeHangs.Any());

            b.TieuDeHanhChinh(
                "BÁO CÁO TỒN KHO",
                ("Phạm vi lọc", nhanLoc),
                ("Thời điểm chốt", DateTime.Now.ToString("HH:mm 'ngày' dd/MM/yyyy", vi)),
                ("Đơn vị đo", "Cái / sản phẩm"));

            // ---- Khối tổng quan ----
            b.AddRow(new() { [0] = ("TỔNG QUAN TỒN KHO", OStyle.BoldLeft) });
            b.Empty();
            b.AddRow(new()
            {
                [0] = ("Số mặt hàng", OStyle.BoldLeft), [1] = (tongMatHang, OStyle.Integer),
                [3] = ("Tổng số lượng tồn", OStyle.BoldLeft), [4] = (tongTon, OStyle.Integer),
                [6] = ("Giá trị tồn kho", OStyle.BoldLeft), [7] = ((double)tongGiaTri, OStyle.Money)
            });
            b.AddRow(new()
            {
                [0] = ("Còn hàng (> 5)", OStyle.BoldLeft), [1] = (soConHang, OStyle.Integer),
                [3] = ("Sắp hết (1 - 5)", OStyle.BoldLeft), [4] = (soSapHet, OStyle.Integer),
                [6] = ("Hết hàng (= 0)", OStyle.BoldLeft), [7] = (soHetHang, OStyle.Integer)
            });
            b.AddRow(new()
            {
                [0] = ("Chưa xếp kệ", OStyle.BoldLeft), [1] = (soChuaXepKe, OStyle.Integer)
            });
            b.Empty(2);

            // ---- Bảng chi tiết ----
            b.AddRow(new() { [0] = ("CHI TIẾT TỒN THEO SẢN PHẨM", OStyle.BoldLeft) });
            b.Empty();
            b.Header(new[]
            {
                "STT", "Mã SKU", "Tên sản phẩm", "Danh mục", "Nhãn hiệu",
                "Giá tiền", "Giá trị tồn", "Tồn kho", "Đã nhập", "Trạng thái", "Vị trí kệ"
            });

            int stt = 1;
            foreach (var s in list)
            {
                var vitri = s.TonKhoKeHangs.Any()
                    ? string.Join("; ", s.TonKhoKeHangs.Select(t =>
                        $"{t.MaKeHangNavigation?.MaKhuVucNavigation?.TenKhuVuc} / {t.MaKeHangNavigation?.TenKeHang}"))
                    : "Chưa xếp kệ";

                var trangThai = s.SoLuong == 0 ? "Hết hàng" : s.SoLuong <= 5 ? "Sắp hết" : "Còn hàng";

                b.AddRow(new()
                {
                    [0] = (stt++, OStyle.Integer),
                    [1] = (s.MaCodeSku, OStyle.TextCenter),
                    [2] = (s.MaMauSanPhamNavigation?.TenSanPham ?? "—", OStyle.TextLeft),
                    [3] = (s.MaMauSanPhamNavigation?.MaDanhMucNavigation?.TenDanhMuc ?? "—", OStyle.TextLeft),
                    [4] = (s.MaMauSanPhamNavigation?.NhanHieu ?? "—", OStyle.TextLeft),
                    [5] = ((double)s.GiaTien, OStyle.Money),
                    [6] = ((double)(s.GiaTien * s.SoLuong), OStyle.Money),
                    [7] = (s.SoLuong, OStyle.IntegerBold),
                    [8] = (tongNhap.GetValueOrDefault(s.MaSku), OStyle.Integer),
                    [9] = (trangThai, OStyle.TextCenter),
                    [10] = (vitri, OStyle.TextLeft)
                });
            }

            if (list.Count == 0)
            {
                b.AddRow(new() { [0] = ("Không có sản phẩm nào khớp bộ lọc hiện tại.", OStyle.TextCenter) });
            }
            else
            {
                b.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [1] = ($"{tongMatHang} mặt hàng", OStyle.TotalCenter),
                    [2] = ("", OStyle.TotalLeft),
                    [3] = ("", OStyle.TotalLeft),
                    [4] = ("", OStyle.TotalLeft),
                    [5] = ("", OStyle.TotalNumber),
                    [6] = (tongGiaTri.ToString("N0", vi), OStyle.TotalNumber),
                    [7] = (tongTon.ToString("N0", vi), OStyle.TotalNumber),
                    [8] = (tongNhap.Values.Sum(v => (long)v), OStyle.TotalNumber),
                    [9] = ("", OStyle.TotalCenter),
                    [10] = ("", OStyle.TotalLeft)
                });

                // ---- Tổng hợp theo trạng thái tồn ----
                b.Empty(2);
                b.AddRow(new() { [0] = ("TỔNG HỢP THEO TRẠNG THÁI", OStyle.BoldLeft) });
                b.Empty();
                b.Header(new[] { "Trạng thái", "Số SKU", "Số lượng tồn", "Giá trị tồn" });

                foreach (var nhom in new[]
                {
                    ("Còn hàng (> 5)", list.Where(x => x.SoLuong > 5)),
                    ("Sắp hết (1 - 5)", list.Where(x => x.SoLuong > 0 && x.SoLuong <= 5)),
                    ("Hết hàng (= 0)", list.Where(x => x.SoLuong == 0))
                })
                {
                    var ds = nhom.Item2.ToList();
                    b.AddRow(new()
                    {
                        [0] = (nhom.Item1, OStyle.TextLeft),
                        [1] = (ds.Count.ToString("N0", vi), OStyle.TextCenter),
                        [2] = (ds.Sum(x => x.SoLuong).ToString("N0", vi), OStyle.TextCenter),
                        [3] = (ds.Sum(x => x.GiaTien * x.SoLuong).ToString("N0", vi), OStyle.Number)
                    });
                }
            }

            b.GhiChuNguon("Số liệu tồn kho trong cơ sở dữ liệu nội bộ, chốt tại thời điểm xuất file.");
            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "THỦ KHO");
            return File(b.Build(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"BaoCaoTonKho_{DateTime.Today:yyyyMMdd}_{loc}.xlsx");
        }

        private async Task<(List<SanPhamSku> list, string nhanLoc)> LayTonKhoAsync(string loc)
        {
            var q = _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation).ThenInclude(m => m.MaDanhMucNavigation)
                .Include(s => s.TonKhoKeHangs).ThenInclude(t => t.MaKeHangNavigation).ThenInclude(k => k.MaKhuVucNavigation)
                .AsQueryable();

            string nhan = loc switch
            {
                "SAPHET" => "Sắp hết (1–5)",
                "HETHANG" => "Hết hàng (= 0)",
                "CONHANG" => "Còn hàng (> 0)",
                _ => "Tất cả sản phẩm"
            };

            q = loc switch
            {
                "SAPHET" => q.Where(s => s.SoLuong > 0 && s.SoLuong <= 5),
                "HETHANG" => q.Where(s => s.SoLuong == 0),
                "CONHANG" => q.Where(s => s.SoLuong > 0),
                _ => q
            };

            var list = await q.OrderBy(s => s.MaCodeSku).Take(1000).ToListAsync();
            return (list, nhan);
        }

        // Xuất danh sách phiếu nhập ra Excel (.xlsx), có thể kèm chi tiết từng dòng hàng
        [Authorize(Policy = "XuatBaoCaoTonKho")]
        public async Task<IActionResult> XuatExcelPhieuNhap(string? search, int? id = null)
        {
            var vi = ExcelReportBuilder.Vi;

            if (id is int maPhieu)
            {
                var p = await _context.PhieuNhapKhos
                    .Include(x => x.MaNhaCungCapNavigation)
                    .Include(x => x.NguoiTaoNavigation)
                    .Include(x => x.ChiTietPhieuNhapKhos).ThenInclude(c => c.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                    .FirstOrDefaultAsync(x => x.MaPhieuNhap == maPhieu);
                if (p == null) return NotFound();

                var b = new ExcelReportBuilder(new[] { 8.0, 27, 34, 16, 16, 18 }, "VNĐ")
                {
                    TenSheet = p.MaCodePhieuNhap.Replace("-", "_")
                };
                b.TieuDeHanhChinh(
                    $"PHIẾU NHẬP KHO {p.MaCodePhieuNhap}",
                    ("Nhà cung cấp", p.MaNhaCungCapNavigation?.TenNhaCungCap ?? "—"),
                    ("Người tạo", p.NguoiTaoNavigation?.HoTen ?? "—"),
                    ("Ngày nhập", p.NgayNhap?.ToString("HH:mm 'ngày' dd/MM/yyyy", vi) ?? "—"),
                    ("Trạng thái", TrangThaiPhieu(p.TrangThai)));

                b.Header(new[] { "STT", "Mã SKU", "Tên sản phẩm", "Số lượng nhận", "Đơn giá nhập", "Thành tiền" });

                int stt = 1;
                decimal tongTien = 0;
                foreach (var c in p.ChiTietPhieuNhapKhos)
                {
                    var thanhTien = c.ThanhTien ?? (c.DonGiaNhap ?? 0) * c.SoLuongThucNhan;
                    tongTien += thanhTien;
                    b.AddRow(new()
                    {
                        [0] = (stt++, OStyle.Integer),
                        [1] = (c.MaSkuNavigation?.MaCodeSku ?? "—", OStyle.TextCenter),
                        [2] = (c.MaSkuNavigation?.MaMauSanPhamNavigation?.TenSanPham ?? "—", OStyle.TextLeft),
                        [3] = (c.SoLuongThucNhan, OStyle.NumberBold),
                        [4] = (c.DonGiaNhap ?? 0, OStyle.Number),
                        [5] = (thanhTien, OStyle.Number)
                    });
                }

                b.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [1] = ($"{p.ChiTietPhieuNhapKhos.Count} dòng", OStyle.TotalCenter),
                    [2] = ("", OStyle.TotalLeft),
                    [3] = (p.ChiTietPhieuNhapKhos.Sum(c => c.SoLuongThucNhan), OStyle.TotalNumber),
                    [4] = ("", OStyle.TotalNumber),
                    [5] = (p.TongTienHang ?? tongTien, OStyle.TotalNumber)
                });

                b.ChuKy(benPhai: "THỦ KHO");
                return File(b.Build(),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"PhieuNhap_{p.MaCodePhieuNhap}.xlsx");
            }

            var q = _context.PhieuNhapKhos
                .Include(x => x.MaNhaCungCapNavigation)
                .Include(x => x.NguoiTaoNavigation)
                .Include(x => x.ChiTietPhieuNhapKhos)
                .AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(x => x.MaCodePhieuNhap.Contains(search)
                    || (x.MaNhaCungCapNavigation != null && x.MaNhaCungCapNavigation.TenNhaCungCap.Contains(search)));
            var ds = await q.OrderByDescending(x => x.MaPhieuNhap).Take(1000).ToListAsync();

            var w = new ExcelReportBuilder(new[] { 5.0, 18, 26, 18, 15, 9, 9, 14, 12 }, "VNĐ")
            {
                TenSheet = "PhieuNhap_" + DateTime.Today.ToString("yyyyMMdd")
            };
            w.TieuDeHanhChinh(
                "DANH SÁCH PHIẾU NHẬP KHO",
                ("Phạm vi", string.IsNullOrWhiteSpace(search) ? "Toàn bộ phiếu nhập" : $"Từ khóa \"{search}\""),
                ("Số phiếu", ds.Count.ToString("N0", vi)),
                ("Tổng giá trị nhập", ds.Sum(x => x.TongTienHang ?? 0).ToString("N0", vi) + " đ"),
                ("Đơn vị tính", "VNĐ"));

            w.Header(new[] { "STT", "Mã phiếu", "Nhà cung cấp", "Người tạo", "Ngày nhập", "Số dòng", "Số lượng", "Tổng tiền", "Trạng thái" });

            int i2 = 1;
            foreach (var p in ds)
            {
                w.AddRow(new()
                {
                    [0] = (i2++.ToString(), OStyle.TextCenter),
                    [1] = (p.MaCodePhieuNhap, OStyle.TextCenter),
                    [2] = (p.MaNhaCungCapNavigation?.TenNhaCungCap ?? "—", OStyle.TextLeft),
                    [3] = (p.NguoiTaoNavigation?.HoTen ?? "—", OStyle.TextLeft),
                    [4] = (p.NgayNhap?.ToString("dd/MM/yyyy HH:mm", vi) ?? "—", OStyle.TextCenter),
                    [5] = (p.ChiTietPhieuNhapKhos.Count.ToString(), OStyle.TextCenter),
                    [6] = (p.ChiTietPhieuNhapKhos.Sum(c => c.SoLuongThucNhan).ToString("N0", vi), OStyle.TextCenter),
                    [7] = ((p.TongTienHang ?? 0).ToString("N0", vi), OStyle.NumberBold),
                    [8] = (TrangThaiPhieu(p.TrangThai), OStyle.TextCenter)
                });
            }

            if (ds.Count == 0)
            {
                w.AddRow(new() { [0] = ("Không có phiếu nhập nào khớp bộ lọc hiện tại.", OStyle.TextCenter) });
            }
            else
            {
                w.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [1] = ($"{ds.Count} phiếu", OStyle.TotalCenter),
                    [2] = ("", OStyle.TotalLeft),
                    [3] = ("", OStyle.TotalLeft),
                    [4] = ("", OStyle.TotalCenter),
                    [5] = (ds.Sum(x => x.ChiTietPhieuNhapKhos.Count).ToString("N0", vi), OStyle.TotalCenter),
                    [6] = (ds.Sum(x => x.ChiTietPhieuNhapKhos.Sum(c => c.SoLuongThucNhan)).ToString("N0", vi), OStyle.TotalNumber),
                    [7] = (ds.Sum(x => x.TongTienHang ?? 0).ToString("N0", vi), OStyle.TotalNumber),
                    [8] = ("", OStyle.TotalCenter)
                });
            }

            w.ChuKy(benPhai: "THỦ KHO");
            return File(w.Build(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"DanhSachPhieuNhap_{DateTime.Today:yyyyMMdd}.xlsx");
        }

        private static string TrangThaiPhieu(string? trangThai) => trangThai switch
        {
            "COMPLETED" => "Hoàn tất",
            "CANCELLED" => "Đã hủy",
            "RECEIVING" => "Đang nhận",
            _ => "Nháp"
        };

        // ================= PHẦN PHIẾU NHẬP (gộp chung mục Tồn kho & Nhập kho) =================

        // Danh sách phiếu nhập
        public async Task<IActionResult> PhieuNhap(string? search, int trang = 1)
        {
            ViewData["SearchValue"] = search;
            var q = _context.PhieuNhapKhos
                .Include(p => p.MaNhaCungCapNavigation)
                .Include(p => p.NguoiTaoNavigation)
                .Include(p => p.ChiTietPhieuNhapKhos)
                .AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(p => p.MaCodePhieuNhap.Contains(search)
                    || (p.MaNhaCungCapNavigation != null && p.MaNhaCungCapNavigation.TenNhaCungCap.Contains(search))
                    || (p.NguoiTaoNavigation != null && p.NguoiTaoNavigation.HoTen.Contains(search))
                    || (p.GhiChu != null && p.GhiChu.Contains(search)));

            const int pageSize = 30;
            var total = await q.CountAsync();
            if (trang < 1) trang = 1;
            var totalPage = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            if (trang > totalPage) trang = totalPage;
            ViewBag.Trang = trang;
            ViewBag.TotalPage = totalPage;
            ViewBag.Total = total;

            var list = await q.OrderByDescending(p => p.MaPhieuNhap)
                .Skip((trang - 1) * pageSize).Take(pageSize).ToListAsync();
            return View(list);
        }

        public async Task<IActionResult> ChiTietPhieu(int id)
        {
            var p = await _context.PhieuNhapKhos
                .Include(x => x.MaNhaCungCapNavigation)
                .Include(x => x.NguoiTaoNavigation)
                .Include(x => x.ChiTietPhieuNhapKhos).ThenInclude(c => c.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                .FirstOrDefaultAsync(x => x.MaPhieuNhap == id);
            if (p == null) return NotFound();
            ViewBag.TenKhuVuc = await _context.KhuVucKhos.ToDictionaryAsync(k => k.MaKhuVuc, k => k.TenKhuVuc);
            ViewBag.TenKeHang = await _context.KeHangs.ToDictionaryAsync(k => k.MaKeHang, k => k.TenKeHang);
            return View(p);
        }

        private async Task NapKhuKeAsync()
        {
            ViewBag.Khus = await _context.KhuVucKhos.OrderBy(k => k.TenKhuVuc).ToListAsync();
            ViewBag.Kes = await _context.KeHangs.OrderBy(k => k.TenKeHang).ToListAsync();
        }

        [HttpGet, Authorize(Policy = "DuocNhapKho")]
        public async Task<IActionResult> TaoPhieu()
        {
            ViewBag.Nccs = await _context.NhaCungCaps
                .Where(n => n.TrangThaiHoatDong == true)
                .OrderBy(n => n.TenNhaCungCap).ToListAsync();
            await NapKhuKeAsync();
            return View();
        }

        // Tìm SKU để thêm vào phiếu (kèm tồn hiện tại).
        // Không nhập gì -> trả tối đa 60 món để lướt chọn; có từ khóa -> 10 gợi ý khớp nhất
        [Authorize(Policy = "DuocNhapKho")]
        public async Task<IActionResult> TimSku(string term)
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
                    ton = s.SoLuong,
                    // Giá vốn là đơn giá nhập cố định của SKU; giá bán ra được sửa trong phiếu.
                    giaVon = s.GiaVon,
                    giaTien = s.GiaTien
                }).ToListAsync();
            return Json(list);
        }

        [HttpPost, Authorize(Policy = "DuocNhapKho"), ValidateAntiForgeryToken]
        public async Task<IActionResult> TaoPhieu(int? maNhaCungCap, string? ghiChu,
            List<int> MaSkus, List<int> SoLuongThucNhans, List<string>? GiaBans,
            List<string>? MaKhuVucs, List<string>? MaKeHangs, bool luuNhap = false)
        {
            ViewBag.Nccs = await _context.NhaCungCaps
                .Where(n => n.TrangThaiHoatDong == true)
                .OrderBy(n => n.TenNhaCungCap).ToListAsync();
            await NapKhuKeAsync();

            if (maNhaCungCap == null || !await _context.NhaCungCaps
                    .AnyAsync(n => n.MaNhaCungCap == maNhaCungCap && n.TrangThaiHoatDong == true))
            {
                ModelState.AddModelError(string.Empty, "Vui lòng chọn nhà cung cấp.");
                return View();
            }
            if (MaSkus == null || !MaSkus.Any())
            {
                ModelState.AddModelError(string.Empty, "Vui lòng thêm ít nhất 1 sản phẩm vào phiếu.");
                return View();
            }
            // Ô số lượng nhập chữ/số thập phân sai chỗ -> báo tiếng Việt
            // thay vì lặng lẽ lấy số mặc định.
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, "SoLuongThucNhans",
                "Số lượng nhận phải là số nguyên lớn hơn 0.",
                "SoLuongThucNhans", "MaSkus");
            if (SoLuongThucNhans == null || SoLuongThucNhans.Count != MaSkus.Count || SoLuongThucNhans.Any(sl => sl <= 0))
                ModelState.AddModelError("SoLuongThucNhans", "Mỗi dòng hàng cần số lượng nhận lớn hơn 0.");
            if (MaSkus.Distinct().Count() != MaSkus.Count || (GiaBans?.Count > 0 && GiaBans.Count != MaSkus.Count))
                ModelState.AddModelError(string.Empty, "Có mã SKU trùng hoặc thiếu giá bán. Vui lòng kiểm tra các dòng hàng.");

            // Vị trí xếp hàng (khu/kệ) theo từng dòng: không bắt buộc.
            // Mỗi phần tử tương ứng 1 dòng hàng; "0" hoặc rỗng nghĩa là không xếp.
            var khuChon = new List<int?>();
            var keChon = new List<int?>();
            var coGuiKhu = MaKhuVucs != null && MaKhuVucs.Count > 0;
            var coGuiKe = MaKeHangs != null && MaKeHangs.Count > 0;
            if (!coGuiKhu && !coGuiKe)
            {
                for (int i = 0; i < MaSkus.Count; i++) { khuChon.Add(null); keChon.Add(null); }
            }
            else if (!coGuiKhu || !coGuiKe
                     || MaKhuVucs!.Count != MaSkus.Count || MaKeHangs!.Count != MaSkus.Count)
            {
                ModelState.AddModelError(string.Empty, "Thông tin khu/kệ không khớp với danh sách sản phẩm. Vui lòng thử lại.");
            }
            else
            {
                for (int i = 0; i < MaSkus.Count; i++)
                {
                    if (!ThuDocMaViTri(MaKhuVucs[i], out var maKhu))
                        ModelState.AddModelError(string.Empty, $"Khu hàng ở dòng {i + 1} không hợp lệ.");
                    if (!ThuDocMaViTri(MaKeHangs[i], out var maKe))
                        ModelState.AddModelError(string.Empty, $"Kệ hàng ở dòng {i + 1} không hợp lệ.");
                    khuChon.Add(maKhu);
                    keChon.Add(maKe);
                }

                if (ModelState.IsValid)
                {
                    var khuIds = khuChon.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
                    var keIds = keChon.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
                    var khuHopLe = khuIds.Count == 0
                        ? new HashSet<int>()
                        : (await _context.KhuVucKhos.Where(k => khuIds.Contains(k.MaKhuVuc))
                            .Select(k => k.MaKhuVuc).ToListAsync()).ToHashSet();
                    var khuCuaKe = keIds.Count == 0
                        ? new Dictionary<int, int>()
                        : await _context.KeHangs.Where(k => keIds.Contains(k.MaKeHang))
                            .ToDictionaryAsync(k => k.MaKeHang, k => k.MaKhuVuc);

                    for (int i = 0; i < MaSkus.Count; i++)
                    {
                        var maKhu = khuChon[i];
                        var maKe = keChon[i];
                        if (maKhu.HasValue && !khuHopLe.Contains(maKhu.Value))
                        {
                            ModelState.AddModelError(string.Empty, $"Khu hàng ở dòng {i + 1} không hợp lệ.");
                            continue;
                        }
                        if (maKe.HasValue)
                        {
                            if (!maKhu.HasValue)
                                ModelState.AddModelError(string.Empty, $"Vui lòng chọn khu hàng trước khi chọn kệ ở dòng {i + 1}.");
                            else if (!khuCuaKe.TryGetValue(maKe.Value, out var khuCuaKeNay) || khuCuaKeNay != maKhu.Value)
                                ModelState.AddModelError(string.Empty, $"Kệ hàng ở dòng {i + 1} không thuộc khu đã chọn.");
                        }
                    }
                }
            }

            if (!ModelState.IsValid || SoLuongThucNhans == null || khuChon.Count != MaSkus.Count) return View();

            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : (int?)null;
            var maCode = await SinhMaPhieu();
            var phieu = new PhieuNhapKho
            {
                MaCodePhieuNhap = maCode,
                MaNhaCungCap = maNhaCungCap,
                NguoiTao = maNguoi,
                NgayNhap = DateTime.Now,
                TrangThai = "PENDING",
                GhiChu = string.IsNullOrWhiteSpace(ghiChu) ? null : ghiChu.Trim(),
                NgayTao = DateTime.Now
            };

            // Đọc giá vốn của toàn bộ phiếu từ SKU trong một truy vấn.
            var sanPhams = await _context.SanPhamSkus.Where(s => MaSkus.Contains(s.MaSku))
                .ToDictionaryAsync(s => s.MaSku);
            for (int i = 0; i < MaSkus.Count; i++)
            {
                var slNhan = SoLuongThucNhans[i];

                if (!sanPhams.TryGetValue(MaSkus[i], out var sku))
                {
                    ModelState.AddModelError(string.Empty, "Sản phẩm không còn tồn tại. Vui lòng kiểm tra lại phiếu.");
                    return View();
                }

                var giaVon = sku.GiaVon < 0 ? 0 : sku.GiaVon;
                var giaBan = sku.GiaTien;

                if (GiaBans != null && i < GiaBans.Count && !string.IsNullOrWhiteSpace(GiaBans[i]))
                {
                    var gia = GiaBans[i].Trim();
                    if (gia.Any(c => !char.IsAsciiDigit(c) && c is not ('.' or ',')) ||
                        !decimal.TryParse(gia.Replace(".", "").Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out giaBan))
                    {
                        ModelState.AddModelError("GiaBans", "Giá bán ra phải là số tiền hợp lệ, không âm.");
                        return View();
                    }
                }
                if (giaBan < giaVon)
                {
                    ModelState.AddModelError("GiaBans",
                        $"Giá bán của {sku.MaCodeSku} không được thấp hơn giá vốn {giaVon:N0} đ.");
                    return View();
                }

                // Giá bán ra do người lập phiếu sửa; giá vốn giữ nguyên.
                if (sku.GiaTien != giaBan) sku.GiaTien = giaBan;

                phieu.ChiTietPhieuNhapKhos.Add(new ChiTietPhieuNhapKho
                {
                    MaSku = sku.MaSku,
                    // Một ô số lượng duy nhất: dùng luôn làm số kế hoạch để báo cáo cũ vẫn đọc được.
                    SoLuongKeHoach = slNhan,
                    SoLuongThucNhan = slNhan,
                    DonGiaNhap = giaVon,
                    MaKhuVuc = khuChon[i],
                    MaKeHang = keChon[i]
                    // ThanhTien là cột computed trong DB, EF tự đọc lại sau khi lưu.
                });
            }

            phieu.TongTienHang = phieu.ChiTietPhieuNhapKhos.Sum(ct => ct.SoLuongThucNhan * (ct.DonGiaNhap ?? 0));

            // Ghi phiếu + cộng tồn trong CÙNG transaction: lỗi giữa chừng thì
            // không còn phiếu PENDING mồ côi.
            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.PhieuNhapKhos.Add(phieu);
                await _context.SaveChangesAsync();

                // Lưu nháp: giữ PENDING, chưa cộng tồn — hoàn tất sau ở trang chi tiết
                if (luuNhap)
                {
                    await tx.CommitAsync();
                    TempData["ThongBao"] = $"Đã lưu nháp phiếu {maCode}. Tồn kho chưa thay đổi, bấm Hoàn tất phiếu khi hàng về.";
                    return RedirectToAction(nameof(ChiTietPhieu), new { id = phieu.MaPhieuNhap });
                }

                // Tạo phiếu xong cộng tồn kho ngay (sp ghi nhật ký NHAP_KHO + chuyển COMPLETED).
                var conn = _context.Database.GetDbConnection();
                if (conn.State != ConnectionState.Open) await conn.OpenAsync();
                var p = new DynamicParameters();
                p.Add("@ma_phieu_nhap", phieu.MaPhieuNhap);
                await conn.ExecuteAsync("sp_HoanTatNhapKho", p,
                    transaction: tx.GetDbTransaction(), commandType: CommandType.StoredProcedure);
                await XepHangTheoViTriAsync(conn, tx.GetDbTransaction(), phieu.MaPhieuNhap, maNguoi);

                await tx.CommitAsync();
                var coXepViTri = phieu.ChiTietPhieuNhapKhos.Any(c => c.MaKhuVuc.HasValue);
                TempData["ThongBao"] = coXepViTri
                    ? $"Đã tạo phiếu nhập {maCode}, cộng tồn kho và xếp hàng vào khu/kệ đã chọn."
                    : $"Đã tạo phiếu nhập {maCode} và cộng tồn kho.";
                return RedirectToAction(nameof(ChiTietPhieu), new { id = phieu.MaPhieuNhap });
            }
            catch (SqlException ex)
            {
                // SP có thể đã rollback transaction; chỉ cần thoát, không tạo phiếu dở.
                TempData["Loi"] = $"Chưa tạo được phiếu nhập: {ex.Message}";
                return RedirectToAction(nameof(TaoPhieu));
            }
        }

        // Hoàn tất: +tồn theo số thực nhận, ghi log NHAP_KHO (qua SP).
        // Dùng cho phiếu lưu nháp thủ công hoặc tạo từ trợ lý.
        [HttpPost, Authorize(Policy = "DuocNhapKho"), ValidateAntiForgeryToken]
        public async Task<IActionResult> HoanTatPhieu(int id)
        {
            var maNguoi = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : (int?)null;
            try
            {
                using var conn = (SqlConnection)_factory.CreateConnection();
                await conn.OpenAsync();
                using var tx = conn.BeginTransaction();
                try
                {
                    var p = new DynamicParameters();
                    p.Add("@ma_phieu_nhap", id);
                    await conn.ExecuteAsync("sp_HoanTatNhapKho", p, tx, commandType: CommandType.StoredProcedure);
                    await XepHangTheoViTriAsync(conn, tx, id, maNguoi);
                    tx.Commit();
                    TempData["ThongBao"] = "Đã hoàn tất phiếu nhập, tồn kho đã được cộng.";
                }
                catch
                {
                    // SP có thể đã rollback cả transaction bên ngoài; bỏ qua lỗi rollback kép.
                    try { tx.Rollback(); } catch { }
                    throw;
                }
            }
            catch (SqlException ex)
            {
                TempData["Loi"] = ex.Message;
            }
            return RedirectToAction(nameof(ChiTietPhieu), new { id });
        }

        // Hủy phiếu nháp (đã hoàn tất thì không được hủy để giữ lịch sử tồn)
        [HttpPost, Authorize(Policy = "DuocNhapKho"), ValidateAntiForgeryToken]
        public async Task<IActionResult> HuyPhieu(int id)
        {
            var p = await _context.PhieuNhapKhos.FindAsync(id);
            if (p == null) return NotFound();
            if (p.TrangThai == "COMPLETED")
            {
                TempData["Loi"] = "Phiếu đã hoàn tất, không thể hủy.";
                return RedirectToAction(nameof(ChiTietPhieu), new { id });
            }
            p.TrangThai = "CANCELLED";
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = "Đã hủy phiếu nhập.";
            return RedirectToAction(nameof(ChiTietPhieu), new { id });
        }

        // Xóa vật lý phiếu chưa hoàn tất. DB không còn khóa ngoại nên phải xóa
        // dòng chi tiết tường minh và gỡ tham chiếu của nhật ký tồn kho.
        [HttpPost, Authorize(Policy = "DuocNhapKho"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XoaPhieu(int id)
        {
            var p = await _context.PhieuNhapKhos.FindAsync(id);
            if (p == null) return NotFound();
            if (p.TrangThai == "COMPLETED")
            {
                TempData["Loi"] = "Phiếu đã hoàn tất, không thể xóa để giữ lịch sử tồn kho.";
                return RedirectToAction(nameof(ChiTietPhieu), new { id });
            }

            var chiTiet = await _context.ChiTietPhieuNhapKhos
                .Where(c => c.MaPhieuNhap == id)
                .ToListAsync();
            _context.ChiTietPhieuNhapKhos.RemoveRange(chiTiet);

            // Nhật ký tồn kho của phiếu (nếu có) giữ lại nhưng bỏ tham chiếu.
            var nhatKy = await _context.NhatKyTonKhos
                .Where(n => n.MaPhieuNhap == id)
                .ToListAsync();
            foreach (var nk in nhatKy)
                nk.MaPhieuNhap = null;

            _context.PhieuNhapKhos.Remove(p);
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = $"Đã xóa phiếu {p.MaCodePhieuNhap}.";
            return RedirectToAction(nameof(PhieuNhap));
        }

        private sealed class ViTriNhapKhoRow
        {
            public int MaSku { get; set; }
            public int SoLuong { get; set; }
            public int? MaKhuVuc { get; set; }
            public int? MaKeHang { get; set; }
        }

        // Đọc mã khu/kệ từ form: rỗng hoặc "0" = không xếp, còn lại phải là số dương.
        private static bool ThuDocMaViTri(string? giaTri, out int? ma)
        {
            ma = null;
            if (string.IsNullOrWhiteSpace(giaTri)) return true;
            if (!int.TryParse(giaTri.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var so)) return false;
            if (so == 0) return true;
            if (so < 0) return false;
            ma = so;
            return true;
        }

        // Sau khi phiếu hoàn tất và cộng tồn, xếp số lượng thực nhận vào khu/kệ đã chọn.
        // Chạy trong cùng transaction với sp_HoanTatNhapKho để không lệch tồn/vị trí.
        private static async Task XepHangTheoViTriAsync(IDbConnection conn, IDbTransaction tx,
            int maPhieuNhap, int? maNguoi)
        {
            var ds = await conn.QueryAsync<ViTriNhapKhoRow>(@"
                SELECT ma_sku AS MaSku, so_luong_thuc_nhan AS SoLuong,
                       ma_khu_vuc AS MaKhuVuc, ma_ke_hang AS MaKeHang
                FROM dbo.chi_tiet_phieu_nhap_kho
                WHERE ma_phieu_nhap = @maPhieuNhap
                  AND (ma_khu_vuc IS NOT NULL OR ma_ke_hang IS NOT NULL)",
                new { maPhieuNhap }, transaction: tx);
            foreach (var ct in ds)
            {
                if (ct.SoLuong <= 0) continue;
                if (ct.MaKeHang.HasValue)
                {
                    var p = new DynamicParameters();
                    p.Add("@ma_sku", ct.MaSku);
                    p.Add("@ma_ke_hang", ct.MaKeHang.Value);
                    p.Add("@so_luong", ct.SoLuong);
                    p.Add("@ma_nguoi_thuc_hien", maNguoi);
                    await conn.ExecuteAsync("sp_ThemSkuVaoKe", p,
                        transaction: tx, commandType: CommandType.StoredProcedure);
                }
                else if (ct.MaKhuVuc.HasValue)
                {
                    var p = new DynamicParameters();
                    p.Add("@ma_sku", ct.MaSku);
                    p.Add("@ma_khu_vuc", ct.MaKhuVuc.Value);
                    p.Add("@so_luong", ct.SoLuong);
                    p.Add("@ma_nguoi_thuc_hien", maNguoi);
                    await conn.ExecuteAsync("sp_ThemSkuVaoKhu", p,
                        transaction: tx, commandType: CommandType.StoredProcedure);
                }
            }
        }

        // Mã phiếu dạng PN-yyyyMMdd-### (tăng đến khi hết trùng trong ngày)
        private async Task<string> SinhMaPhieu()
        {
            var dau = "PN-" + DateTime.Today.ToString("yyyyMMdd") + "-";
            var ds = await _context.PhieuNhapKhos
                .Where(p => p.MaCodePhieuNhap.StartsWith(dau))
                .Select(p => p.MaCodePhieuNhap).ToListAsync();
            var so = ds.Count + 1;
            string ma;
            do { ma = $"{dau}{so:000}"; so++; } while (ds.Contains(ma));
            return ma;
        }
    }
}
