using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Models.Entities;
using QuanLyKhoWeb.Models.ViewModels;

namespace QuanLyKhoWeb.Controllers
{
    [Authorize(Policy = "XemKhuyenMai")]
    public class KhuyenMaiController : Controller
    {
        private readonly DoAnQlkContext _context;
        public KhuyenMaiController(DoAnQlkContext context) => _context = context;

        // Danh sách mã (chỉ Mã khuyến mãi -> giảm giá đơn hàng)
        public async Task<IActionResult> Index(string? search, int trang = 1)
        {
            ViewData["SearchValue"] = search;
            var q = _context.KhuyenMais.AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                q = q.Where(k => k.MaCodeKhuyenMai.Contains(search) || k.TenKhuyenMai.Contains(search));

            const int pageSize = 30;
            var total = await q.CountAsync();
            if (trang < 1) trang = 1;
            var totalPage = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            if (trang > totalPage) trang = totalPage;
            ViewBag.Trang = trang;
            ViewBag.TotalPage = totalPage;
            ViewBag.Total = total;

            var list = await q.OrderByDescending(k => k.MaKhuyenMai)
                .Skip((trang - 1) * pageSize).Take(pageSize).ToListAsync();
            return View(list);
        }

        public async Task<IActionResult> Details(int id)
        {
            var km = await _context.KhuyenMais
                .Include(k => k.MaSkuTangNavigation)
                    .ThenInclude(s => s!.MaMauSanPhamNavigation)
                .FirstOrDefaultAsync(k => k.MaKhuyenMai == id);
            if (km == null) return NotFound();
            return View(km);
        }

        // Tạo/sửa/bật-tắt/xóa mã: Quản lý + NV kho + NV bán hàng (chặn NV giao hàng).
        // Xem danh sách/chi tiết thì mọi tài khoản đăng nhập đều được.
        // Trang tạo được tách theo loại: mã giảm giá và mua X tặng Y.
        [HttpGet, Authorize(Policy = "SuaKhuyenMai")]
        public IActionResult Create() => RedirectToAction(nameof(CreateGiamGia));

        [HttpGet, Authorize(Policy = "SuaKhuyenMai")]
        public async Task<IActionResult> CreateGiamGia()
        {
            // Mã tự sinh, chỉ hiển thị trước để biết (không nhập tay)
            ViewBag.MaTuSinh = await SinhMaKeTiep();
            return View(new KhuyenMaiCreateVm { LoaiGiamGia = "PERCENT" });
        }

