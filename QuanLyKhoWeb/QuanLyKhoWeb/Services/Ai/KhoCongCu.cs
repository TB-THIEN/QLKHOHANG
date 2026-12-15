using Microsoft.EntityFrameworkCore;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Services.Interfaces;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;

namespace QuanLyKhoWeb.Services.Ai
{
    // Kết quả một tool trả về cho model: dữ liệu dạng JSON + có cần dừng vòng lặp không.
    public class KetQuaCongCu
    {
        public JsonObject DuLieu { get; init; } = new();
        public HanhDongCho? HanhDong { get; init; }

        // Tệp/link tải về (báo cáo Excel) để giao diện hiện nút tải.
        public List<TepKetQua> Tep { get; init; } = new();

        // true khi đã tạo xong "hành động chờ": dừng gọi thêm tool, chờ người dùng xác nhận.
        public bool DaSanSangXacNhan => HanhDong != null;
    }

    // Danh sách công cụ trợ lý được phép dùng. Tất cả đều đi qua DbContext/service hiện có;
    // trợ lý không có đường nào chạy SQL tùy ý. Danh sách tool được lọc theo quyền của
    // người đang đăng nhập, và từng tool vẫn kiểm tra lại quyền khi thực thi.
    public class KhoCongCu
    {
        public const string LietKeVaiTro = "liet_ke_vai_tro";
        public const string TimNhanVien = "tim_nhan_vien";
        public const string TaoNhanVien = "tao_nhan_vien";
        public const string TimSanPham = "tim_san_pham";
        public const string TraCuuTonKho = "tra_cuu_ton_kho";
        public const string TimDonHang = "tim_don_hang";
        public const string LietKeNhaCungCap = "liet_ke_nha_cung_cap";
        public const string TimNhaCungCap = "tim_nha_cung_cap";
        public const string TaoPhieuNhap = "tao_phieu_nhap";
        public const string TaoNhaCungCap = "tao_nha_cung_cap";
        public const string TaoSanPham = "tao_san_pham";
        public const string XuatBaoCao = "xuat_bao_cao";

        private readonly DoAnQlkContext _context;
        private readonly INhanVienService _nhanVien;
        private readonly KhoHanhDongCho _khoHanhDong;
        private readonly ILogger<KhoCongCu> _logger;

        // Id các bản nháp đã tạo trong phạm vi một request. Nếu request bị ngắt giữa chừng
        // (người dùng bấm Tạm dừng) thì dọn lại, tránh bản nháp "mồ côi" nằm trong bộ nhớ đệm.
        private readonly List<string> _banNhapDaTao = new();

        public KhoCongCu(DoAnQlkContext context, INhanVienService nhanVien,
            KhoHanhDongCho khoHanhDong, ILogger<KhoCongCu> logger)
        {
            _context = context;
            _nhanVien = nhanVien;
            _khoHanhDong = khoHanhDong;
            _logger = logger;
        }

