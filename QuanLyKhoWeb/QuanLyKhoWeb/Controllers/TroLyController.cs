using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Models.ViewModels;
using QuanLyKhoWeb.Services.Ai;
using QuanLyKhoWeb.Services.Interfaces;

namespace QuanLyKhoWeb.Controllers
{
    // Khung chat trợ lý AI. Mọi action đều yêu cầu đăng nhập và quyền ai.su_dung;
    // từng công cụ bên trong còn kiểm tra thêm quyền tương ứng của người dùng.
    [Authorize(Policy = "DungTroLyAi")]
    public class TroLyController : Controller
    {
        private readonly AiTroLy _troLy;
        private readonly KhoHanhDongCho _khoHanhDong;
        private readonly KhoTaiLieuAi _khoTaiLieu;
        private readonly TaiLieuReader _taiLieuReader;
        private readonly INhanVienService _nhanVien;
        private readonly IAiThucThiService _thucThi;
        private readonly ILogger<TroLyController> _logger;

        public TroLyController(AiTroLy troLy, KhoHanhDongCho khoHanhDong,
            KhoTaiLieuAi khoTaiLieu, TaiLieuReader taiLieuReader,
            INhanVienService nhanVien, IAiThucThiService thucThi,
            ILogger<TroLyController> logger)
        {
            _troLy = troLy;
            _khoHanhDong = khoHanhDong;
            _khoTaiLieu = khoTaiLieu;
            _taiLieuReader = taiLieuReader;
            _nhanVien = nhanVien;
            _thucThi = thucThi;
            _logger = logger;
        }

