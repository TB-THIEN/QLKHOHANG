using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Models.ViewModels;
using QuanLyKhoWeb.Services.Interfaces;

namespace QuanLyKhoWeb.Controllers
{
    // Quản trị vai trò và ma trận quyền. Quyền xem và quyền sửa tách riêng:
    // một vai trò có thể chỉ được xem cấu hình mà không được sửa.
    [Authorize(Policy = "XemPhanQuyen")]
    public class VaiTroController : Controller
    {
        private static readonly string[] VaiTroChuan =
        {
            QuyenNguoiDung.QuanLy,
            QuyenNguoiDung.NhanVienKho,
            QuyenNguoiDung.NhanVienBanHang,
            QuyenNguoiDung.NhanVienGiaoHang
        };

        private readonly IPhanQuyenService _phanQuyen;
        private readonly ILogger<VaiTroController> _logger;

        public VaiTroController(IPhanQuyenService phanQuyen, ILogger<VaiTroController> logger)
        {
            _phanQuyen = phanQuyen;
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken ct)
        {
            ViewBag.CoQuyenSua = QuyenNguoiDung.PhanQuyen(User);
            var ds = await _phanQuyen.LayVaiTroAsync(ct);
            return View(ds);
        }

        [HttpGet]
        public async Task<IActionResult> Sua(int id, CancellationToken ct)
        {
            var vaiTro = await _phanQuyen.LayVaiTroAsync(id, ct);
            if (vaiTro == null) return NotFound();

            var vm = new SuaVaiTroVm
            {
                VaiTro = vaiTro,
                ChucNangs = await _phanQuyen.LayMaTranQuyenAsync(id, ct)
            };
            return View(vm);
        }

        [HttpPost, Authorize(Policy = "PhanQuyen"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Sua(int id, List<int>? hanhDongs, CancellationToken ct)
        {
            var vaiTro = await _phanQuyen.LayVaiTroAsync(id, ct);
            if (vaiTro == null) return NotFound();

            if (!ModelState.IsValid) return BadRequest();
            if (vaiTro.TenVaiTro == QuyenNguoiDung.QuanLy)
            {
                var matrix = await _phanQuyen.LayMaTranQuyenAsync(id, ct);
                if (!matrix.SelectMany(c => c.HanhDongs).Any(h =>
                    (h.MaCode is "vai_tro.quan_ly" or "he_thong.quan_ly") && hanhDongs?.Contains(h.MaHanhDong) == true))
                {
                    TempData["Loi"] = "Quản lý phải giữ quyền phân quyền hoặc quản trị hệ thống.";
                    return RedirectToAction(nameof(Sua), new { id });
                }
            }
            await _phanQuyen.LuuQuyenAsync(id, hanhDongs ?? new List<int>(),
                User.FindFirst("TenDangNhap")?.Value, ct);

            _logger.LogInformation("Cập nhật quyền vai trò {TenVaiTro} ({MaVaiTro}) bởi {NguoiDung}",
                vaiTro.TenVaiTro, id, User.Identity?.Name);

            TempData["ThongBao"] = $"Đã lưu quyền cho vai trò {vaiTro.TenVaiTro}.";
            return RedirectToAction(nameof(Index));
        }

        [Authorize(Policy = "PhanQuyen")]
        public IActionResult TaoMoi() => View(new TaoVaiTroVm());

        [HttpPost, Authorize(Policy = "PhanQuyen"), ValidateAntiForgeryToken]
        public async Task<IActionResult> TaoMoi(TaoVaiTroVm vm, CancellationToken ct)
        {
            if (!ModelState.IsValid) return View(vm);

            var ten = (vm.TenVaiTro ?? string.Empty).Trim();
            var tatCa = await _phanQuyen.LayVaiTroAsync(ct);
            if (tatCa.Any(x => string.Equals(x.TenVaiTro, ten, StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(nameof(vm.TenVaiTro), "Tên vai trò này đã tồn tại.");
                return View(vm);
            }

            var id = await _phanQuyen.TaoVaiTroAsync(ten, vm.CoQuyenHuyDon, vm.GiaoHang,
                User.FindFirst("TenDangNhap")?.Value, ct);

            TempData["ThongBao"] = $"Đã tạo vai trò {ten}. Hãy tick các quyền cần cấp.";
            return RedirectToAction(nameof(Sua), new { id });
        }

        [HttpPost, Authorize(Policy = "PhanQuyen"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Xoa(int id, CancellationToken ct)
        {
            var vaiTro = await _phanQuyen.LayVaiTroAsync(id, ct);
            if (vaiTro == null) return NotFound();

            if (VaiTroChuan.Contains(vaiTro.TenVaiTro, StringComparer.OrdinalIgnoreCase))
            {
                TempData["Loi"] = "Không thể xóa vai trò chuẩn của hệ thống.";
                return RedirectToAction(nameof(Index));
            }

            var ok = await _phanQuyen.XoaVaiTroAsync(id, ct);
            if (!ok)
            {
                TempData["Loi"] = $"Vai trò {vaiTro.TenVaiTro} vẫn còn {vaiTro.SoNguoiDung} người dùng. " +
                    "Hãy chuyển họ sang vai trò khác trước khi xóa.";
            }
            else
            {
                TempData["ThongBao"] = $"Đã xóa vai trò {vaiTro.TenVaiTro}.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