        // Khai báo tool cho model. Chỉ khai báo những tool người dùng có quyền dùng.
        public JsonArray KhaiBao(ClaimsPrincipal nguoiDung)
        {
            var ds = new JsonArray();
            var traCuu = QuyenNguoiDung.AiTraCuu(nguoiDung);

            if (traCuu && QuyenNguoiDung.CoQuyen(nguoiDung, "san_pham.xem"))
            {
                ds.Add(Tool(TimSanPham,
                    "Tìm sản phẩm/SKU theo tên, mã SKU hoặc danh mục. Trả về tồn kho, tổng đã nhập từ các phiếu hoàn tất, giá vốn, giá bán. " +
                    "Dùng trước khi tạo phiếu nhập để lấy đúng mã SKU.",
                    new JsonObject
                    {
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Tên sản phẩm, mã SKU hoặc danh mục" }
                    }, "tu_khoa"));

            }
            if (traCuu && QuyenNguoiDung.XemTonKho(nguoiDung))
            {
                ds.Add(Tool(TraCuuTonKho,
                    "Tra cứu tồn kho: hàng sắp hết, hàng đã hết hoặc tìm theo từ khóa. Trả về tồn hiện tại, tổng đã nhập từ các phiếu hoàn tất và giá vốn.",
                    new JsonObject
                    {
                        ["loai"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "tat_ca (mặc định), sap_het (tồn 1-5), het (tồn 0)"
                        },
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Lọc thêm theo tên/mã SKU, có thể bỏ trống" }
                    }));

            }
            if (traCuu && QuyenNguoiDung.CoQuyen(nguoiDung, "don_hang.xem"))
            {
                ds.Add(Tool(TimDonHang,
                    "Tìm đơn hàng theo mã đơn, tên/điện thoại khách, trạng thái hoặc khoảng ngày.",
                    new JsonObject
                    {
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Mã đơn, tên khách hoặc số điện thoại" },
                        ["trang_thai"] = new JsonObject { ["type"] = "string", ["description"] = "CHO_XAC_NHAN, COMPLETED, CANCELLED; vận đơn: CHUA_GIAO, DANG_GIAO, DA_GIAO" },
                        ["tu_ngay"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD" },
                        ["den_ngay"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD" }
                    }));

            }
            if (traCuu && QuyenNguoiDung.CoQuyen(nguoiDung, "nha_cung_cap.xem"))
            {
                ds.Add(Tool(LietKeNhaCungCap,
                    "Liệt kê nhà cung cấp đang có trong hệ thống (mã, tên, điện thoại, địa chỉ).",
                    new JsonObject
                    {
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Lọc theo tên/mã/điện thoại, có thể bỏ trống" }
                    }));

                ds.Add(Tool(TimNhaCungCap,
                    "Tìm nhà cung cấp theo mã, tên, điện thoại, email hoặc địa chỉ.",
                    new JsonObject
                    {
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Từ khóa cần tìm" }
                    }, "tu_khoa"));
            }

            if (traCuu && QuyenNguoiDung.QuanLyNhanVien(nguoiDung))
            {
                ds.Add(Tool(LietKeVaiTro,
                    "Liệt kê các vai trò nhân viên đang có trong hệ thống. Dùng khi cần biết vai trò chính xác trước khi tạo nhân viên.",
                    new JsonObject()));

                ds.Add(Tool(TimNhanVien,
                    "Tìm nhân viên theo họ tên, tên đăng nhập, email, số điện thoại hoặc CCCD.",
                    new JsonObject
                    {
                        ["tu_khoa"] = new JsonObject { ["type"] = "string", ["description"] = "Từ khóa cần tìm" }
                    }, "tu_khoa"));
            }

            if (QuyenNguoiDung.AiTaoNhanVien(nguoiDung))
            {
                ds.Add(Tool(TaoNhanVien,
                    "Chuẩn bị tạo một nhân viên mới. Công cụ KHÔNG ghi vào cơ sở dữ liệu: nó kiểm tra dữ liệu và tạo bản nháp để người dùng xác nhận.",
                    new JsonObject
                    {
                        ["ho_ten"] = new JsonObject { ["type"] = "string", ["description"] = "Họ tên đầy đủ, không chứa chữ số" },
                        ["ten_dang_nhap"] = new JsonObject { ["type"] = "string", ["description"] = "Tên đăng nhập duy nhất, không dấu, tối đa 50 ký tự" },
                        ["mat_khau"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "Mật khẩu do người dùng cung cấp, tối thiểu 6 ký tự. KHÔNG được tự sinh."
                        },
                        ["vai_tro"] = new JsonObject { ["type"] = "string", ["description"] = "Tên vai trò có sẵn" },
                        ["email"] = new JsonObject { ["type"] = "string", ["description"] = "Nếu nhập phải có đuôi @gmail.com" },
                        ["so_dien_thoai"] = new JsonObject { ["type"] = "string" },
                        ["ngay_sinh"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD" },
                        ["gioi_tinh"] = new JsonObject { ["type"] = "string", ["description"] = "Nam, Nữ hoặc Khác" },
                        ["thuong_tru"] = new JsonObject { ["type"] = "string" },
                        ["cccd"] = new JsonObject { ["type"] = "string", ["description"] = "Đúng 12 chữ số nếu nhập" },
                        ["stk_ngan_hang"] = new JsonObject { ["type"] = "string" },
                        ["chi_nhanh_ngan_hang"] = new JsonObject { ["type"] = "string" },
                        ["trang_thai_hoat_dong"] = new JsonObject { ["type"] = "boolean", ["description"] = "true = đang làm, false = nghỉ làm" }
                    }, "ho_ten", "ten_dang_nhap", "mat_khau", "vai_tro"));
            }

            if (QuyenNguoiDung.AiTaoNhaCungCap(nguoiDung))
            {
                ds.Add(Tool(TaoNhaCungCap,
                    "Chuẩn bị tạo nhà cung cấp mới (bản nháp, chưa ghi). Chỉ dùng khi nhà cung cấp chưa tồn tại.",
                    new JsonObject
                    {
                        ["ten"] = new JsonObject { ["type"] = "string", ["description"] = "Tên nhà cung cấp" },
                        ["so_dien_thoai"] = new JsonObject { ["type"] = "string" },
                        ["dia_chi"] = new JsonObject { ["type"] = "string" },
                        ["email"] = new JsonObject { ["type"] = "string" }
                    }, "ten"));
            }

            if (QuyenNguoiDung.AiTaoSanPham(nguoiDung))
            {
                ds.Add(Tool(TaoSanPham,
                    "Chuẩn bị tạo sản phẩm/SKU mới (bản nháp, chưa ghi). Sản phẩm tạo ra có tồn kho 0.",
                    new JsonObject
                    {
                        ["ten"] = new JsonObject { ["type"] = "string", ["description"] = "Tên sản phẩm" },
                        ["gia_ban"] = new JsonObject { ["type"] = "number", ["description"] = "Giá bán ra (VND), bắt buộc" },
                        ["gia_von"] = new JsonObject { ["type"] = "number", ["description"] = "Giá vốn/đơn giá nhập (VND), mặc định 0" },
                        ["danh_muc"] = new JsonObject { ["type"] = "string", ["description"] = "Tên danh mục, ví dụ Điện tử" },
                        ["nhan_hieu"] = new JsonObject { ["type"] = "string" },
                        ["loai_san_pham"] = new JsonObject { ["type"] = "string" },
                        ["chat_lieu"] = new JsonObject { ["type"] = "string", ["description"] = "Mặc định Tổng hợp" },
                        ["mau_sac"] = new JsonObject { ["type"] = "string", ["description"] = "Mặc định Nhiều màu" },
                        ["ngay_lo_hang"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD, mặc định hôm nay" },
                        ["mo_ta"] = new JsonObject { ["type"] = "string" }
                    }, "ten", "gia_ban"));
            }

            if (QuyenNguoiDung.AiTaoPhieuNhap(nguoiDung))
            {
                ds.Add(Tool(TaoPhieuNhap,
                    "Chuẩn bị tạo phiếu nhập kho (bản nháp, chưa ghi). Có thể dùng nhà cung cấp/sản phẩm sẵn có " +
                    "hoặc tạo mới nhà cung cấp/sản phẩm còn thiếu. Đơn giá nhập luôn là giá vốn của sản phẩm.",
                    new JsonObject
                    {
                        ["nha_cung_cap"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "Mã NCC (NCC-001) hoặc tên nhà cung cấp đã có. Bỏ trống nếu tạo mới hoàn toàn."
                        },
                        ["nha_cung_cap_moi"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["description"] = "Thông tin nhà cung cấp mới nếu chưa tồn tại",
                            ["properties"] = new JsonObject
                            {
                                ["ten"] = new JsonObject { ["type"] = "string" },
                                ["so_dien_thoai"] = new JsonObject { ["type"] = "string" },
                                ["dia_chi"] = new JsonObject { ["type"] = "string" },
                                ["email"] = new JsonObject { ["type"] = "string" }
                            }
                        },
                        ["ngay_nhap"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD, mặc định hôm nay" },
                        ["ghi_chu"] = new JsonObject { ["type"] = "string" },
                        ["dong_hang"] = new JsonObject
                        {
                            ["type"] = "array",
                            ["description"] = "Danh sách dòng hàng",
                            ["items"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["ma_sku"] = new JsonObject { ["type"] = "integer", ["description"] = "Mã SKU số nếu đã biết" },
                                    ["ma_code_sku"] = new JsonObject { ["type"] = "string", ["description"] = "Mã SKU dạng chữ nếu đã biết" },
                                    ["ten_san_pham"] = new JsonObject { ["type"] = "string", ["description"] = "Tên sản phẩm" },
                                    ["so_luong"] = new JsonObject { ["type"] = "integer", ["description"] = "Số lượng nhận, lớn hơn 0" },
                                    ["don_gia"] = new JsonObject { ["type"] = "number", ["description"] = "Đơn giá nhập/giá vốn cho sản phẩm mới" },
                                    ["gia_ban"] = new JsonObject { ["type"] = "number", ["description"] = "Giá bán ra; mặc định bằng giá vốn" },
                                    ["tao_san_pham_moi"] = new JsonObject { ["type"] = "boolean", ["description"] = "true nếu cần tạo sản phẩm mới" },
                                    ["danh_muc"] = new JsonObject { ["type"] = "string" },
                                    ["chat_lieu"] = new JsonObject { ["type"] = "string" },
                                    ["mau_sac"] = new JsonObject { ["type"] = "string" },
                                    ["ngay_lo_hang"] = new JsonObject { ["type"] = "string", ["description"] = "YYYY-MM-DD" }
                                },
                                ["required"] = new JsonArray("so_luong")
                            }
                        }
                    }, "dong_hang"));
            }

            if (QuyenNguoiDung.AiXuatBaoCao(nguoiDung))
            {
                ds.Add(Tool(XuatBaoCao,
                    "Tạo đường dẫn tải báo cáo Excel. Không ghi dữ liệu. Chỉ trả về báo cáo người dùng có quyền xem.",
                    new JsonObject
                    {
                        ["loai"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "ton_kho, phieu_nhap, doanh_thu, don_hang, top_san_pham hoặc tra_hang"
                        },
                        ["nam"] = new JsonObject { ["type"] = "integer", ["description"] = "Năm báo cáo, mặc định năm hiện tại" },
                        ["thang"] = new JsonObject { ["type"] = "integer", ["description"] = "Tháng 1-12 nếu muốn báo cáo tháng" },
                        ["quy"] = new JsonObject { ["type"] = "integer", ["description"] = "Quý 1-4 nếu muốn báo cáo quý" },
                        ["id"] = new JsonObject { ["type"] = "integer", ["description"] = "Mã phiếu nhập khi xuất chi tiết một phiếu" }
                    }, "loai"));
            }

            return ds;
        }

        public async Task<KetQuaCongCu> ThucThiAsync(
            ClaimsPrincipal nguoiDung, int maNguoiDung, string ten, JsonObject thamSo,
            string? nguoiDungNoi = null, CancellationToken ct = default)
        {
            return ten switch
            {
                LietKeVaiTro => await LietKeVaiTroAsync(nguoiDung, ct),
                TimNhanVien => await TimNhanVienAsync(nguoiDung, thamSo, ct),
                TaoNhanVien => await TaoNhanVienAsync(nguoiDung, maNguoiDung, thamSo, nguoiDungNoi, ct),
                TimSanPham => await TimSanPhamAsync(nguoiDung, thamSo, ct),
                TraCuuTonKho => await TraCuuTonKhoAsync(nguoiDung, thamSo, ct),
                TimDonHang => await TimDonHangAsync(nguoiDung, thamSo, ct),
                LietKeNhaCungCap => await LietKeNhaCungCapAsync(nguoiDung, thamSo, ct),
                TimNhaCungCap => await LietKeNhaCungCapAsync(nguoiDung, thamSo, ct),
                TaoPhieuNhap => await TaoPhieuNhapAsync(nguoiDung, maNguoiDung, thamSo, ct),
                TaoNhaCungCap => await TaoNhaCungCapAsync(nguoiDung, maNguoiDung, thamSo, ct),
                TaoSanPham => await TaoSanPhamAsync(nguoiDung, maNguoiDung, thamSo, ct),
                XuatBaoCao => await XuatBaoCaoAsync(nguoiDung, thamSo, ct),
                _ => Loi("Công cụ không được phép sử dụng.")
            };
        }

        // ---------------- Công cụ tra cứu ----------------

        private async Task<KetQuaCongCu> TimSanPhamAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.CoQuyen(u, "san_pham.xem")) return KhongCoQuyen("tra cứu sản phẩm");

            var tuKhoa = LayChuoi(thamSo, "tu_khoa")?.Trim();
            if (string.IsNullOrWhiteSpace(tuKhoa))
                return Loi("Thiếu từ khóa tìm sản phẩm.");

            var ds = await _context.SanPhamSkus.AsNoTracking()
                .Where(s => s.MaCodeSku.Contains(tuKhoa)
                    || s.MaMauSanPhamNavigation.TenSanPham.Contains(tuKhoa)
                    || s.MaMauSanPhamNavigation.MaDanhMucNavigation.TenDanhMuc.Contains(tuKhoa))
                .OrderBy(s => s.MaMauSanPhamNavigation.TenSanPham)
                .Take(12)
                .Select(s => new
                {
                    s.MaSku,
                    s.MaCodeSku,
                    Ten = s.MaMauSanPhamNavigation.TenSanPham,
                    DanhMuc = s.MaMauSanPhamNavigation.MaDanhMucNavigation.TenDanhMuc,
                    DaNhap = s.ChiTietPhieuNhapKhos.Where(c => c.MaPhieuNhapNavigation.TrangThai == "COMPLETED").Sum(c => (long)c.SoLuongThucNhan),
                    s.SoLuong,
                    s.GiaVon,
                    s.GiaTien
                })
                .ToListAsync(ct);

            var mang = new JsonArray();
            foreach (var s in ds)
            {
                mang.Add(new JsonObject
                {
                    ["ma_sku"] = s.MaSku,
                    ["ma_code_sku"] = s.MaCodeSku,
                    ["ten"] = s.Ten,
                    ["danh_muc"] = s.DanhMuc,
                    ["tong_da_nhap"] = s.DaNhap,
                    ["ton_kho"] = s.SoLuong,
                    ["gia_von"] = s.GiaVon,
                    ["gia_ban"] = s.GiaTien
                });
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject { ["so_ket_qua"] = mang.Count, ["san_pham"] = mang }
            };
        }

        private async Task<KetQuaCongCu> TraCuuTonKhoAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.XemTonKho(u)) return KhongCoQuyen("tra cứu tồn kho");

            var loai = (LayChuoi(thamSo, "loai") ?? "tat_ca").Trim().ToLowerInvariant();
            var tuKhoa = LayChuoi(thamSo, "tu_khoa")?.Trim();

            var q = _context.SanPhamSkus.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(tuKhoa))
                q = q.Where(s => s.MaCodeSku.Contains(tuKhoa)
                    || s.MaMauSanPhamNavigation.TenSanPham.Contains(tuKhoa));