        // Gửi một tin nhắn cho trợ lý. Trả JSON để JS vẽ vào khung chat.
        [HttpPost, ValidateAntiForgeryToken]
        [EnableRateLimiting("ai")]
        public async Task<IActionResult> Hoi([FromBody] HoiTroLyVm vm, CancellationToken ct)
        {
            var maNguoiDung = QuyenNguoiDung.MaNguoiDung(User);
            if (maNguoiDung == null) return Unauthorized();

            var tinNhan = (vm?.TinNhan ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(tinNhan))
                return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = "Vui lòng nhập nội dung cần hỏi." });
            if (tinNhan.Length > 2000)
                return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = "Tin nhắn quá dài (tối đa 2000 ký tự)." });

            var lichSu = (vm!.LichSu ?? new List<LuotChatVm>())
                .Where(x => !string.IsNullOrWhiteSpace(x.NoiDung) && x.NoiDung.Length <= 4000)
                .Select(x => new LuotHoiThoai
                {
                    VaiTro = x.VaiTro == "tro_ly" ? "tro_ly" : "nguoi_dung",
                    NoiDung = x.NoiDung.Trim()
                });

            if (vm.TepIds?.Count > 3) return Json(new { thanhCong = false, loi = "Chỉ đính kèm tối đa 3 tệp." });
            var taiLieu = _khoTaiLieu.LayNhieu(maNguoiDung.Value, vm.TepIds)
                .Select(x => new TaiLieuDinhKem { Ten = x.Ten, NoiDung = x.NoiDung })
                .ToList();
            if (taiLieu.Count != (vm.TepIds?.Count ?? 0))
                return Json(new { thanhCong = false, loi = "Tệp đã hết hạn hoặc không còn khả dụng. Hãy bỏ tệp và tải lại." });

            try
            {
                var kq = await _troLy.HoiAsync(User, maNguoiDung.Value, tinNhan, lichSu, taiLieu, ct);
                if (!kq.ThanhCong)
                    return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = kq.Loi });

                // Ngắt đúng lúc bản nháp vừa tạo xong nhưng chưa kịp gửi đi: người dùng
                // không bao giờ thấy nó, nên xoá thay vì để tồn tại 10 phút trong bộ nhớ đệm.
                if (ct.IsCancellationRequested)
                {
                    if (kq.HanhDong != null)
                        _khoHanhDong.Xoa(maNguoiDung.Value, kq.HanhDong.Id);
                    return new EmptyResult();
                }

                return Json(new TraLoiTroLyVm
                {
                    ThanhCong = true,
                    TraLoi = kq.TraLoi,
                    HanhDong = ChuyenThe(kq.HanhDong),
                    Tep = ChuyenTep(kq.Tep)
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _logger.LogInformation("Người dùng {MaNguoiDung} đã tạm dừng trợ lý", maNguoiDung);
                return new EmptyResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi gọi trợ lý AI cho người dùng {MaNguoiDung}", maNguoiDung);
                return Json(new TraLoiTroLyVm
                {
                    ThanhCong = false,
                    Loi = "Trợ lý đang gặp sự cố. Vui lòng thử lại sau ít phút."
                });
            }
        }

        // Tải tệp lên: máy chủ đọc Word/Excel/PDF/CSV/TXT thành văn bản và giữ tạm.
        // Nội dung tệp không bao giờ được trả ngược ra trình duyệt, chỉ trả id + thông tin tệp.
        [HttpPost, ValidateAntiForgeryToken]
        [EnableRateLimiting("ai")]
        [RequestSizeLimit(46 * 1024 * 1024)]
        public async Task<IActionResult> TaiTep(List<IFormFile> teps, CancellationToken ct)
        {
            var maNguoiDung = QuyenNguoiDung.MaNguoiDung(User);
            if (maNguoiDung == null) return Unauthorized();

            if (teps == null || teps.Count == 0)
                return Json(new { thanhCong = false, loi = "Chưa chọn tệp nào." });
            if (teps.Count > 3)
                return Json(new { thanhCong = false, loi = "Mỗi lần chỉ tải tối đa 3 tệp." });

            try
            {
                var ds = new List<TepDaTaiVm>();
                string? loiDauTien = null;

                foreach (var tep in teps.Take(3))
                {
                    var kq = await _taiLieuReader.DocAsync(tep, ct);
                    if (!kq.ThanhCong)
                    {
                        ds.Add(new TepDaTaiVm { Ten = kq.TenTep, Loi = kq.Loi });
                        loiDauTien ??= kq.Loi;
                        continue;
                    }

                    var daLuu = _khoTaiLieu.Them(maNguoiDung.Value, kq.TenTep, kq.NoiDung, kq.BiCat);
                    ds.Add(new TepDaTaiVm
                    {
                        Id = daLuu.Id,
                        Ten = daLuu.Ten,
                        SoKyTu = daLuu.SoKyTu,
                        BiCat = daLuu.BiCat
                    });
                }

                return Json(new
                {
                    thanhCong = ds.Any(x => string.IsNullOrEmpty(x.Loi)),
                    tep = ds,
                    loi = ds.Any(x => !string.IsNullOrEmpty(x.Loi)) ? loiDauTien : null
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi đọc tệp trợ lý AI của người dùng {MaNguoiDung}", maNguoiDung);
                return Json(new { thanhCong = false, loi = "Không đọc được tệp. Vui lòng thử lại." });
            }
        }

        // Người dùng bấm "Xác nhận": chỉ lúc này dữ liệu mới được ghi.
        [HttpPost, ValidateAntiForgeryToken]
        [EnableRateLimiting("ai")]
        public async Task<IActionResult> XacNhan([FromBody] XacNhanHanhDongVm vm, CancellationToken ct)
        {
            var maNguoiDung = QuyenNguoiDung.MaNguoiDung(User);
            if (maNguoiDung == null) return Unauthorized();

            var hanhDong = _khoHanhDong.LayVaXoa(maNguoiDung.Value, vm?.Id ?? string.Empty);
            if (hanhDong == null)
            {
                return Json(new TraLoiTroLyVm
                {
                    ThanhCong = false,
                    Loi = "Bản nháp này đã hết hạn hoặc không còn hiệu lực. Vui lòng yêu cầu lại."
                });
            }

            try
            {
                return hanhDong.Loai switch
                {
                    "tao_nhan_vien" => await XacNhanNhanVienAsync(hanhDong, maNguoiDung.Value, ct),
                    "tao_nha_cung_cap" => await XacNhanNhaCungCapAsync(hanhDong, maNguoiDung.Value, ct),
                    "tao_san_pham" => await XacNhanSanPhamAsync(hanhDong, maNguoiDung.Value, ct),
                    "tao_phieu_nhap" => await XacNhanPhieuNhapAsync(hanhDong, maNguoiDung.Value, ct),
                    _ => Json(new TraLoiTroLyVm { ThanhCong = false, Loi = "Loại thao tác này chưa được hỗ trợ." })
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new EmptyResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi xác nhận hành động {Loai} qua trợ lý AI", hanhDong.Loai);
                return Json(new TraLoiTroLyVm
                {
                    ThanhCong = false,
                    Loi = "Không hoàn tất được do lỗi hệ thống. Vui lòng thử lại."
                });
            }
        }

        private async Task<IActionResult> XacNhanNhanVienAsync(
            HanhDongCho hanhDong, int maNguoiDung, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoNhanVien(User) || hanhDong.NhanVien == null)
                return KhongCoQuyen("tạo nhân viên");

            var kq = await _nhanVien.TaoAsync(hanhDong.NhanVien, ct);
            if (!kq.ThanhCong)
            {
                var loi = string.Join(" ", kq.Loi.Select(x => x.ThongBao));
                return Json(new TraLoiTroLyVm
                {
                    ThanhCong = false,
                    Loi = string.IsNullOrWhiteSpace(loi) ? "Không tạo được nhân viên." : loi
                });
            }

            _logger.LogInformation("Trợ lý AI tạo nhân viên {TenDangNhap} (người xác nhận {MaNguoiDung})",
                kq.TenDangNhap, maNguoiDung);

            return Json(new TraLoiTroLyVm
            {
                ThanhCong = true,
                TraLoi = $"Đã tạo nhân viên {hanhDong.NhanVien.HoTen} với tài khoản {kq.TenDangNhap}. "
                    + "Mật khẩu là mật khẩu bạn đã đặt, hãy gửi cho nhân viên. "
                    + "Họ sẽ phải đổi mật khẩu ở lần đăng nhập đầu tiên.",
                TenDangNhapMoi = kq.TenDangNhap,
                MatKhau = hanhDong.NhanVien.MatKhau
            });
        }

        private async Task<IActionResult> XacNhanNhaCungCapAsync(
            HanhDongCho hanhDong, int maNguoiDung, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoNhaCungCap(User) || hanhDong.NhaCungCap == null)
                return KhongCoQuyen("tạo nhà cung cấp");

            var kq = await _thucThi.TaoNhaCungCapAsync(
                hanhDong.NhaCungCap, User.Identity?.Name, ct);

            if (!kq.ThanhCong)
                return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = kq.Loi });

            _logger.LogInformation("Trợ lý AI tạo nhà cung cấp {MaNcc} (người xác nhận {MaNguoiDung})",
                kq.Ma, maNguoiDung);

            return Json(new TraLoiTroLyVm
            {
                ThanhCong = true,
                TraLoi = $"Đã tạo nhà cung cấp {hanhDong.NhaCungCap.Ten} với mã {kq.Ma}. "
                    + "Bạn có thể dùng mã này khi lập phiếu nhập."
            });
        }

        private async Task<IActionResult> XacNhanSanPhamAsync(
            HanhDongCho hanhDong, int maNguoiDung, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoSanPham(User) || hanhDong.SanPham == null)
                return KhongCoQuyen("tạo sản phẩm");

            var kq = await _thucThi.TaoSanPhamAsync(hanhDong.SanPham, maNguoiDung, ct);
            if (!kq.ThanhCong)
                return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = kq.Loi });

            _logger.LogInformation("Trợ lý AI tạo sản phẩm {MaSku} (người xác nhận {MaNguoiDung})",
                kq.MaCode, maNguoiDung);

            return Json(new TraLoiTroLyVm
            {
                ThanhCong = true,
                TraLoi = $"Đã tạo sản phẩm {hanhDong.SanPham.Ten} với mã SKU {kq.MaCode}. "
                    + "Sản phẩm mới có tồn kho 0 cho tới khi bạn nhập hàng.",
                Tep = new List<TepKetQuaVm>
                {
                    new() { Ten = "Xem sản phẩm", DuongDan = $"/SanPham/Details/{kq.MaSku}" }
                }
            });
        }

        private async Task<IActionResult> XacNhanPhieuNhapAsync(
            HanhDongCho hanhDong, int maNguoiDung, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoPhieuNhap(User) || hanhDong.PhieuNhap == null)
                return KhongCoQuyen("tạo phiếu nhập");
            if (hanhDong.PhieuNhap.NhaCungCapMoi != null && !QuyenNguoiDung.AiTaoNhaCungCap(User))
                return KhongCoQuyen("tạo nhà cung cấp");
            if (hanhDong.PhieuNhap.Dongs.Any(d => d.SanPhamMoi != null) && !QuyenNguoiDung.AiTaoSanPham(User))
                return KhongCoQuyen("tạo sản phẩm");

            var kq = await _thucThi.TaoPhieuNhapAsync(
                hanhDong.PhieuNhap, maNguoiDung, User.Identity?.Name, ct);

            if (!kq.ThanhCong)
                return Json(new TraLoiTroLyVm { ThanhCong = false, Loi = kq.Loi });

            _logger.LogInformation("Trợ lý AI tạo phiếu nhập {MaPhieu} (người xác nhận {MaNguoiDung})",
                kq.MaCode, maNguoiDung);

            return Json(new TraLoiTroLyVm
            {
                ThanhCong = true,
                TraLoi = $"Đã tạo phiếu nhập {kq.MaCode} ở trạng thái chờ. "
                    + "Phiếu chưa cộng tồn kho; bạn mở phiếu và bấm Hoàn tất phiếu để cộng hàng vào kho.",
                Tep = new List<TepKetQuaVm>
                {
                    new() { Ten = "Mở phiếu nhập " + kq.MaCode, DuongDan = $"/TonKho/ChiTietPhieu/{kq.MaPhieu}" }
                }
            });
        }

        // Huỷ bản nháp: xoá khỏi bộ nhớ đệm, không ghi gì cả.
        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult Huy([FromBody] XacNhanHanhDongVm vm)
        {
            var maNguoiDung = QuyenNguoiDung.MaNguoiDung(User);
            if (maNguoiDung == null) return Unauthorized();

            _khoHanhDong.Xoa(maNguoiDung.Value, vm?.Id ?? string.Empty);
            return Json(new TraLoiTroLyVm { ThanhCong = true, TraLoi = "Đã huỷ bản nháp." });
        }

        private IActionResult KhongCoQuyen(string hanhDong)
            => Json(new TraLoiTroLyVm
            {
                ThanhCong = false,
                Loi = $"Bạn không còn quyền {hanhDong}. Vui lòng liên hệ quản lý."
            });

        private static TheHanhDongVm? ChuyenThe(HanhDongCho? hanhDong)
        {
            if (hanhDong == null) return null;
            return new TheHanhDongVm
            {
                Id = hanhDong.Id,
                TieuDe = hanhDong.TieuDe,
                TomTat = hanhDong.TomTat
                    .Select(x => new DongTomTatVm { Nhan = x.Key, GiaTri = x.Value })
                    .ToList(),
                HetHanLuc = hanhDong.HetHan.ToString("HH:mm")
            };
        }

        private static List<TepKetQuaVm> ChuyenTep(IEnumerable<TepKetQua> tep)
            => tep.Select(x => new TepKetQuaVm { Ten = x.Ten, DuongDan = x.DuongDan }).ToList();
    }
}