        [HttpPost, Authorize(Policy = "SuaKhuyenMai"), ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGiamGia(KhuyenMaiCreateVm vm)
        {
            // Mã KM do server tự sinh, bỏ qua mọi giá trị gửi lên từ form
            vm.MaCodeKhuyenMai = await SinhMaKeTiep();
            // Trang này chỉ tạo mã giảm giá: chỉ nhận phần trăm hoặc số tiền.
            if (vm.LoaiGiamGia != "PERCENT" && vm.LoaiGiamGia != "FIXED_AMOUNT")
                vm.LoaiGiamGia = "PERCENT";
            KiemTraNgay(vm);
            KiemTraGiaTriGiam(vm, null);
            KiemTraSoNguyen(vm);
            if (!ModelState.IsValid)
            {
                ViewBag.MaTuSinh = vm.MaCodeKhuyenMai;
                return View(vm);
            }

            await TaoKhuyenMaiAsync(vm);
            TempData["ThongBao"] = $"Đã tạo mã {vm.MaCodeKhuyenMai}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet, Authorize(Policy = "SuaKhuyenMai")]
        public async Task<IActionResult> CreateTangHang()
        {
            ViewBag.MaTuSinh = await SinhMaKeTiep();
            await NapSkuTangAsync();
            return View(new KhuyenMaiCreateVm { LoaiGiamGia = "TANG_HANG" });
        }

        [HttpPost, Authorize(Policy = "SuaKhuyenMai"), ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTangHang(KhuyenMaiCreateVm vm)
        {
            vm.MaCodeKhuyenMai = await SinhMaKeTiep();
            // Trang này chỉ tạo mua X tặng Y, không dùng giá trị giảm tiền.
            vm.LoaiGiamGia = "TANG_HANG";
            vm.GiaTriGiam = null;
            KiemTraNgay(vm);
            KiemTraGiaTriGiam(vm, null);
            KiemTraSoNguyen(vm);
            if (!ModelState.IsValid)
            {
                ViewBag.MaTuSinh = vm.MaCodeKhuyenMai;
                await NapSkuTangAsync();
                return View(vm);
            }

            await TaoKhuyenMaiAsync(vm);
            TempData["ThongBao"] = $"Đã tạo mã {vm.MaCodeKhuyenMai}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, Authorize(Policy = "SuaKhuyenMai"), ValidateAntiForgeryToken]
        public async Task<IActionResult> DoiTrangThai(int id)
        {
            var km = await _context.KhuyenMais.FindAsync(id);
            if (km == null) return NotFound();
            km.TrangThaiHoatDong = !(km.TrangThaiHoatDong ?? true);
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = "Đã cập nhật trạng thái mã.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet, Authorize(Policy = "SuaKhuyenMai")]
        public async Task<IActionResult> Edit(int id)
        {
            var km = await _context.KhuyenMais.FindAsync(id);
            if (km == null) return NotFound();
            await NapSkuTangAsync();
            return View(new KhuyenMaiCreateVm
            {
                MaCodeKhuyenMai = km.MaCodeKhuyenMai,
                TenKhuyenMai = km.TenKhuyenMai,
                LoaiGiamGia = km.LoaiGiamGia ?? "PERCENT",
                GiaTriGiam = km.GiaTriGiam,
                GiaTriDonToiThieu = km.GiaTriDonToiThieu ?? 0,
                SoLanSuDungToiDa = km.SoLanSuDungToiDa,
                NgayBatDau = km.NgayBatDau,
                NgayKetThuc = km.NgayKetThuc,
                SoLuongMua = km.SoLuongMua,
                SoLuongTang = km.SoLuongTang,
                MaSkuTang = km.MaSkuTang
            });
        }

        // Sửa mã: mã code chốt từ lúc tạo (đơn hàng cũ tham chiếu theo id nhưng giữ
        // code ổn định để khỏi nhầm); giới hạn mới không được thấp hơn số đã dùng.
        [HttpPost, Authorize(Policy = "SuaKhuyenMai"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, KhuyenMaiCreateVm vm)
        {
            var km = await _context.KhuyenMais.FindAsync(id);
            if (km == null) return NotFound();
            if (vm.NgayKetThuc <= vm.NgayBatDau)
                ModelState.AddModelError(nameof(vm.NgayKetThuc), "Ngày kết thúc phải sau ngày bắt đầu (bắt buộc nhập).");
            KiemTraGiaTriGiam(vm, km.SoLanDaDung);
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.SoLanSuDungToiDa),
                "Giới hạn sử dụng phải là số nguyên lớn hơn 0 (không nhập chữ hay số thập phân).",
                nameof(vm.SoLanSuDungToiDa));
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.GiaTriGiam),
                "Giá trị giảm phải là số (không nhập chữ).",
                nameof(vm.GiaTriGiam));
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.GiaTriDonToiThieu),
                "Giá trị đơn tối thiểu phải là số (không nhập chữ).",
                nameof(vm.GiaTriDonToiThieu));
            if (vm.SoLanSuDungToiDa.HasValue && vm.SoLanSuDungToiDa < km.SoLanDaDung)
                ModelState.AddModelError(nameof(vm.SoLanSuDungToiDa), $"Giới hạn không được thấp hơn số đã dùng ({km.SoLanDaDung}).");
            if (!ModelState.IsValid)
            {
                await NapSkuTangAsync();
                return View(vm);
            }

            km.TenKhuyenMai = vm.TenKhuyenMai.Trim();
            km.LoaiGiamGia = vm.LoaiGiamGia;
            km.GiaTriGiam = vm.LoaiGiamGia == "TANG_HANG" ? 0 : vm.GiaTriGiam!.Value;
            km.GiaTriDonToiThieu = vm.GiaTriDonToiThieu;
            km.SoLanSuDungToiDa = vm.SoLanSuDungToiDa;
            km.NgayBatDau = vm.NgayBatDau;
            km.NgayKetThuc = vm.NgayKetThuc;
            km.SoLuongMua = vm.LoaiGiamGia == "TANG_HANG" ? vm.SoLuongMua : null;
            km.SoLuongTang = vm.LoaiGiamGia == "TANG_HANG" ? vm.SoLuongTang : null;
            km.MaSkuTang = vm.LoaiGiamGia == "TANG_HANG" ? vm.MaSkuTang : null;
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = $"Đã cập nhật mã {km.MaCodeKhuyenMai}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // Xóa: chặn khi đã có đơn hàng dùng mã (giữ lịch sử tính tiền đơn cũ)
        [HttpPost, Authorize(Policy = "SuaKhuyenMai"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Xoa(int id)
        {
            var km = await _context.KhuyenMais
                .Include(k => k.DonHangs)
                .FirstOrDefaultAsync(k => k.MaKhuyenMai == id);
            if (km == null) return NotFound();
            if (km.DonHangs.Any()
                || await _context.DonHangKhuyenMais.AnyAsync(d => d.MaKhuyenMai == id))
            {
                TempData["Loi"] = $"Không thể xóa {km.MaCodeKhuyenMai} vì đã có đơn hàng dùng mã này.";
                return RedirectToAction(nameof(Details), new { id });
            }
            _context.KhuyenMais.Remove(km);
            await _context.SaveChangesAsync();
            TempData["ThongBao"] = $"Đã xóa mã {km.MaCodeKhuyenMai}.";
            return RedirectToAction(nameof(Index));
        }

        // Ghi mã mới vào DB, dùng chung cho 2 trang tạo (giảm giá / mua X tặng Y).
        private async Task TaoKhuyenMaiAsync(KhuyenMaiCreateVm vm)
        {
            _context.KhuyenMais.Add(new KhuyenMai
            {
                MaCodeKhuyenMai = vm.MaCodeKhuyenMai.Trim(),
                TenKhuyenMai = vm.TenKhuyenMai.Trim(),
                LoaiGiamGia = vm.LoaiGiamGia,
                // TANG_HANG không giảm tiền, chỉ tặng hàng.
                GiaTriGiam = vm.LoaiGiamGia == "TANG_HANG" ? 0 : vm.GiaTriGiam!.Value,
                GiaTriDonToiThieu = vm.GiaTriDonToiThieu,
                SoLanSuDungToiDa = vm.SoLanSuDungToiDa, // nhập số lần, bỏ checkbox/mỗi khách 1 lần
                SoLanDaDung = 0,
                NgayBatDau = vm.NgayBatDau,
                NgayKetThuc = vm.NgayKetThuc,
                TrangThaiHoatDong = true,
                NgayTao = DateTime.Now,
                SoLuongMua = vm.LoaiGiamGia == "TANG_HANG" ? vm.SoLuongMua : null,
                SoLuongTang = vm.LoaiGiamGia == "TANG_HANG" ? vm.SoLuongTang : null,
                MaSkuTang = vm.LoaiGiamGia == "TANG_HANG" ? vm.MaSkuTang : null
            });
            await _context.SaveChangesAsync();
        }

        // Ngày kết thúc phải sau ngày bắt đầu, dùng chung cho tạo mới và sửa.
        private void KiemTraNgay(KhuyenMaiCreateVm vm)
        {
            if (vm.NgayKetThuc <= vm.NgayBatDau)
                ModelState.AddModelError(nameof(vm.NgayKetThuc), "Ngày kết thúc phải sau ngày bắt đầu (bắt buộc nhập).");
        }

        // Gom lỗi nhập chữ/số thập phân ở các ô số nguyên thành thông báo tiếng Việt.
        private void KiemTraSoNguyen(KhuyenMaiCreateVm vm)
        {
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.SoLanSuDungToiDa),
                "Giới hạn sử dụng phải là số nguyên lớn hơn 0 (không nhập chữ hay số thập phân).",
                nameof(vm.SoLanSuDungToiDa));
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.GiaTriGiam),
                "Giá trị giảm phải là số (không nhập chữ).",
                nameof(vm.GiaTriGiam));
            QuanLyKhoWeb.Services.KiemTraDauVao.BaoLoiSoNguyen(ModelState, nameof(vm.GiaTriDonToiThieu),
                "Giá trị đơn tối thiểu phải là số (không nhập chữ).",
                nameof(vm.GiaTriDonToiThieu));
        }