            if (loai == "het") q = q.Where(s => s.SoLuong == 0);
            else if (loai == "sap_het") q = q.Where(s => s.SoLuong > 0 && s.SoLuong <= 5);

            var ds = await q.OrderBy(s => s.SoLuong).ThenBy(s => s.MaCodeSku).Take(30)
                .Select(s => new
                {
                    s.MaCodeSku,
                    Ten = s.MaMauSanPhamNavigation.TenSanPham,
                    DaNhap = s.ChiTietPhieuNhapKhos.Where(c => c.MaPhieuNhapNavigation.TrangThai == "COMPLETED").Sum(c => (long)c.SoLuongThucNhan),
                    s.SoLuong,
                    s.GiaVon,
                    s.GiaTien
                }).ToListAsync(ct);

            var tongSku = await _context.SanPhamSkus.CountAsync(ct);
            var tongTon = await _context.SanPhamSkus.SumAsync(s => (int?)s.SoLuong, ct) ?? 0;
            var soHet = await _context.SanPhamSkus.CountAsync(s => s.SoLuong == 0, ct);
            var soSapHet = await _context.SanPhamSkus.CountAsync(s => s.SoLuong > 0 && s.SoLuong <= 5, ct);

            var mang = new JsonArray();
            foreach (var s in ds)
            {
                mang.Add(new JsonObject
                {
                    ["ma_code_sku"] = s.MaCodeSku,
                    ["ten"] = s.Ten,
                    ["tong_da_nhap"] = s.DaNhap,
                    ["ton_kho"] = s.SoLuong,
                    ["gia_von"] = s.GiaVon,
                    ["gia_ban"] = s.GiaTien
                });
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject
                {
                    ["tong_sku"] = tongSku,
                    ["tong_ton"] = tongTon,
                    ["so_sku_het"] = soHet,
                    ["so_sku_sap_het"] = soSapHet,
                    ["bo_loc"] = loai,
                    ["so_ket_qua"] = mang.Count,
                    ["san_pham"] = mang
                }
            };
        }

