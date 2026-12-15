using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Models.Entities;
using QuanLyKhoWeb.Models.ViewModels;
using QuanLyKhoWeb.Services.Interfaces;
using System.Security.Claims;

namespace QuanLyKhoWeb.Controllers
{
    [Authorize(Policy = "XemDonHang")]
    public class DonHangController : Controller
    {
        private readonly DoAnQlkContext _context;
        private readonly IDonHangService _donHangService;
        public DonHangController(DoAnQlkContext context, IDonHangService donHangService)
        {
            _context = context;
            _donHangService = donHangService;
        }

        // Nhân viên giao hàng chỉ được xem/sửa đơn có vận đơn gán cho chính mình.
        private bool LaGiaoHang => QuyenNguoiDung.LaNhanVienGiaoHang(User);
        private int? ToiLaAi => QuyenNguoiDung.MaNguoiDung(User);
        private bool DuocXemDon(DonHang d) => !LaGiaoHang || (ToiLaAi.HasValue
            && d.TrangThai is not ("CHO_XAC_NHAN" or "CANCELLED")
            && d.VanDon?.MaNhanVienGiaoHang == ToiLaAi.Value);

        // Danh sách nhân viên giao hàng đang hoạt động (dùng cho lọc, tạo đơn, chi tiết).
        private Task<List<NguoiDung>> LayNhanVienGiaoAsync() => _context.NguoiDungs
            .Include(n => n.MaVaiTroNavigation)
            .Where(n => n.MaVaiTroNavigation.GiaoHang && n.TrangThaiHoatDong == true)
            .OrderBy(n => n.HoTen)
            .ToListAsync();

        // Trang "Đơn hàng và Vận chuyển" gồm 3 tab:
        //  - shop  : đơn nhận tại shop (bộ lọc + 30 đơn/trang)
        //  - giao  : đơn giao hàng (bộ lọc + 30 đơn/trang)
        //  - nvgiao: nhân viên giao hàng + số đơn đã giao theo kỳ lọc
        // Nhân viên giao hàng chỉ thấy tab "giao" và chỉ đơn gán cho mình.
        public async Task<IActionResult> Index(string? tab, string? search, DateTime? tuNgay, DateTime? denNgay,
            string? trangThai, int? nhanVienGiao, bool tatCaNgay = false, int trang = 1)
        {
            if (LaGiaoHang) tab = DonHangIndexVm.TabGiao;
            if (tab is not (DonHangIndexVm.TabShop or DonHangIndexVm.TabGiao or DonHangIndexVm.TabNhanVienGiao))
                tab = DonHangIndexVm.TabShop;

            // Mở tab không kèm tham số ngày -> mặc định xem hôm nay.
            // Form lọc / nút Xóa lọc luôn gửi tuNgay, denNgay (có thể rỗng) nên vẫn xem được tất cả.
            if (!tatCaNgay && !Request.Query.ContainsKey("tuNgay") && !Request.Query.ContainsKey("denNgay"))
            {
                tuNgay = DateTime.Today;
                denNgay = DateTime.Today;
            }

            var dsNv = await LayNhanVienGiaoAsync();
            var vm = new DonHangIndexVm
            {
                Tab = tab,
                LaGiaoHang = LaGiaoHang,
                ChiDoc = !QuyenNguoiDung.SuaDonHang(User) && !QuyenNguoiDung.SuaVanChuyen(User) && !LaGiaoHang,
                DanhSachNvGiao = dsNv,
                Search = search,
                TuNgay = tuNgay?.ToString("yyyy-MM-dd"),
                DenNgay = denNgay?.ToString("yyyy-MM-dd"),
                TrangThai = trangThai,
                MaNhanVienGiao = nhanVienGiao,
                PageSize = 30
            };

            // ===== Tab Nhân viên giao: đếm đơn đã giao trong kỳ + trạng thái hiện tại =====
            if (tab == DonHangIndexVm.TabNhanVienGiao)
            {
                var dsThongKe = await _context.VanDons
                    .Where(v => v.MaNhanVienGiaoHang != null)
                    .Select(v => new
                    {
                        MaNhanVien = v.MaNhanVienGiaoHang!.Value,
                        v.TrangThai,
                        MocGiao = v.NgayGiaoThanhCong ?? v.NgayCapNhat
                    })
                    .ToListAsync();

                var tu = (tuNgay ?? DateTime.Today).Date;
                var den = (denNgay ?? DateTime.Today).Date.AddDays(1);

                IEnumerable<NguoiDung> nvs = dsNv;
                if (!string.IsNullOrWhiteSpace(search))
                    nvs = nvs.Where(n => n.HoTen.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || (n.SoDienThoai ?? "").Contains(search));

                vm.NhanVienGiaoHangs = nvs.Select(n =>
                {
                    var cuaNv = dsThongKe.Where(x => x.MaNhanVien == n.MaNguoiDung).ToList();
                    return new NhanVienGiaoHangVm
                    {
                        MaNguoiDung = n.MaNguoiDung,
                        HoTen = n.HoTen,
                        SoDienThoai = n.SoDienThoai,
                        SoDonDaGiao = cuaNv.Count(x => x.TrangThai == "DA_GIAO"
                            && x.MocGiao >= tu && x.MocGiao < den),
                        SoDonDangGiao = cuaNv.Count(x => x.TrangThai == "DANG_GIAO")
                    };
                }).ToList();

                return View(vm);
            }

            // ===== 2 tab đơn hàng =====
            await NapDanhSachDonAsync(vm, tab == DonHangIndexVm.TabShop ? "TAI_SHOP" : "GIAO_HANG",
                search, tuNgay, denNgay, trangThai, nhanVienGiao, trang);
            return View(vm);
        }