        // Mã KM tự sinh dạng KM-001, KM-002... (tăng đến khi hết trùng)
        private async Task<string> SinhMaKeTiep()
        {
            var ds = await _context.KhuyenMais.Select(k => k.MaCodeKhuyenMai).ToListAsync();
            var so = ds.Count + 1;
            string ma;
            do { ma = $"KM-{so:000}"; so++; } while (ds.Contains(ma));
            return ma;
        }

        // Điều kiện giảm giá: PERCENT chỉ nhận số nguyên 1-100; FIXED_AMOUNT nhập số tiền > 0;
        // TANG_HANG cần đủ số mua/số tặng và chọn đúng SKU tặng đang còn bán.
        private void KiemTraGiaTriGiam(KhuyenMaiCreateVm vm, int? daDung)
        {
            if (vm.LoaiGiamGia == "TANG_HANG")
            {
                if (vm.SoLuongMua is null or <= 0)
                    ModelState.AddModelError(nameof(vm.SoLuongMua), "Số lượng mua phải lớn hơn 0.");
                if (vm.SoLuongTang is null or <= 0)
                    ModelState.AddModelError(nameof(vm.SoLuongTang), "Số lượng tặng phải lớn hơn 0.");
                if (vm.MaSkuTang is null or <= 0)
                    ModelState.AddModelError(nameof(vm.MaSkuTang), "Vui lòng chọn sản phẩm tặng.");
                else if (!_context.SanPhamSkus.Any(s => s.MaSku == vm.MaSkuTang.Value))
                    ModelState.AddModelError(nameof(vm.MaSkuTang), "Sản phẩm tặng không tồn tại.");
                return;
            }

            if (vm.GiaTriGiam == null)
            {
                ModelState.AddModelError(nameof(vm.GiaTriGiam), "Vui lòng nhập giá trị giảm.");
                return;
            }
            var gt = vm.GiaTriGiam.Value;
            if (vm.LoaiGiamGia == "PERCENT")
            {
                if (gt < 1 || gt > 100 || gt != Math.Floor(gt))
                    ModelState.AddModelError(nameof(vm.GiaTriGiam), "Phần trăm giảm phải là số nguyên từ 1 đến 100.");
            }
            else if (vm.LoaiGiamGia == "FIXED_AMOUNT")
            {
                if (gt <= 0)
                    ModelState.AddModelError(nameof(vm.GiaTriGiam), "Số tiền giảm phải lớn hơn 0.");
            }
            else
            {
                ModelState.AddModelError(nameof(vm.LoaiGiamGia), "Vui lòng chọn loại giảm giá.");
            }
        }

        // Danh sách SKU đang bán để chọn làm hàng tặng.
        private async Task NapSkuTangAsync()
        {
            ViewBag.Skus = await _context.SanPhamSkus
                .Include(s => s.MaMauSanPhamNavigation)
                .Where(s => s.SoLuong > 0)
                .OrderBy(s => s.MaCodeSku)
                .Take(200)
                .Select(s => new SkuTangChonVm
                {
                    MaSku = s.MaSku,
                    MaCodeSku = s.MaCodeSku,
                    Ten = s.MaMauSanPhamNavigation.TenSanPham
                })
                .ToListAsync();
        }
    }
}