        private async Task<KetQuaCongCu> TimDonHangAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.CoQuyen(u, "don_hang.xem")) return KhongCoQuyen("tra cứu đơn hàng");

            var tuKhoa = LayChuoi(thamSo, "tu_khoa")?.Trim();
            var trangThai = LayChuoi(thamSo, "trang_thai")?.Trim();
            var tuNgay = LayNgay(thamSo, "tu_ngay");
            var denNgay = LayNgay(thamSo, "den_ngay");

            var q = _context.DonHangs.AsNoTracking().AsQueryable();
            if (QuyenNguoiDung.LaNhanVienGiaoHang(u))
            {
                if (QuyenNguoiDung.MaNguoiDung(u) is not int id) return KhongCoQuyen("tra cứu đơn hàng");
                q = q.Where(d => d.VanDon != null && d.VanDon.MaNhanVienGiaoHang == id
                    && d.TrangThai != "CHO_XAC_NHAN" && d.TrangThai != "CANCELLED");
            }
            if (!string.IsNullOrWhiteSpace(tuKhoa))
                q = q.Where(d => d.MaCodeDonHang.Contains(tuKhoa)
                    || (d.TenKhachHangGiao != null && d.TenKhachHangGiao.Contains(tuKhoa))
                    || (d.SdtKhachHangGiao != null && d.SdtKhachHangGiao.Contains(tuKhoa))
                    || (d.MaKhachHangNavigation != null && d.MaKhachHangNavigation.TenKhachHang.Contains(tuKhoa)));
            if (trangThai is "CHUA_GIAO" or "DANG_GIAO" or "DA_GIAO")
                q = q.Where(d => d.VanDon != null && d.VanDon.TrangThai == trangThai);
            else if (!string.IsNullOrWhiteSpace(trangThai))
                q = q.Where(d => d.TrangThai == trangThai);
            if (tuNgay.HasValue)
            {
                var tu = tuNgay.Value.ToDateTime(TimeOnly.MinValue);
                q = q.Where(d => d.NgayDatHang >= tu);
            }
            if (denNgay.HasValue)
            {
                var denSau = denNgay.Value.AddDays(1).ToDateTime(TimeOnly.MinValue);
                q = q.Where(d => d.NgayDatHang < denSau);
            }

            var ds = await q.OrderByDescending(d => d.NgayDatHang).ThenByDescending(d => d.MaDonHang)
                .Take(12)
                .Select(d => new
                {
                    d.MaDonHang,
                    d.MaCodeDonHang,
                    Khach = d.MaKhachHangNavigation != null
                        ? d.MaKhachHangNavigation.TenKhachHang
                        : d.TenKhachHangGiao,
                    d.SdtKhachHangGiao,
                    d.NgayDatHang,
                    d.TrangThai,
                    d.TrangThaiThanhToan,
                    VanDon = d.VanDon == null ? null : d.VanDon.TrangThai,
                    d.TongTienHang,
                    d.ThanhTien
                }).ToListAsync(ct);

            var mang = new JsonArray();
            foreach (var d in ds)
            {
                mang.Add(new JsonObject
                {
                    ["ma_don"] = d.MaCodeDonHang,
                    ["khach_hang"] = d.Khach,
                    ["so_dien_thoai"] = d.SdtKhachHangGiao,
                    ["ngay_dat"] = d.NgayDatHang?.ToString("yyyy-MM-dd HH:mm"),
                    ["trang_thai"] = d.TrangThai,
                    ["trang_thai_giao"] = d.VanDon,
                    ["thanh_toan"] = d.TrangThaiThanhToan,
                    ["tong_tien_hang"] = d.TongTienHang,
                    ["thanh_tien"] = d.ThanhTien
                });
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject { ["so_ket_qua"] = mang.Count, ["don_hang"] = mang }
            };
        }

        private async Task<KetQuaCongCu> LietKeNhaCungCapAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.CoQuyen(u, "nha_cung_cap.xem")) return KhongCoQuyen("tra cứu nhà cung cấp");

            var tuKhoa = LayChuoi(thamSo, "tu_khoa")?.Trim();
            var q = _context.NhaCungCaps.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(tuKhoa))
                q = q.Where(n => n.MaCodeNcc.Contains(tuKhoa)
                    || n.TenNhaCungCap.Contains(tuKhoa)
                    || (n.SoDienThoai != null && n.SoDienThoai.Contains(tuKhoa))
                    || (n.Email != null && n.Email.Contains(tuKhoa))
                    || (n.DiaChi != null && n.DiaChi.Contains(tuKhoa)));

            var ds = await q.OrderBy(n => n.TenNhaCungCap).Take(30)
                .Select(n => new
                {
                    n.MaNhaCungCap,
                    n.MaCodeNcc,
                    n.TenNhaCungCap,
                    n.SoDienThoai,
                    n.Email,
                    n.DiaChi,
                    n.TrangThaiHoatDong,
                    SoPhieuNhap = n.PhieuNhapKhos.Count
                }).ToListAsync(ct);

            var mang = new JsonArray();
            foreach (var n in ds)
            {
                mang.Add(new JsonObject
                {
                    ["ma_ncc"] = n.MaCodeNcc,
                    ["ten"] = n.TenNhaCungCap,
                    ["so_dien_thoai"] = n.SoDienThoai,
                    ["email"] = n.Email,
                    ["dia_chi"] = n.DiaChi,
                    ["dang_hop_tac"] = n.TrangThaiHoatDong == true,
                    ["so_phieu_nhap"] = n.SoPhieuNhap
                });
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject { ["so_ket_qua"] = mang.Count, ["nha_cung_cap"] = mang }
            };
        }

        private async Task<KetQuaCongCu> XuatBaoCaoAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiXuatBaoCao(u)) return KhongCoQuyen("xuất báo cáo");

            var loai = (LayChuoi(thamSo, "loai") ?? "").Trim().ToLowerInvariant();
            var nam = LayInt(thamSo, "nam") ?? DateTime.Now.Year;
            var thang = LayInt(thamSo, "thang");
            var quy = LayInt(thamSo, "quy");
            var id = LayInt(thamSo, "id");

            string duongDan;
            string ten;

            switch (loai)
            {
                case "ton_kho":
                    if (!QuyenNguoiDung.XuatBaoCaoTonKho(u))
                        return KhongCoQuyen("xuất báo cáo tồn kho");
                    duongDan = "/TonKho/XuatExcel?loc=TATCA";
                    ten = "Báo cáo tồn kho";
                    break;

                case "phieu_nhap":
                    if (!QuyenNguoiDung.XuatBaoCaoTonKho(u))
                        return KhongCoQuyen("xuất báo cáo phiếu nhập");
                    duongDan = id.HasValue
                        ? $"/TonKho/XuatExcelPhieuNhap?id={id.Value}"
                        : "/TonKho/XuatExcelPhieuNhap";
                    ten = id.HasValue ? $"Chi tiết phiếu nhập #{id.Value}" : "Danh sách phiếu nhập";
                    break;

                case "doanh_thu":
                case "don_hang":
                case "top_san_pham":
                case "tra_hang":
                    if (!QuyenNguoiDung.XuatBaoCao(u))
                        return KhongCoQuyen("xuất báo cáo kinh doanh");

                    var xem = loai == "top_san_pham" ? "top" : loai.Replace("_", "");
                    var ky = quy is >= 1 and <= 4 ? "quy" : thang is >= 1 and <= 12 ? "thang" : "nam";
                    duongDan = $"/BaoCao/XuatExcel?xem={xem}&ky={ky}&nam={nam}";
                    if (ky == "thang") duongDan += $"&thang={thang}";
                    if (ky == "quy") duongDan += $"&quy={quy}";
                    var chuDe = loai switch
                    {
                        "don_hang" => "đơn hàng",
                        "top_san_pham" => "sản phẩm bán chạy",
                        "tra_hang" => "trả hàng",
                        _ => "doanh thu"
                    };
                    ten = ky == "nam" ? $"Báo cáo {chuDe} năm {nam}"
                        : ky == "thang" ? $"Báo cáo {chuDe} tháng {thang}/{nam}"
                        : $"Báo cáo {chuDe} quý {quy}/{nam}";
                    break;

                default:
                    return Loi("Loại báo cáo chưa hỗ trợ. Chọn: ton_kho, phieu_nhap, doanh_thu, don_hang, top_san_pham, tra_hang.");
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject
                {
                    ["ket_qua"] = "DA_TAO_LIEN_KET",
                    ["ten_bao_cao"] = ten,
                    ["duong_dan"] = duongDan,
                    ["ghi_chu"] = "Đã hiện nút tải báo cáo cho người dùng. Hãy nói ngắn gọn rằng báo cáo sẵn sàng để tải."
                },
                Tep = { new TepKetQua { Ten = ten, DuongDan = duongDan } }
            };
        }

        // ---------------- Công cụ tạo bản nháp ----------------

        private async Task<KetQuaCongCu> TaoNhaCungCapAsync(
            ClaimsPrincipal u, int maNguoiDung, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoNhaCungCap(u)) return KhongCoQuyen("tạo nhà cung cấp");

            var ten = LayChuoi(thamSo, "ten")?.Trim();
            if (string.IsNullOrWhiteSpace(ten)) return Loi("Thiếu tên nhà cung cấp.");

            var trung = await _context.NhaCungCaps.AsNoTracking()
                .Where(n => n.TenNhaCungCap == ten)
                .Select(n => n.MaCodeNcc)
                .FirstOrDefaultAsync(ct);
            if (trung != null)
            {
                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "DA_TON_TAI",
                        ["ma_ncc"] = trung,
                        ["huong_dan"] = "Nhà cung cấp này đã có. Không tạo trùng; hãy dùng mã này khi lập phiếu nhập."
                    }
                };
            }

            var yeuCau = new NhaCungCapTaoMoi
            {
                Ten = ten,
                SoDienThoai = LayChuoi(thamSo, "so_dien_thoai")?.Trim(),
                DiaChi = LayChuoi(thamSo, "dia_chi")?.Trim(),
                Email = LayChuoi(thamSo, "email")?.Trim()
            };

            var tomTat = new List<KeyValuePair<string, string>>
            {
                new("Tên nhà cung cấp", yeuCau.Ten)
            };
            if (!string.IsNullOrWhiteSpace(yeuCau.SoDienThoai)) tomTat.Add(new("Điện thoại", yeuCau.SoDienThoai!));
            if (!string.IsNullOrWhiteSpace(yeuCau.DiaChi)) tomTat.Add(new("Địa chỉ", yeuCau.DiaChi!));
            if (!string.IsNullOrWhiteSpace(yeuCau.Email)) tomTat.Add(new("Email", yeuCau.Email!));

            var hanhDong = _khoHanhDong.Them(maNguoiDung, "tao_nha_cung_cap",
                $"Thêm nhà cung cấp {yeuCau.Ten}", tomTat, nhaCungCap: yeuCau);
            _banNhapDaTao.Add(hanhDong.Id);

            return new KetQuaCongCu
            {
                HanhDong = hanhDong,
                DuLieu = new JsonObject
                {
                    ["ket_qua"] = "DA_CHUAN_BI_BAN_NHAP",
                    ["ghi_chu"] = "Bản nháp đã hiện. Chưa ghi gì. Hãy tóm tắt và nhắc người dùng bấm Xác nhận.",
                    ["ma_hanh_dong"] = hanhDong.Id
                }
            };
        }

        private async Task<KetQuaCongCu> TaoSanPhamAsync(
            ClaimsPrincipal u, int maNguoiDung, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoSanPham(u)) return KhongCoQuyen("tạo sản phẩm");

            var ten = LayChuoi(thamSo, "ten")?.Trim();
            var giaBan = LayTien(thamSo, "gia_ban");
            var giaVon = LayTien(thamSo, "gia_von") ?? 0;

            if (string.IsNullOrWhiteSpace(ten)) return Loi("Thiếu tên sản phẩm.");
            if (giaBan == null || giaBan <= 0) return Loi("Giá bán phải lớn hơn 0.");
            if (giaVon > giaBan) return Loi("Giá vốn không được lớn hơn giá bán.");

            var trung = await _context.SanPhamSkus.AsNoTracking()
                .Where(s => s.MaMauSanPhamNavigation.TenSanPham == ten)
                .OrderBy(s => s.MaCodeSku)
                .Take(5)
                .Select(s => s.MaCodeSku)
                .ToListAsync(ct);
            if (trung.Count > 0)
            {
                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "DA_TON_TAI",
                        ["ma_sku"] = new JsonArray(trung.Select(x => (JsonNode)x!).ToArray()),
                        ["huong_dan"] = "Sản phẩm cùng tên đã có. Không tạo trùng; hãy dùng mã SKU này khi lập phiếu nhập."
                    }
                };
            }

            var yeuCau = new SanPhamTaoMoi
            {
                Ten = ten,
                GiaBan = giaBan.Value,
                GiaVon = giaVon,
                DanhMuc = LayChuoi(thamSo, "danh_muc")?.Trim(),
                NhanHieu = LayChuoi(thamSo, "nhan_hieu")?.Trim(),
                LoaiSanPham = LayChuoi(thamSo, "loai_san_pham")?.Trim(),
                MoTa = LayChuoi(thamSo, "mo_ta")?.Trim(),
                ChatLieu = LayChuoi(thamSo, "chat_lieu")?.Trim() ?? "Tổng hợp",
                MauSac = LayChuoi(thamSo, "mau_sac")?.Trim() ?? "Nhiều màu",
                NgayLoHang = LayNgay(thamSo, "ngay_lo_hang") ?? DateOnly.FromDateTime(DateTime.Today)
            };

            var tomTat = new List<KeyValuePair<string, string>>
            {
                new("Tên sản phẩm", yeuCau.Ten),
                new("Giá vốn", yeuCau.GiaVon.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ"),
                new("Giá bán", yeuCau.GiaBan.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ"),
                new("Danh mục", string.IsNullOrWhiteSpace(yeuCau.DanhMuc) ? "Hàng nhập" : yeuCau.DanhMuc!),
                new("Chất liệu / màu", $"{yeuCau.ChatLieu} / {yeuCau.MauSac}"),
                new("Ngày lô hàng", yeuCau.NgayLoHang.ToString("dd/MM/yyyy"))
            };

            var hanhDong = _khoHanhDong.Them(maNguoiDung, "tao_san_pham",
                $"Thêm sản phẩm {yeuCau.Ten}", tomTat, sanPham: yeuCau);
            _banNhapDaTao.Add(hanhDong.Id);

            return new KetQuaCongCu
            {
                HanhDong = hanhDong,
                DuLieu = new JsonObject
                {
                    ["ket_qua"] = "DA_CHUAN_BI_BAN_NHAP",
                    ["ghi_chu"] = "Bản nháp đã hiện. Chưa ghi gì. Sản phẩm tạo xong sẽ có tồn kho 0.",
                    ["ma_hanh_dong"] = hanhDong.Id
                }
            };
        }

        private async Task<KetQuaCongCu> TaoPhieuNhapAsync(
            ClaimsPrincipal u, int maNguoiDung, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoPhieuNhap(u)) return KhongCoQuyen("tạo phiếu nhập");

            var ngayNhap = LayNgay(thamSo, "ngay_nhap")?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;

            // 1. Xác định nhà cung cấp: mã/tên đã có, hoặc thông tin tạo mới.
            int? maNcc = null;
            string? tenNcc = null;
            NhaCungCapTaoMoi? nccMoi = null;

            var nccArg = LayChuoi(thamSo, "nha_cung_cap")?.Trim();
            if (!string.IsNullOrWhiteSpace(nccArg))
            {
                var dsNcc = await _context.NhaCungCaps.AsNoTracking()
                    .Where(n => n.TrangThaiHoatDong == true && (n.MaCodeNcc == nccArg || n.TenNhaCungCap.Contains(nccArg)))
                    .OrderBy(n => n.TenNhaCungCap)
                    .Take(6)
                    .Select(n => new { n.MaNhaCungCap, n.MaCodeNcc, n.TenNhaCungCap })
                    .ToListAsync(ct);

                if (dsNcc.Count == 1)
                {
                    maNcc = dsNcc[0].MaNhaCungCap;
                    tenNcc = dsNcc[0].TenNhaCungCap;
                }
                else if (dsNcc.Count > 1)
                {
                    var mang = new JsonArray();
                    foreach (var n in dsNcc)
                        mang.Add(new JsonObject { ["ma_ncc"] = n.MaCodeNcc, ["ten"] = n.TenNhaCungCap });
                    return new KetQuaCongCu
                    {
                        DuLieu = new JsonObject
                        {
                            ["ket_qua"] = "NHIEU_NHA_CUNG_CAP",
                            ["ung_vien"] = mang,
                            ["huong_dan"] = "Có nhiều nhà cung cấp khớp. Hãy hỏi người dùng chọn đúng mã NCC."
                        }
                    };
                }
            }

            var objNccMoi = thamSo["nha_cung_cap_moi"] as JsonObject;
            if (maNcc == null && objNccMoi != null)
            {
                var tenMoi = LayChuoi(objNccMoi, "ten")?.Trim();
                if (string.IsNullOrWhiteSpace(tenMoi) && !string.IsNullOrWhiteSpace(nccArg))
                    tenMoi = nccArg;

                if (!string.IsNullOrWhiteSpace(tenMoi))
                {
                    var daCo = await _context.NhaCungCaps.AsNoTracking()
                        .FirstOrDefaultAsync(n => n.TenNhaCungCap == tenMoi, ct);
                    if (daCo != null)
                    {
                        if (daCo.TrangThaiHoatDong != true) return Loi("Nhà cung cấp này đã ngừng hoạt động.");
                        maNcc = daCo.MaNhaCungCap;
                        tenNcc = daCo.TenNhaCungCap;
                    }
                    else
                    {
                        if (!QuyenNguoiDung.AiTaoNhaCungCap(u)) return KhongCoQuyen("tạo nhà cung cấp");
                        nccMoi = new NhaCungCapTaoMoi
                        {
                            Ten = tenMoi,
                            SoDienThoai = LayChuoi(objNccMoi, "so_dien_thoai")?.Trim(),
                            DiaChi = LayChuoi(objNccMoi, "dia_chi")?.Trim(),
                            Email = LayChuoi(objNccMoi, "email")?.Trim()
                        };
                        tenNcc = nccMoi.Ten;
                    }
                }
            }

            if (maNcc == null && nccMoi == null && !string.IsNullOrWhiteSpace(nccArg))
            {
                // Chưa có trong hệ thống và chưa có thông tin tạo mới: coi tên vừa nêu là NCC mới
                // nhưng vẫn yêu cầu người dùng xác nhận rõ bằng cách trả lời có tạo mới hay không.
                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "KHONG_TIM_THAY_NHA_CUNG_CAP",
                        ["ten_nha_cung_cap"] = nccArg,
                        ["huong_dan"] = "Chưa tìm thấy nhà cung cấp này. Hãy hỏi người dùng có muốn tạo mới không, " +
                            "kèm điện thoại/địa chỉ/email nếu có, rồi gọi lại với nha_cung_cap_moi."
                    }
                };
            }

            if (maNcc == null && nccMoi == null)
                return Loi("Phiếu nhập cần nhà cung cấp. Hãy hỏi người dùng chọn NCC có sẵn hoặc cung cấp thông tin NCC mới.");

            // 2. Dòng hàng
            if (thamSo["dong_hang"] is not JsonArray mangDong || mangDong.Count == 0)
                return Loi("Thiếu danh sách dòng hàng (dong_hang).");
            if (mangDong.Count > 200)
                return Loi("Phiếu nhập có quá nhiều dòng (tối đa 200).");

            var dongKetQua = new List<DongNhapTaoMoi>();
            var dongTomTat = new List<string>();
            decimal tongTien = 0;
            var soSanPhamMoi = 0;

            foreach (var node in mangDong)
            {
                if (node is not JsonObject dong) return Loi("Dòng hàng không hợp lệ.");

                var soLuong = LayInt(dong, "so_luong") ?? 0;
                if (soLuong <= 0)
                    return Loi("Mỗi dòng hàng phải có số lượng lớn hơn 0.");

                var tenGoiY = LayChuoi(dong, "ten_san_pham")?.Trim();
                var maSku = LayInt(dong, "ma_sku");
                var maCode = LayChuoi(dong, "ma_code_sku")?.Trim();

                var sku = await TimSkuAsync(maSku, maCode, tenGoiY, ct);
                if (sku.NhieuKetQua.Count > 0)
                {
                    var mang = new JsonArray();
                    foreach (var x in sku.NhieuKetQua)
                        mang.Add(new JsonObject { ["ma_sku"] = x.MaSku, ["ma_code_sku"] = x.MaCodeSku, ["ten"] = x.Ten });
                    return new KetQuaCongCu
                    {
                        DuLieu = new JsonObject
                        {
                            ["ket_qua"] = "NHIEU_SAN_PHAM",
                            ["ung_vien"] = mang,
                            ["huong_dan"] = "Có nhiều sản phẩm khớp. Hãy hỏi người dùng chọn đúng mã SKU."
                        }
                    };
                }

                if (sku.SanPham != null)
                {
                    var giaBan = LayTien(dong, "gia_ban") ?? sku.SanPham.GiaTien;
                    if (giaBan < sku.SanPham.GiaVon) return Loi($"Giá bán của {sku.SanPham.Ten} thấp hơn giá vốn.");
                    if (dongKetQua.Any(d => d.MaSku == sku.SanPham.MaSku)) return Loi($"Hãy gộp các dòng trùng SKU {sku.SanPham.MaCodeSku}.");

                    dongKetQua.Add(new DongNhapTaoMoi
                    {
                        MaSku = sku.SanPham.MaSku,
                        TenSanPham = sku.SanPham.Ten,
                        SoLuong = soLuong,
                        DonGia = sku.SanPham.GiaVon,
                        GiaBan = giaBan
                    });
                    tongTien += sku.SanPham.GiaVon * soLuong;
                    dongTomTat.Add(string.Create(CultureInfo.GetCultureInfo("vi-VN"), $"{sku.SanPham.Ten} ({sku.SanPham.MaCodeSku}): {soLuong} × {sku.SanPham.GiaVon:N0} đ, bán {giaBan:N0} đ"));
                    continue;
                }

                // Không tìm thấy sản phẩm: chỉ tạo mới khi người dùng/model nói rõ.
                var taoMoi = LayBool(dong, "tao_san_pham_moi") == true;
                if (!taoMoi)
                {
                    return new KetQuaCongCu
                    {
                        DuLieu = new JsonObject
                        {
                            ["ket_qua"] = "KHONG_TIM_THAY_SAN_PHAM",
                            ["ten_san_pham"] = tenGoiY,
                            ["huong_dan"] = "Chưa tìm thấy sản phẩm này. Hãy hỏi người dùng có muốn tạo sản phẩm mới không; " +
                                "nếu có, gọi lại với tao_san_pham_moi = true và đơn giá/giá bán."
                        }
                    };
                }

                if (!QuyenNguoiDung.AiTaoSanPham(u)) return KhongCoQuyen("tạo sản phẩm");
                var donGia = LayTien(dong, "don_gia");
                if (donGia == null || donGia <= 0)
                    return Loi($"Sản phẩm mới \"{tenGoiY}\" cần có đơn giá nhập (don_gia) lớn hơn 0.");
                var giaBanMoi = LayTien(dong, "gia_ban") ?? donGia.Value;
                if (giaBanMoi < donGia.Value)
                    return Loi($"Giá bán của \"{tenGoiY}\" không được thấp hơn giá vốn.");

                if (string.IsNullOrWhiteSpace(tenGoiY)) return Loi("Sản phẩm mới thiếu tên.");
                var tenMoi = tenGoiY;

                var sanPhamMoi = new SanPhamTaoMoi
                {
                    Ten = tenMoi,
                    GiaVon = donGia.Value,
                    GiaBan = giaBanMoi,
                    DanhMuc = LayChuoi(dong, "danh_muc")?.Trim(),
                    ChatLieu = LayChuoi(dong, "chat_lieu")?.Trim() ?? "Tổng hợp",
                    MauSac = LayChuoi(dong, "mau_sac")?.Trim() ?? "Nhiều màu",
                    NgayLoHang = LayNgay(dong, "ngay_lo_hang")
                        ?? DateOnly.FromDateTime(ngayNhap)
                };

                dongKetQua.Add(new DongNhapTaoMoi
                {
                    TenSanPham = tenMoi,
                    SoLuong = soLuong,
                    DonGia = donGia.Value,
                    GiaBan = giaBanMoi,
                    SanPhamMoi = sanPhamMoi
                });
                tongTien += donGia.Value * soLuong;
                soSanPhamMoi++;
                dongTomTat.Add(string.Create(CultureInfo.GetCultureInfo("vi-VN"), $"{tenMoi} (mới): {soLuong} × {donGia.Value:N0} đ, bán {giaBanMoi:N0} đ"));
            }

            if (dongKetQua.Count == 0)
                return Loi("Không có dòng hàng hợp lệ.");

            var tomTat = new List<KeyValuePair<string, string>>
            {
                new("Nhà cung cấp", (tenNcc ?? "Chưa xác định") + (nccMoi != null ? " (tạo mới)" : "")),
                new("Ngày nhập", ngayNhap.ToString("dd/MM/yyyy")),
                new("Số dòng hàng", dongKetQua.Count.ToString()),
                new("Tổng số lượng", dongKetQua.Sum(x => (long)x.SoLuong).ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))),
                new("Tổng tiền hàng", tongTien.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ")
            };
            if (nccMoi?.SoDienThoai != null) tomTat.Add(new("Điện thoại NCC", nccMoi.SoDienThoai));
            if (nccMoi?.DiaChi != null) tomTat.Add(new("Địa chỉ NCC", nccMoi.DiaChi));
            if (nccMoi?.Email != null) tomTat.Add(new("Email NCC", nccMoi.Email));
            if (soSanPhamMoi > 0)
                tomTat.Add(new("Sản phẩm tạo mới", soSanPhamMoi.ToString()));

            foreach (var dong in dongTomTat)
                tomTat.Add(new("•", dong));

            var phieu = new PhieuNhapTaoMoi
            {
                MaNhaCungCap = maNcc,
                TenNhaCungCap = tenNcc,
                NhaCungCapMoi = nccMoi,
                NgayNhap = ngayNhap,
                GhiChu = LayChuoi(thamSo, "ghi_chu")?.Trim(),
                Dongs = dongKetQua
            };

            var hanhDong = _khoHanhDong.Them(maNguoiDung, "tao_phieu_nhap",
                $"Tạo phiếu nhập {tenNcc} ngày {ngayNhap:dd/MM/yyyy}", tomTat, phieuNhap: phieu);
            _banNhapDaTao.Add(hanhDong.Id);

            return new KetQuaCongCu
            {
                HanhDong = hanhDong,
                DuLieu = new JsonObject
                {
                    ["ket_qua"] = "DA_CHUAN_BI_BAN_NHAP",
                    ["ghi_chu"] = "Phiếu nhập nháp đã hiện. Chưa ghi gì. Phiếu tạo xong sẽ ở trạng thái chờ và " +
                        "chưa cộng tồn kho cho tới khi người dùng hoàn tất.",
                    ["ma_hanh_dong"] = hanhDong.Id
                }
            };
        }

        private class SkuTimThay
        {
            public int MaSku { get; set; }
            public string MaCodeSku { get; set; } = string.Empty;
            public string Ten { get; set; } = string.Empty;
            public decimal GiaVon { get; set; }
            public decimal GiaTien { get; set; }
        }

        private class KetQuaTimSku
        {
            public SkuTimThay? SanPham { get; set; }
            public List<SkuTimThay> NhieuKetQua { get; set; } = new();
        }

        private async Task<KetQuaTimSku> TimSkuAsync(
            int? maSku, string? maCode, string? ten, CancellationToken ct)
        {
            if (maSku.HasValue)
            {
                var s = await LaySkuAsync(q => q.Where(x => x.MaSku == maSku.Value), ct);
                return s == null ? new KetQuaTimSku() : new KetQuaTimSku { SanPham = s };
            }

            if (!string.IsNullOrWhiteSpace(maCode))
            {
                var s = await LaySkuAsync(q => q.Where(x => x.MaCodeSku == maCode), ct);
                return s == null ? new KetQuaTimSku() : new KetQuaTimSku { SanPham = s };
            }

            if (string.IsNullOrWhiteSpace(ten)) return new KetQuaTimSku();

            // Nhiều lô có thể cùng tên nhưng khác mã và giá vốn. Không tự chọn lô đầu tiên.
            var ds = await _context.SanPhamSkus.AsNoTracking()
                .Where(x => x.MaMauSanPhamNavigation.TenSanPham.Contains(ten))
                .OrderByDescending(x => x.MaMauSanPhamNavigation.TenSanPham == ten)
                .ThenBy(x => x.MaCodeSku)
                .Take(6)
                .Select(x => new SkuTimThay
                {
                    MaSku = x.MaSku,
                    MaCodeSku = x.MaCodeSku,
                    Ten = x.MaMauSanPhamNavigation.TenSanPham,
                    GiaVon = x.GiaVon,
                    GiaTien = x.GiaTien
                }).ToListAsync(ct);

            var chinhXac = ds.Where(x => string.Equals(x.Ten, ten, StringComparison.OrdinalIgnoreCase)).ToList();
            if (chinhXac.Count > 0) ds = chinhXac;
            return ds.Count == 1
                ? new KetQuaTimSku { SanPham = ds[0] }
                : new KetQuaTimSku { NhieuKetQua = ds };
        }

        private async Task<SkuTimThay?> LaySkuAsync(
            Func<IQueryable<QuanLyKhoWeb.Models.Entities.SanPhamSku>,
                IQueryable<QuanLyKhoWeb.Models.Entities.SanPhamSku>> loc,
            CancellationToken ct)
        {
            return await loc(_context.SanPhamSkus.AsNoTracking())
                .Select(x => new SkuTimThay
                {
                    MaSku = x.MaSku,
                    MaCodeSku = x.MaCodeSku,
                    Ten = x.MaMauSanPhamNavigation.TenSanPham,
                    GiaVon = x.GiaVon,
                    GiaTien = x.GiaTien
                })
                .FirstOrDefaultAsync(ct);
        }

        // ---------------- Nhân viên (giữ nguyên nghiệp vụ cũ) ----------------

        private async Task<KetQuaCongCu> LietKeVaiTroAsync(ClaimsPrincipal u, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.QuanLyNhanVien(u))
                return KhongCoQuyen("xem vai trò");

            var ds = await _context.VaiTros
                .OrderBy(v => v.TenVaiTro)
                .Select(v => v.TenVaiTro)
                .ToListAsync(ct);

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject { ["vai_tro"] = new JsonArray(ds.Select(x => (JsonNode)x!).ToArray()) }
            };
        }

        private async Task<KetQuaCongCu> TimNhanVienAsync(ClaimsPrincipal u, JsonObject thamSo, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTraCuu(u) || !QuyenNguoiDung.QuanLyNhanVien(u))
                return KhongCoQuyen("tra cứu nhân viên");

            var tuKhoa = LayChuoi(thamSo, "tu_khoa")?.Trim();
            if (string.IsNullOrWhiteSpace(tuKhoa))
                return Loi("Thiếu từ khóa tìm kiếm.");

            var ds = await _context.NguoiDungs
                .Where(n => n.HoTen.Contains(tuKhoa)
                    || n.TenDangNhap.Contains(tuKhoa)
                    || (n.Email != null && n.Email.Contains(tuKhoa))
                    || (n.SoDienThoai != null && n.SoDienThoai.Contains(tuKhoa))
                    || (n.Cccd != null && n.Cccd.Contains(tuKhoa)))
                .OrderBy(n => n.MaNguoiDung)
                .Take(10)
                .Select(n => new
                {
                    n.MaNguoiDung,
                    n.TenDangNhap,
                    n.HoTen,
                    n.Email,
                    n.SoDienThoai,
                    VaiTro = n.MaVaiTroNavigation.TenVaiTro,
                    DangLam = n.TrangThaiHoatDong == true
                })
                .ToListAsync(ct);

            var mang = new JsonArray();
            foreach (var n in ds)
            {
                mang.Add(new JsonObject
                {
                    ["ma_nguoi_dung"] = n.MaNguoiDung,
                    ["ho_ten"] = n.HoTen,
                    ["ten_dang_nhap"] = n.TenDangNhap,
                    ["vai_tro"] = n.VaiTro,
                    ["email"] = n.Email,
                    ["so_dien_thoai"] = n.SoDienThoai,
                    ["dang_lam"] = n.DangLam
                });
            }

            return new KetQuaCongCu
            {
                DuLieu = new JsonObject { ["so_ket_qua"] = mang.Count, ["nhan_vien"] = mang }
            };
        }

        private async Task<KetQuaCongCu> TaoNhanVienAsync(
            ClaimsPrincipal u, int maNguoiDung, JsonObject thamSo,
            string? nguoiDungNoi, CancellationToken ct)
        {
            if (!QuyenNguoiDung.AiTaoNhanVien(u)) return KhongCoQuyen("tạo nhân viên");

            var hoTen = LayChuoi(thamSo, "ho_ten");
            var tenDangNhap = LayChuoi(thamSo, "ten_dang_nhap");
            var vaiTro = LayChuoi(thamSo, "vai_tro");
            var matKhau = LayChuoi(thamSo, "mat_khau");

            if (string.IsNullOrWhiteSpace(matKhau))
            {
                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "THIEU_MAT_KHAU",
                        ["huong_dan"] = "Chưa có mật khẩu. Hãy hỏi người dùng mật khẩu muốn đặt (tối thiểu 6 ký tự). " +
                            "Tuyệt đối không tự sinh hay tự đoán mật khẩu."
                    }
                };
            }

            if (!string.IsNullOrEmpty(nguoiDungNoi)
                && !nguoiDungNoi.Contains(matKhau, StringComparison.Ordinal))
            {
                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "MAT_KHAU_KHONG_DO_NGUOI_DUNG_DAT",
                        ["huong_dan"] = "Mật khẩu này không có trong tin nhắn của người dùng nên không được dùng. " +
                            "Hãy hỏi lại đúng mật khẩu họ muốn đặt. Không được tự sinh mật khẩu."
                    }
                };
            }

            var yeuCau = new NhanVienTaoMoi
            {
                HoTen = hoTen?.Trim() ?? string.Empty,
                TenDangNhap = tenDangNhap?.Trim() ?? string.Empty,
                TenVaiTro = vaiTro?.Trim() ?? string.Empty,
                MatKhau = matKhau,
                Email = LayChuoi(thamSo, "email"),
                SoDienThoai = LayChuoi(thamSo, "so_dien_thoai"),
                NgaySinh = LayNgay(thamSo, "ngay_sinh"),
                GioiTinh = LayChuoi(thamSo, "gioi_tinh"),
                ThuongTru = LayChuoi(thamSo, "thuong_tru"),
                Cccd = LayChuoi(thamSo, "cccd"),
                StkNganHang = LayChuoi(thamSo, "stk_ngan_hang"),
                ChiNhanhNganHang = LayChuoi(thamSo, "chi_nhanh_ngan_hang"),
                TrangThaiHoatDong = LayBool(thamSo, "trang_thai_hoat_dong") ?? true
            };

            var loi = await _nhanVien.KiemTraAsync(yeuCau, ct);
            if (loi.Count > 0)
            {
                var mang = new JsonArray();
                foreach (var l in loi)
                    mang.Add(new JsonObject { ["truong"] = l.Truong, ["thong_bao"] = l.ThongBao });

                return new KetQuaCongCu
                {
                    DuLieu = new JsonObject
                    {
                        ["ket_qua"] = "DU_LIEU_CHUA_HOP_LE",
                        ["loi"] = mang,
                        ["huong_dan"] = "Hỏi lại người dùng để sửa các trường bị lỗi. Không tự bịa thông tin."
                    }
                };
            }

            var tomTat = new List<KeyValuePair<string, string>>
            {
                new("Họ tên", yeuCau.HoTen),
                new("Tên đăng nhập", yeuCau.TenDangNhap),
                new("Mật khẩu (bạn đã đặt)", CheMatKhau(yeuCau.MatKhau)),
                new("Vai trò", yeuCau.TenVaiTro),
                new("Trạng thái", yeuCau.TrangThaiHoatDong ? "Đang làm" : "Nghỉ làm")
            };
            if (!string.IsNullOrWhiteSpace(yeuCau.Email)) tomTat.Add(new("Email", yeuCau.Email!));
            if (!string.IsNullOrWhiteSpace(yeuCau.SoDienThoai)) tomTat.Add(new("Điện thoại", yeuCau.SoDienThoai!));
            if (!string.IsNullOrWhiteSpace(yeuCau.Cccd)) tomTat.Add(new("CCCD", yeuCau.Cccd!));
            if (yeuCau.NgaySinh.HasValue)
                tomTat.Add(new("Ngày sinh", yeuCau.NgaySinh.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)));

            var hanhDong = _khoHanhDong.Them(maNguoiDung, "tao_nhan_vien",
                $"Thêm nhân viên {yeuCau.HoTen}", tomTat, nhanVien: yeuCau);
            _banNhapDaTao.Add(hanhDong.Id);

            return new KetQuaCongCu
            {
                HanhDong = hanhDong,
                DuLieu = new JsonObject
                {
                    ["ket_qua"] = "DA_CHUAN_BI_BAN_NHAP",
                    ["ghi_chu"] = "Bản nháp đã hiện cho người dùng. Chưa có gì được ghi vào hệ thống. " +
                        "Hãy tóm tắt ngắn và nhắc người dùng bấm Xác nhận.",
                    ["ma_hanh_dong"] = hanhDong.Id
                }
            };
        }

        private static string CheMatKhau(string matKhau)
            => matKhau.Length <= 2 ? "**" : matKhau[..2] + new string('*', Math.Min(8, matKhau.Length - 2));

        public void DonBanNhapChuaDung(int maNguoiDung)
        {
            if (_banNhapDaTao.Count == 0) return;

            foreach (var id in _banNhapDaTao)
                _khoHanhDong.Xoa(maNguoiDung, id);

            _logger.LogInformation("Đã huỷ {SoBanNhap} bản nháp do người dùng dừng trợ lý (người dùng {MaNguoiDung})",
                _banNhapDaTao.Count, maNguoiDung);
            _banNhapDaTao.Clear();
        }

        // ---------------- Tiện ích ----------------

        private static JsonObject Tool(string name, string description, JsonObject properties,
            params string[] required)
        {
            var parameters = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties
            };
            if (required.Length > 0)
                parameters["required"] = new JsonArray(required.Select(x => (JsonNode)x!).ToArray());

            return new JsonObject
            {
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = parameters
            };
        }

        private static KetQuaCongCu Loi(string thongBao)
            => new() { DuLieu = new JsonObject { ["loi"] = thongBao } };

        private static KetQuaCongCu KhongCoQuyen(string hanhDong)
            => Loi($"Bạn không có quyền {hanhDong}.");

        private static string? LayChuoi(JsonObject o, string ten)
        {
            var node = o[ten];
            if (node == null) return null;
            try
            {
                var s = node.GetValue<string>();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            catch (Exception)
            {
                return node.ToJsonString().Trim('"');
            }
        }

        private static int? LayInt(JsonObject o, string ten)
        {
            var node = o[ten];
            if (node == null) return null;
            try { return node.GetValue<int>(); }
            catch (Exception)
            {
                var s = LayChuoi(o, ten);
                return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
            }
        }

        private static decimal? LayTien(JsonObject o, string ten)
        {
            var node = o[ten];
            if (node == null) return null;
            try { return node.GetValue<decimal>(); }
            catch (Exception)
            {
                var s = LayChuoi(o, ten);
                if (string.IsNullOrWhiteSpace(s)) return null;
                var so = new string(s.Where(char.IsDigit).ToArray());
                return decimal.TryParse(so, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : null;
            }
        }

        private static bool? LayBool(JsonObject o, string ten)
        {
            var node = o[ten];
            if (node == null) return null;
            try { return node.GetValue<bool>(); }
            catch (Exception)
            {
                var s = node.ToJsonString().Trim('"');
                if (bool.TryParse(s, out var b)) return b;
                if (s is "1" or "co" or "có") return true;
                if (s is "0" or "khong" or "không") return false;
                return null;
            }
        }

        private static DateOnly? LayNgay(JsonObject o, string ten)
        {
            var s = LayChuoi(o, ten);
            if (string.IsNullOrWhiteSpace(s)) return null;

            string[] dinhDang = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };
            if (DateTime.TryParseExact(s.Trim(), dinhDang, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var d))
                return DateOnly.FromDateTime(d);
            if (DateTime.TryParse(s, CultureInfo.GetCultureInfo("vi-VN"), DateTimeStyles.None, out d))
                return DateOnly.FromDateTime(d);
            return null;
        }
    }
}