        // Trang riêng: toàn bộ đơn giao của 1 nhân viên giao hàng
        // (bấm "Xem chi tiết" ở cột Chức năng, tab Nhân viên giao).
        // Dùng chung giao diện danh sách + bộ lọc với tab Đơn giao, kèm nút Quay lại.
        public async Task<IActionResult> DonCuaNhanVienGiao(int id, string? search, DateTime? tuNgay, DateTime? denNgay,
            string? trangThai, bool tatCaNgay = false, int trang = 1)
        {
            var nv = await _context.NguoiDungs
                .Include(n => n.MaVaiTroNavigation)
                .FirstOrDefaultAsync(n => n.MaNguoiDung == id);
            if (nv == null || nv.MaVaiTroNavigation == null || !nv.MaVaiTroNavigation.GiaoHang)
                return NotFound();

            // Nhân viên giao hàng chỉ xem được đơn của chính mình.
            if (LaGiaoHang && ToiLaAi != id)
                return RedirectToAction(nameof(Index));

            if (!tatCaNgay && !Request.Query.ContainsKey("tuNgay") && !Request.Query.ContainsKey("denNgay"))
            {
                tuNgay = DateTime.Today;
                denNgay = DateTime.Today;
            }

            var vm = new DonHangIndexVm
            {
                Tab = DonHangIndexVm.TabGiao,
                XemTheoNhanVienGiao = true,
                TenNhanVienGiao = nv.HoTen,
                LaGiaoHang = LaGiaoHang,
                ChiDoc = !QuyenNguoiDung.SuaDonHang(User) && !QuyenNguoiDung.SuaVanChuyen(User) && !LaGiaoHang,
                DanhSachNvGiao = await LayNhanVienGiaoAsync(),
                Search = search,
                TuNgay = tuNgay?.ToString("yyyy-MM-dd"),
                DenNgay = denNgay?.ToString("yyyy-MM-dd"),
                TrangThai = trangThai,
                MaNhanVienGiao = id,
                PageSize = 30
            };

            await NapDanhSachDonAsync(vm, "GIAO_HANG", search, tuNgay, denNgay, trangThai, id, trang);
            return View("Index", vm);
        }

        // Truy vấn danh sách đơn dùng chung cho tab shop/giao và trang "Đơn của nhân viên giao".
        private async Task NapDanhSachDonAsync(DonHangIndexVm vm, string hinhThuc, string? search,
            DateTime? tuNgay, DateTime? denNgay, string? trangThai, int? nhanVienGiao, int trang)
        {
            var q = _context.DonHangs
                .Include(d => d.ChiTietDonHangs).ThenInclude(ct => ct.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                .Include(d => d.MaNhanVienNavigation)
                .Include(d => d.VanDon).ThenInclude(v => v!.MaNhanVienGiaoHangNavigation)
                // Hủy = xóa hẳn, nhưng lọc thêm để dữ liệu cũ (nếu còn) không hiện ra.
                .Where(d => d.TrangThai != "CANCELLED")
                .AsQueryable();

            q = q.Where(d => d.HinhThucNhanHang == hinhThuc);

            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(d => d.MaCodeDonHang.Contains(search)
                    || (d.TenKhachHangGiao ?? "").Contains(search)
                    || (d.SdtKhachHangGiao ?? "").Contains(search)
                    || (d.DiaChiGiaoHang ?? "").Contains(search)
                    || (d.MaNhanVienNavigation != null && d.MaNhanVienNavigation.HoTen.Contains(search))
                    || d.ChiTietDonHangs.Any(c => c.MaSkuNavigation.MaCodeSku.Contains(search)
                        || c.MaSkuNavigation.MaMauSanPhamNavigation.TenSanPham.Contains(search)));

            if (tuNgay.HasValue)
                q = q.Where(d => d.NgayDatHang >= tuNgay.Value.Date);
            if (denNgay.HasValue)
            {
                var end = denNgay.Value.Date.AddDays(1);
                q = q.Where(d => d.NgayDatHang < end);
            }

            // Lọc trạng thái: CHUA_GIAO/DANG_GIAO/DA_GIAO là trạng thái vận đơn,
            // còn lại là trạng thái đơn hàng.
            if (!string.IsNullOrWhiteSpace(trangThai))
            {
                if (trangThai is "CHUA_GIAO" or "DANG_GIAO" or "DA_GIAO")
                    q = q.Where(d => d.VanDon != null && d.VanDon.TrangThai == trangThai);
                else
                    q = q.Where(d => d.TrangThai == trangThai);
            }

            // Tab Đơn giao: lọc theo nhân viên giao (0 = chưa phân công).
            if (hinhThuc == "GIAO_HANG" && nhanVienGiao.HasValue)
            {
                if (nhanVienGiao.Value == 0)
                    q = q.Where(d => d.VanDon == null || d.VanDon.MaNhanVienGiaoHang == null);
                else
                    q = q.Where(d => d.VanDon != null && d.VanDon.MaNhanVienGiaoHang == nhanVienGiao.Value);
            }

            // Nhân viên giao hàng: chỉ thấy đơn đã xác nhận và gán cho chính mình.
            if (LaGiaoHang)
            {
                var toi = ToiLaAi;
                q = toi.HasValue
                    ? q.Where(d => d.TrangThai != "CHO_XAC_NHAN"
                        && d.VanDon != null && d.VanDon.MaNhanVienGiaoHang == toi.Value)
                    : q.Where(d => false);
            }

            var total = await q.CountAsync();
            if (trang < 1) trang = 1;
            var totalPage = Math.Max(1, (int)Math.Ceiling(total / (double)vm.PageSize));
            if (trang > totalPage) trang = totalPage;
            vm.Trang = trang;
            vm.TotalPage = totalPage;
            vm.Total = total;

            // Đơn mới tạo luôn lên đầu (ngày đặt giảm dần, cùng ngày thì mã lớn trước).
            vm.DonHangs = await q.OrderByDescending(d => d.NgayDatHang)
                .ThenByDescending(d => d.MaDonHang)
                .Skip((trang - 1) * vm.PageSize).Take(vm.PageSize).ToListAsync();
        }

        public async Task<IActionResult> Details(int id)
        {
            var dh = await _context.DonHangs
                .Include(d => d.ChiTietDonHangs).ThenInclude(ct => ct.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                .Include(d => d.MaKhuyenMaiNavigation)
                .Include(d => d.DonHangKhuyenMais).ThenInclude(k => k.MaKhuyenMaiNavigation)
                .Include(d => d.MaNhanVienNavigation)
                .Include(d => d.PhanBoXuatKhoTheoKes).ThenInclude(p => p.MaKeHangNavigation).ThenInclude(k => k.MaKhuVucNavigation)
                .Include(d => d.VanDon).ThenInclude(v => v!.MaNhanVienGiaoHangNavigation)
                .FirstOrDefaultAsync(d => d.MaDonHang == id);
            if (dh == null) return NotFound();
            if (!DuocXemDon(dh))
            {
                TempData["Loi"] = "Bạn chỉ xem được đơn hàng được giao cho mình.";
                return RedirectToAction(nameof(Index));
            }
            ViewBag.NvGiaoHang = await _context.NguoiDungs
                .Include(n => n.MaVaiTroNavigation)
                .Where(n => n.MaVaiTroNavigation.GiaoHang && n.TrangThaiHoatDong == true)
                .OrderBy(n => n.HoTen).ToListAsync();
            return View(dh);
        }

        // ===== Vận chuyển gộp vào chi tiết đơn hàng =====
        // Gán/đổi nhân viên giao, cập nhật trạng thái vận đơn, in phiếu giao —
        // tất cả thao tác ngay trong trang chi tiết đơn (bỏ trang Vận chuyển riêng).

        [HttpPost, Authorize(Policy = "SuaVanChuyen"), ValidateAntiForgeryToken]
        public async Task<IActionResult> GanNhanVienGiao(int id, int maNhanVienGiaoHang, string? ghiChuGiao)
        {
            var vd = await _context.VanDons
                .Include(v => v.MaDonHangNavigation)
                .FirstOrDefaultAsync(v => v.MaDonHang == id);
            if (vd == null)
            {
                TempData["Loi"] = "Đơn này không có vận đơn để phân công.";
                return RedirectToAction(nameof(Details), new { id });
            }
            if (vd.TrangThai is "DA_GIAO" or "DANG_GIAO")
            {
                TempData["Loi"] = "Vận đơn đã bắt đầu giao nên không thể đổi nhân viên giao.";
                return RedirectToAction(nameof(Details), new { id });
            }
            var hopLe = await _context.NguoiDungs
                .Include(n => n.MaVaiTroNavigation)
                .AnyAsync(n => n.MaNguoiDung == maNhanVienGiaoHang
                            && n.MaVaiTroNavigation.GiaoHang && n.TrangThaiHoatDong == true);
            if (!hopLe)
            {
                TempData["Loi"] = "Nhân viên giao hàng không hợp lệ hoặc đã ngừng hoạt động.";
                return RedirectToAction(nameof(Details), new { id });
            }

            vd.MaNhanVienGiaoHang = maNhanVienGiaoHang;
            vd.GhiChu = string.IsNullOrWhiteSpace(ghiChuGiao) ? null : ghiChuGiao.Trim();
            vd.NgayCapNhat = DateTime.Now;
            // Đơn đã xác nhận mới chuyển sang Chưa giao; đơn còn Chờ xác nhận thì
            // giữ nguyên, sp_XacNhanDonHang sẽ đổi trạng thái sau khi xác nhận.
            if (vd.TrangThai == "CHUA_HOAN_THANH" && vd.MaDonHangNavigation.TrangThai != "CHO_XAC_NHAN")
                vd.TrangThai = "CHUA_GIAO";

            await _context.SaveChangesAsync();
            TempData["ThongBao"] = vd.TrangThai == "CHUA_GIAO"
                ? "Đã lưu nhân viên giao hàng. Trạng thái: Chưa giao."
                : "Đã lưu nhân viên giao hàng. Đơn còn Chờ xác nhận.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Nhân viên giao hàng cập nhật trạng thái ngay trên danh sách hoặc trang chi tiết:
        //  CHUA_GIAO -> DANG_GIAO (bấm Giao hàng)
        //  DANG_GIAO -> DA_GIAO  (bấm Đã giao; trigger tự chuyển đơn sang Hoàn tất + Đã thanh toán)
        // Chỉ nhân viên được gán cho chính đơn đó mới thao tác được.
        [HttpPost, Authorize(Policy = "DuocXacNhanGiao"), ValidateAntiForgeryToken]
        public async Task<IActionResult> CapNhatTrangThaiGiao(int id, string trangThai, string? tu)
        {
            IActionResult QuayLai() => tu == "danhsach"
                ? RedirectToAction(nameof(Index), new { tab = DonHangIndexVm.TabGiao })
                : RedirectToAction(nameof(Details), new { id });

            var vd = await _context.VanDons
                .Include(v => v.MaDonHangNavigation)
                .FirstOrDefaultAsync(v => v.MaDonHang == id);
            if (vd == null)
            {
                TempData["Loi"] = "Đơn này không có vận đơn.";
                return QuayLai();
            }

            if (!LaGiaoHang)
            {
                TempData["Loi"] = "Chỉ nhân viên giao hàng mới được cập nhật trạng thái giao hàng.";
                return QuayLai();
            }
            if (vd.MaNhanVienGiaoHang != ToiLaAi)
            {
                TempData["Loi"] = "Bạn chỉ cập nhật được vận đơn gán cho mình.";
                return QuayLai();
            }
            // Đơn phải được xác nhận trước, nếu không trigger đồng bộ không chuyển được
            // sang Hoàn tất (trigger chỉ chạy khi đơn đang CONFIRMED).
            if (vd.MaDonHangNavigation.TrangThai == "CHO_XAC_NHAN")
            {
                TempData["Loi"] = "Đơn còn Chờ xác nhận. Vui lòng chờ quản lý hoặc nhân viên bán hàng xác nhận đơn.";
                return QuayLai();
            }
            if (trangThai is not ("DANG_GIAO" or "DA_GIAO"))
            {
                TempData["Loi"] = "Trạng thái vận đơn không hợp lệ.";
                return QuayLai();
            }

            var now = DateTime.Now;
            if (trangThai == "DANG_GIAO")
            {
                if (vd.TrangThai != "CHUA_GIAO")
                {
                    TempData["Loi"] = "Chỉ đơn đang Chưa giao mới bắt đầu giao được.";
                    return QuayLai();
                }
                vd.TrangThai = "DANG_GIAO";
                vd.NgayBatDauGiao = now;
                vd.NgayCapNhat = now;
                await _context.SaveChangesAsync();
                TempData["ThongBao"] = "Đã bắt đầu giao hàng. Trạng thái: Đang giao.";
                return QuayLai();
            }

            // DA_GIAO: bắt buộc đã bấm Giao hàng trước đó.
            if (vd.TrangThai != "DANG_GIAO")
            {
                TempData["Loi"] = "Vui lòng bấm Giao hàng trước khi xác nhận Đã giao.";
                return QuayLai();
            }
            vd.TrangThai = "DA_GIAO";
            vd.NgayGiaoThanhCong = now;
            vd.NgayCapNhat = now;
            await _context.SaveChangesAsync();
            // Trigger trg_vandon_dongbo_don_hang tự chuyển đơn sang Hoàn tất + Đã thanh toán.
            TempData["ThongBao"] = "Đã giao hàng. Đơn chuyển sang Hoàn tất và Đã thanh toán.";
            return QuayLai();
        }

        // In phiếu giao hàng A4 cho đơn đang xem.
        [Authorize(Policy = "InChungTu")]
        public async Task<IActionResult> InPhieuGiaoHang(int id)
        {
            var vd = await _context.VanDons
                .Include(v => v.MaDonHangNavigation).ThenInclude(d => d.ChiTietDonHangs)
                    .ThenInclude(c => c.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                .Include(v => v.MaDonHangNavigation).ThenInclude(d => d.DonHangKhuyenMais)
                    .ThenInclude(k => k.MaKhuyenMaiNavigation)
                .Include(v => v.MaDonHangNavigation).ThenInclude(d => d.MaKhuyenMaiNavigation)
                .Include(v => v.MaNhanVienGiaoHangNavigation)
                .FirstOrDefaultAsync(v => v.MaDonHang == id);
            if (vd == null) return NotFound();

            var dhPhieu = vd.MaDonHangNavigation;
            if (!DuocXemDon(dhPhieu))
            {
                TempData["Loi"] = "Bạn chỉ in được phiếu giao của đơn giao cho mình.";
                return RedirectToAction(nameof(Index));
            }
            if (vd.MaNhanVienGiaoHang == null)
            {
                TempData["Loi"] = "Vui lòng gán nhân viên giao hàng trước khi in phiếu giao hàng.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var vm = new InPhieuGiaoHangVm
            {
                VanDon = vd,
                DonHang = dhPhieu,
                CuaHang = await QuanLyKhoWeb.Services.CauHinhCuaHangService.LayAsync(_context)
            };
            return View("~/Views/VanChuyen/InPhieuGiaoHang.cshtml", vm);
        }

        // In hóa đơn điện tử: trang A4 riêng, người dùng bấm Ctrl+P (hoặc nút In) để in/lưu PDF.
        // Không gọi dịch vụ ký số bên ngoài; thông tin người bán lấy từ bảng cau_hinh_cua_hang.
        [Authorize(Policy = "InChungTu")]
        public async Task<IActionResult> InHoaDon(int id)
        {
            var dh = await _context.DonHangs
                .Include(d => d.ChiTietDonHangs).ThenInclude(ct => ct.MaSkuNavigation).ThenInclude(s => s.MaMauSanPhamNavigation)
                .Include(d => d.MaKhuyenMaiNavigation)
                .Include(d => d.DonHangKhuyenMais).ThenInclude(k => k.MaKhuyenMaiNavigation)
                .Include(d => d.MaNhanVienNavigation)
                .Include(d => d.VanDon)
                .FirstOrDefaultAsync(d => d.MaDonHang == id);
            if (dh == null) return NotFound();

            // Nhân viên giao hàng: không in hóa đơn của đơn người khác.
            if (!DuocXemDon(dh))
            {
                TempData["Loi"] = "Bạn chỉ in được hóa đơn của đơn hàng được giao cho mình.";
                return RedirectToAction(nameof(Index));
            }

            // Chỉ đơn đã xác nhận mới in hóa đơn; đơn chờ xác nhận hoặc đã hủy thì chặn cả khi gọi trực tiếp URL.
            if (dh.TrangThai == "CHO_XAC_NHAN" || dh.TrangThai == "CANCELLED")
            {
                TempData["Loi"] = "Chỉ in được hóa đơn của đơn hàng đã xác nhận.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var vm = new InHoaDonVm
            {
                DonHang = dh,
                CuaHang = await QuanLyKhoWeb.Services.CauHinhCuaHangService.LayAsync(_context)
            };
            return View(vm);
        }

        // Tạo đơn: bỏ nguồn đơn/khách hàng panel cũ, thêm Mã giảm giá listdown, TT bổ sung có tên/SĐT/địa chỉ, mã tự sinh
        // Chỉ Quản lý + NV bán hàng được tạo (NV kho và NV giao hàng chỉ xem)
        [HttpGet, Authorize(Policy = "SuaDonHang")]
        public async Task<IActionResult> Create()
        {
            ViewBag.Skus = await _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation)
                .Where(s => s.SoLuong > 0)
                .Take(100).ToListAsync();

            var now = DateTime.Now;
            ViewBag.KhuyenMais = await _context.KhuyenMais
                .Where(k => k.TrangThaiHoatDong == true && k.NgayBatDau <= now && k.NgayKetThuc >= now)
                .OrderBy(k => k.MaCodeKhuyenMai).ToListAsync();
            ViewBag.NvGiaoHang = await LayNhanVienGiaoAsync();

            return View(new DonHangCreateVm());
        }

        public async Task<IActionResult> TimSku(string term)
        {
            // Không nhập gì -> trả tối đa 60 món để lướt chọn; có từ khóa -> 10 gợi ý khớp nhất
            var layBaoNhieu = string.IsNullOrEmpty(term) ? 60 : 10;
            var list = await _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation)
                .Where(s => s.SoLuong > 0 && (string.IsNullOrEmpty(term) ||
                    s.MaCodeSku.Contains(term) || s.MaMauSanPhamNavigation.TenSanPham.Contains(term)))
                .Take(layBaoNhieu)
                .Select(s => new { s.MaSku, s.MaCodeSku, ten = s.MaMauSanPhamNavigation.TenSanPham, s.GiaTien, s.SoLuong })
                .ToListAsync();
            return Json(list);
        }

        [HttpPost, Authorize(Policy = "SuaDonHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(DonHangCreateVm vm, List<int> MaSkus, List<int> SoLuongs)
        {
            var now = DateTime.Now;
            ViewBag.Skus = await _context.SanPhamSkus.Include(s => s.MaMauSanPhamNavigation).Where(s => s.SoLuong > 0).Take(100).ToListAsync();
            ViewBag.KhuyenMais = await _context.KhuyenMais.Where(k => k.TrangThaiHoatDong == true && k.NgayBatDau <= now && k.NgayKetThuc >= now).ToListAsync();
            ViewBag.NvGiaoHang = await LayNhanVienGiaoAsync();

            var hinhThuc = vm.HinhThucNhanHang == "GIAO_HANG" ? "GIAO_HANG" : "TAI_SHOP";
            // Nhận tại shop: khách lấy hàng ở cửa hàng nên form ẩn ô địa chỉ giao.
            // Bỏ luôn lỗi [Required] và giá trị cũ để không chặn lưu và không lưu địa chỉ thừa.
            if (hinhThuc == "TAI_SHOP")
            {
                vm.DiaChiGiaoHang = null;
                ModelState.Remove(nameof(vm.DiaChiGiaoHang));
            }

            if (MaSkus == null || !MaSkus.Any())
            {
                ModelState.AddModelError(string.Empty, "Vui lòng chọn ít nhất 1 sản phẩm.");
                return View(vm);
            }
            // Ô số lượng nhập chữ/số thập phân -> binding hỏng, báo lại tiếng Việt
            // thay vì lặng lẽ lấy số lượng mặc định
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, "SoLuongs",
                "Số lượng phải là số nguyên lớn hơn 0 (không nhập chữ hay số thập phân).",
                "SoLuongs", "MaSkus");

            // Build chi tiết từ MaSkus/SoLuongs (chỉ ma_sku + so_luong - sp_TaoDonHang tự lấy
            // đơn giá từ gia_tien và tự tính tiền giảm theo mã khuyến mãi, không nhận từ client)
            var items = new List<TaoDonHangItem>();
            // Giá bán từng SKU (đọc từ DB, không nhận từ client) để tính trần thành tiền.
            var itemGia = new Dictionary<int, decimal>();
            for (int i = 0; i < MaSkus.Count; i++)
            {
                int maSku = MaSkus[i];
                int sl = (SoLuongs != null && i < SoLuongs.Count) ? SoLuongs[i] : 1;
                if (sl < 1) sl = 1;
                var sku = await _context.SanPhamSkus.FindAsync(maSku);
                if (sku == null) continue;
                if (sku.SoLuong < sl)
                {
                    ModelState.AddModelError(string.Empty, $"SKU {sku.MaCodeSku} chỉ còn {sku.SoLuong} trong kho.");
                    return View(vm);
                }
                items.Add(new TaoDonHangItem { MaSku = maSku, SoLuong = sl });
                itemGia[maSku] = sku.GiaTien;
            }
            if (!items.Any())
            {
                ModelState.AddModelError(string.Empty, "Không có sản phẩm hợp lệ.");
                return View(vm);
            }

            // Gán nhân viên giao ngay lúc tạo đơn (chỉ đơn Giao hàng mới có vận đơn).
            if (hinhThuc == "GIAO_HANG" && vm.MaNhanVienGiaoHang.HasValue)
            {
                var hopLe = await _context.NguoiDungs
                    .Include(n => n.MaVaiTroNavigation)
                    .AnyAsync(n => n.MaNguoiDung == vm.MaNhanVienGiaoHang.Value
                        && n.MaVaiTroNavigation.GiaoHang && n.TrangThaiHoatDong == true);
                if (!hopLe)
                    ModelState.AddModelError(nameof(vm.MaNhanVienGiaoHang),
                        "Nhân viên giao hàng không hợp lệ hoặc đã ngừng hoạt động.");
            }
            else
            {
                vm.MaNhanVienGiaoHang = null;
            }

            if (!ModelState.IsValid) return View(vm);

            // Giá sau thương lượng: số tiền hàng đã chốt với khách (trước khuyến mãi).
            // Mã khuyến mãi sẽ giảm trên chính số này. Phải > 0 và không vượt giá
            // niêm yết; SP kiểm tra lại lần cuối.
            if (vm.GiaThuongLuong.HasValue)
            {
                var tongHang = items.Sum(it => it.SoLuong * itemGia[it.MaSku]);
                if (vm.GiaThuongLuong.Value <= 0)
                    ModelState.AddModelError(nameof(vm.GiaThuongLuong),
                        "Giá sau thương lượng phải lớn hơn 0.");
                else if (vm.GiaThuongLuong.Value > tongHang)
                    ModelState.AddModelError(nameof(vm.GiaThuongLuong),
                        $"Giá sau thương lượng không được lớn hơn giá bán niêm yết ({tongHang:N0} đ).");
                if (!ModelState.IsValid) return View(vm);
            }

            // [Required] không chặn chuỗi toàn khoảng trắng -> kiểm tra thêm
            if (string.IsNullOrWhiteSpace(vm.TenKhachHangGiao))
                ModelState.AddModelError(nameof(vm.TenKhachHangGiao), "Vui lòng nhập tên khách hàng.");
            if (string.IsNullOrWhiteSpace(vm.SdtKhachHangGiao))
                ModelState.AddModelError(nameof(vm.SdtKhachHangGiao), "Vui lòng nhập số điện thoại.");
            if (string.IsNullOrWhiteSpace(vm.DiaChiGiaoHang) && hinhThuc == "GIAO_HANG")
                ModelState.AddModelError(nameof(vm.DiaChiGiaoHang), "Vui lòng nhập địa chỉ.");
            if (!ModelState.IsValid) return View(vm);

            // Tên khách hàng không được chứa số
            if (!string.IsNullOrWhiteSpace(vm.TenKhachHangGiao)
                && !QuanLyKhoWeb.Services.KiemTraDauVao.LaTenHopLe(vm.TenKhachHangGiao))
            {
                ModelState.AddModelError(nameof(vm.TenKhachHangGiao), "Tên khách hàng không được chứa số.");
                return View(vm);
            }

            // Tên/SĐT/địa chỉ bắt buộc nhập (validate ở ViewModel); tái sử dụng bản ghi
            // khach_hang theo SĐT để đơn sau khỏi nhập lại hồ sơ.
            // Tên/SĐT/địa chỉ giao thực tế được sp_TaoDonHang lưu trực tiếp vào đơn.
            var sdt = vm.SdtKhachHangGiao!.Trim();
            var ten = vm.TenKhachHangGiao!.Trim();
            var kh = await _context.KhachHangs.FirstOrDefaultAsync(k => k.SoDienThoai == sdt);
            if (kh == null)
            {
                kh = new KhachHang
                {
                    TenKhachHang = ten,
                    SoDienThoai = sdt,
                    DiaChi = hinhThuc == "GIAO_HANG" ? vm.DiaChiGiaoHang?.Trim() : null
                };
                _context.KhachHangs.Add(kh);
                await _context.SaveChangesAsync();
            }
            int maKhach = kh.MaKhachHang;

            var maNv = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var kq = await _donHangService.TaoDonHangAsync(maNv, maKhach,
                vm.TenKhachHangGiao, vm.SdtKhachHangGiao, vm.DiaChiGiaoHang,
                vm.MaKhuyenMais, vm.PhiVanChuyen, hinhThuc, vm.GhiChu, items,
                vm.GiaThuongLuong, vm.MaNhanVienGiaoHang, vm.ApDungThueVat);

            if (!kq.ThanhCong)
            {
                ModelState.AddModelError(string.Empty, kq.ThongBao);
                return View(vm);
            }
            TempData["ThongBao"] = kq.ThongBao + " Đơn đang ở trạng thái Chờ xác nhận."
                + (hinhThuc == "GIAO_HANG"
                    ? " Sau khi xác nhận, đơn chuyển sang Chưa giao để nhân viên giao hàng nhận."
                    : "");
            return RedirectToAction(nameof(Index), new
            {
                tab = hinhThuc == "GIAO_HANG" ? DonHangIndexVm.TabGiao : DonHangIndexVm.TabShop
            });
        }

        // Xác nhận đơn đang Chờ xác nhận (chốt đơn):
        //  - Nhận tại shop: Hoàn tất + Đã thanh toán.
        //  - Giao hàng: Đã xác nhận; vận đơn mới hiện ở trang Vận chuyển, giao xong tự Hoàn tất.
        [HttpPost, Authorize(Policy = "SuaDonHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> XacNhan(int id, string? tu, string? tab)
        {
            var kq = await _donHangService.XacNhanDonHangAsync(id);
            if (kq.ThanhCong) TempData["ThongBao"] = kq.ThongBao;
            else TempData["Loi"] = kq.ThongBao;
            // Bấm từ trang chi tiết thì quay lại chi tiết cho tiện theo dõi
            if (tu == "chitiet") return RedirectToAction(nameof(Details), new { id });
            return RedirectToAction(nameof(Index), new
            {
                tab = tab == DonHangIndexVm.TabGiao ? DonHangIndexVm.TabGiao : DonHangIndexVm.TabShop
            });
        }

        // Hủy đơn: popup xác nhận ở View, gọi sp_HuyDonHang (chỉ vai trò có CoQuyenHuyDon, chỉ UNPAID)
        [HttpPost, Authorize(Policy = "DuocHuyDon"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Huy(int id, string? lyDoHuy, string? tab)
        {
            // Đơn đã trả hàng thì không hủy được nữa (tránh hoàn tồn kho hai lần).
            var trangThai = await _context.DonHangs.Where(d => d.MaDonHang == id)
                .Select(d => d.TrangThai).FirstOrDefaultAsync();
            if (trangThai == "DA_TRA")
            {
                TempData["Loi"] = "Đơn đã trả hàng nên không thể hủy.";
                return RedirectToAction(nameof(Index), new { tab });
            }

            var maNguoi = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var kq = await _donHangService.HuyDonHangAsync(id, maNguoi, lyDoHuy);
            if (kq.ThanhCong) TempData["ThongBao"] = kq.ThongBao;
            else TempData["Loi"] = kq.ThongBao;
            return RedirectToAction(nameof(Index), new { tab });
        }

        // Trả hàng: popup xác nhận ở View, gọi sp_TraHang (Quản lý + NV bán hàng).
        // Chỉ đơn đã giao cho khách (Hoàn tất) mới có nút; đơn giao hàng còn vận đơn thì
        // vận đơn phải đã xác nhận Đã giao. Trả xong: DA_TRA, tồn kho hoàn lại, UNPAID.
        [HttpPost, Authorize(Policy = "DuocTraHang"), ValidateAntiForgeryToken]
        public async Task<IActionResult> TraHang(int id, string? lyDoTra, string? tu, string? tab)
        {
            var maNguoi = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var kq = await _donHangService.TraHangAsync(id, maNguoi, lyDoTra);
            if (kq.ThanhCong) TempData["ThongBao"] = kq.ThongBao;
            else TempData["Loi"] = kq.ThongBao;
            if (tu == "chitiet") return RedirectToAction(nameof(Details), new { id });
            return RedirectToAction(nameof(Index), new { tab });
        }
    }
}
