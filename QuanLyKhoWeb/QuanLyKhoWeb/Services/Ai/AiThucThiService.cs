using Dapper;
using Microsoft.Data.SqlClient;
using QuanLyKhoWeb.Services.Interfaces;
using System.Data;

namespace QuanLyKhoWeb.Services.Ai
{
    // Ghi dữ liệu thật từ bản nháp AI. Mọi phương thức đều kiểm tra lại dữ liệu
    // ở thời điểm xác nhận, không tin các giá trị đã lưu trong bộ nhớ đệm.
    public class AiThucThiService : IAiThucThiService
    {
        private readonly IDbConnectionFactory _factory;
        private readonly ILogger<AiThucThiService> _logger;

        public AiThucThiService(IDbConnectionFactory factory, ILogger<AiThucThiService> logger)
        {
            _factory = factory;
            _logger = logger;
        }

        public async Task<(bool ThanhCong, string? Loi, string? Ma)> TaoNhaCungCapAsync(
            NhaCungCapTaoMoi yeuCau, string? nguoiTao, CancellationToken ct = default)
        {
            var ten = (yeuCau.Ten ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(ten))
                return (false, "Tên nhà cung cấp không được để trống.", null);

            var email = string.IsNullOrWhiteSpace(yeuCau.Email) ? null : yeuCau.Email.Trim();
            if (email != null && !LaEmailHopLe(email))
                return (false, "Email nhà cung cấp không đúng định dạng.", null);

            try
            {
                using var conn = _factory.CreateConnection();
                conn.Open();

                var trungTen = await conn.ExecuteScalarAsync<int?>(
                    "SELECT TOP 1 ma_nha_cung_cap FROM nha_cung_cap WHERE ten_nha_cung_cap = @ten AND deleted = 0",
                    new { ten });
                if (trungTen.HasValue)
                    return (false, $"Nhà cung cấp \"{ten}\" đã tồn tại (mã {trungTen}).", null);

                if (email != null)
                {
                    var trungEmail = await conn.ExecuteScalarAsync<int?>(
                        "SELECT TOP 1 ma_nha_cung_cap FROM nha_cung_cap WHERE email = @email AND deleted = 0",
                        new { email });
                    if (trungEmail.HasValue)
                        return (false, "Email này đã được nhà cung cấp khác sử dụng.", null);
                }

                var maCode = await SinhMaNhaCungCapAsync(conn);
                await conn.ExecuteAsync(@"
                    INSERT INTO dbo.nha_cung_cap
                        (ma_code_ncc, ten_nha_cung_cap, so_dien_thoai, dia_chi,
                         trang_thai_hoat_dong, ngay_tao, email, created_user)
                    VALUES
                        (@maCode, @ten, @soDienThoai, @diaChi, 1, SYSDATETIME(), @email, @nguoiTao)",
                    new
                    {
                        maCode,
                        ten,
                        soDienThoai = ChuoiRongThanhNull(yeuCau.SoDienThoai),
                        diaChi = ChuoiRongThanhNull(yeuCau.DiaChi),
                        email,
                        nguoiTao
                    });

                return (true, null, maCode);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                _logger.LogWarning(ex, "Trùng khóa khi tạo nhà cung cấp bằng AI");
                return (false, "Nhà cung cấp bị trùng mã hoặc email. Vui lòng thử lại.", null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi tạo nhà cung cấp bằng AI");
                return (false, "Không tạo được nhà cung cấp do lỗi hệ thống.", null);
            }
        }

        public async Task<(bool ThanhCong, string? Loi, int MaSku, string? MaCode)> TaoSanPhamAsync(
            SanPhamTaoMoi yeuCau, int? maNguoiThucHien, CancellationToken ct = default)
        {
            var ten = (yeuCau.Ten ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(ten))
                return (false, "Tên sản phẩm không được để trống.", 0, null);
            if (yeuCau.GiaBan < 0 || yeuCau.GiaVon < 0)
                return (false, "Giá bán và giá vốn phải lớn hơn hoặc bằng 0.", 0, null);
            if (yeuCau.GiaVon > yeuCau.GiaBan)
                return (false, "Giá vốn không được lớn hơn giá bán.", 0, null);

            try
            {
                using var conn = _factory.CreateConnection();
                conn.Open();

                var row = await TaoSanPhamTrongKetNoiAsync(conn, null, yeuCau, maNguoiThucHien);
                if (row == null)
                    return (false, "Không tạo được sản phẩm.", 0, null);

                int maSku = (int)row.ma_sku;
                string maCode = (string)row.ma_code_sku;
                return (true, null, maSku, maCode);
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "Lỗi SQL khi tạo sản phẩm bằng AI");
                return (false, $"Không tạo được sản phẩm: {ex.Message}", 0, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi tạo sản phẩm bằng AI");
                return (false, "Không tạo được sản phẩm do lỗi hệ thống.", 0, null);
            }
        }

        public async Task<(bool ThanhCong, string? Loi, int MaPhieu, string? MaCode)> TaoPhieuNhapAsync(
            PhieuNhapTaoMoi yeuCau, int? maNguoiTao, string? nguoiTao,
            CancellationToken ct = default)
        {
            if (yeuCau.Dongs.Count == 0)
                return (false, "Phiếu nhập chưa có dòng hàng nào.", 0, null);
            if (yeuCau.Dongs.Any(d => d.SoLuong <= 0))
                return (false, "Mỗi dòng hàng phải có số lượng lớn hơn 0.", 0, null);

            try
            {
                using var conn = _factory.CreateConnection();
                conn.Open();

                // Cùng giao dịch để không sót SKU hoặc nhà cung cấp khi ghi phiếu bị lỗi.
                using var tx = conn.BeginTransaction();
                foreach (var dong in yeuCau.Dongs.Where(d => d.SanPhamMoi != null && d.MaSku == null))
                {
                    ct.ThrowIfCancellationRequested();
                    var row = await TaoSanPhamTrongKetNoiAsync(conn, tx, dong.SanPhamMoi!, maNguoiTao);
                    if (row == null)
                        return (false, $"Không tạo được sản phẩm {dong.TenSanPham}.", 0, null);

                    dong.MaSku = (int)row.ma_sku;
                    dong.DonGia = (decimal)row.gia_von;
                    dong.GiaBan = (decimal)row.gia_tien;
                    dong.TenSanPham = (string)row.ten_san_pham;
                }

                if (yeuCau.Dongs.Any(d => d.MaSku == null))
                    return (false, "Có dòng hàng chưa xác định được sản phẩm.", 0, null);

                int? maNcc = yeuCau.MaNhaCungCap;
                if (maNcc == null && yeuCau.NhaCungCapMoi != null)
                {
                    var tenNcc = yeuCau.NhaCungCapMoi.Ten.Trim();
                    var emailNcc = ChuoiRongThanhNull(yeuCau.NhaCungCapMoi.Email);
                    if (emailNcc != null && !LaEmailHopLe(emailNcc))
                        return (false, "Email nhà cung cấp không đúng định dạng.", 0, null);
                    if (await conn.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM dbo.nha_cung_cap WITH (UPDLOCK,HOLDLOCK)
                        WHERE deleted = 0 AND (ten_nha_cung_cap = @tenNcc OR email = @emailNcc)", new { tenNcc, emailNcc }, tx) > 0)
                        return (false, "Nhà cung cấp đã tồn tại. Hãy lập lại phiếu với nhà cung cấp có sẵn.", 0, null);
                    var maCodeNcc = await SinhMaNhaCungCapAsync(conn, tx);
                    maNcc = await conn.ExecuteScalarAsync<int>(@"
                        INSERT INTO dbo.nha_cung_cap
                            (ma_code_ncc, ten_nha_cung_cap, so_dien_thoai, dia_chi,
                             trang_thai_hoat_dong, ngay_tao, email, created_user)
                        VALUES
                            (@maCodeNcc, @tenNcc, @soDienThoai, @diaChi, 1, SYSDATETIME(), @emailNcc, @nguoiTao);
                        SELECT CAST(SCOPE_IDENTITY() AS INT);",
                        new
                        {
                            maCodeNcc,
                            tenNcc,
                            soDienThoai = ChuoiRongThanhNull(yeuCau.NhaCungCapMoi.SoDienThoai),
                            diaChi = ChuoiRongThanhNull(yeuCau.NhaCungCapMoi.DiaChi),
                            emailNcc,
                            nguoiTao
                        }, tx);
                }
                else if (maNcc == null || await conn.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM dbo.nha_cung_cap
                    WHERE ma_nha_cung_cap = @maNcc AND deleted = 0 AND trang_thai_hoat_dong = 1", new { maNcc }, tx) == 0)
                {
                    tx.Rollback();
                    return (false, "Phiếu nhập phải có nhà cung cấp.", 0, null);
                }

                var maCodePhieu = await SinhMaPhieuAsync(conn, tx, yeuCau.NgayNhap);
                var maPhieu = await conn.ExecuteScalarAsync<int>(@"
                    INSERT INTO dbo.phieu_nhap_kho
                        (ma_code_phieu_nhap, ma_nha_cung_cap, nguoi_tao, ngay_nhap, trang_thai,
                         ghi_chu, ngay_tao, tong_tien_hang, created_user)
                    VALUES
                        (@maCodePhieu, @maNcc, @maNguoiTao, @ngayNhap, 'PENDING',
                         @ghiChu, SYSDATETIME(), 0, @nguoiTao);
                    SELECT CAST(SCOPE_IDENTITY() AS INT);",
                    new
                    {
                        maCodePhieu,
                        maNcc,
                        maNguoiTao,
                        ngayNhap = yeuCau.NgayNhap,
                        ghiChu = ChuoiRongThanhNull(yeuCau.GhiChu),
                        nguoiTao
                    }, tx);

                foreach (var dong in yeuCau.Dongs)
                {
                    // Giá vốn luôn lấy lại từ SKU tại thời điểm xác nhận, không tin bản nháp.
                    var sku = await conn.QueryFirstOrDefaultAsync<SkuGia>(
                        "SELECT gia_von AS GiaVon, gia_tien AS GiaTien FROM dbo.san_pham_sku WHERE ma_sku = @maSku AND deleted = 0",
                        new { maSku = dong.MaSku }, tx);
                    if (sku == null)
                    {
                        tx.Rollback();
                        return (false, $"Không tìm thấy sản phẩm có mã SKU {dong.MaSku} để nhập kho.", 0, null);
                    }

                    var giaVon = sku.GiaVon;
                    var giaBan = dong.GiaBan > 0 ? dong.GiaBan : sku.GiaTien;
                    if (giaVon != dong.DonGia || giaBan < giaVon)
                        return (false, "Giá vốn đã thay đổi hoặc giá bán thấp hơn giá vốn. Hãy lập lại bản nháp.", 0, null);

                    // Giá bán do người dùng sửa trong phiếu thì cập nhật lại cho sản phẩm.
                    if (giaBan != sku.GiaTien)
                    {
                        await conn.ExecuteAsync(
                            "UPDATE dbo.san_pham_sku SET gia_tien = @giaBan WHERE ma_sku = @maSku",
                            new { giaBan, maSku = dong.MaSku }, tx);
                    }

                    await conn.ExecuteAsync(@"
                        INSERT INTO dbo.chi_tiet_phieu_nhap_kho
                            (ma_phieu_nhap, ma_sku, so_luong_ke_hoach, so_luong_thuc_nhan, don_gia_nhap)
                        VALUES
                            (@maPhieu, @maSku, @soLuong, @soLuong, @giaVon)",
                        new { maPhieu, maSku = dong.MaSku, soLuong = dong.SoLuong, giaVon }, tx);
                }

                tx.Commit();
                return (true, null, maPhieu, maCodePhieu);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                _logger.LogWarning(ex, "Trùng khóa khi tạo phiếu nhập bằng AI");
                return (false, "Dữ liệu bị trùng mã. Vui lòng thử lại.", 0, null);
            }
            catch (SqlException ex)
            {
                _logger.LogWarning(ex, "Lỗi SQL khi tạo phiếu nhập bằng AI");
                return (false, $"Không tạo được phiếu nhập: {ex.Message}", 0, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi tạo phiếu nhập bằng AI");
                return (false, "Không tạo được phiếu nhập do lỗi hệ thống.", 0, null);
            }
        }

        private static async Task<dynamic?> TaoSanPhamTrongKetNoiAsync(
            IDbConnection conn, IDbTransaction? tx, SanPhamTaoMoi sp, int? maNguoiThucHien)
        {
            var p = new DynamicParameters();
            p.Add("@ten_san_pham", sp.Ten.Trim());
            p.Add("@gia_tien", sp.GiaBan);
            p.Add("@so_luong", 0);
            p.Add("@danh_muc", ChuoiRongThanhNull(sp.DanhMuc) ?? "Hàng nhập");
            p.Add("@nhan_hieu", ChuoiRongThanhNull(sp.NhanHieu));
            p.Add("@loai_san_pham", ChuoiRongThanhNull(sp.LoaiSanPham) ?? "Hàng nhập");
            p.Add("@chat_lieu", string.IsNullOrWhiteSpace(sp.ChatLieu) ? "Tổng hợp" : sp.ChatLieu);
            p.Add("@mau_sac", string.IsNullOrWhiteSpace(sp.MauSac) ? "Nhiều màu" : sp.MauSac);
            p.Add("@mo_ta", ChuoiRongThanhNull(sp.MoTa));
            p.Add("@duong_dan_hinh_anh", null);
            p.Add("@ngay_lo_hang", sp.NgayLoHang.ToDateTime(TimeOnly.MinValue));
            p.Add("@ma_nguoi_thuc_hien", maNguoiThucHien);
            p.Add("@gia_von", sp.GiaVon);

            return await conn.QueryFirstOrDefaultAsync<dynamic>(
                "sp_TaoSanPham", p, tx, commandType: CommandType.StoredProcedure);
        }

        private static async Task<string> SinhMaNhaCungCapAsync(IDbConnection conn, IDbTransaction? tx = null)
        {
            var ds = (await conn.QueryAsync<string>(
                "SELECT ma_code_ncc FROM dbo.nha_cung_cap", transaction: tx)).ToList();
            var max = 0;
            foreach (var ma in ds)
            {
                var so = ma?.Split('-').LastOrDefault();
                if (int.TryParse(so, out var n) && n > max) max = n;
            }

            var tiep = max + 1;
            string maMoi;
            do { maMoi = $"NCC-{tiep:000}"; tiep++; } while (ds.Any(x => string.Equals(x, maMoi, StringComparison.OrdinalIgnoreCase)));
            return maMoi;
        }

        private static async Task<string> SinhMaPhieuAsync(IDbConnection conn, IDbTransaction tx, DateTime ngay)
        {
            var prefix = $"PN-{ngay:yyyyMMdd}-";
            var ds = (await conn.QueryAsync<string>(
                "SELECT ma_code_phieu_nhap FROM dbo.phieu_nhap_kho WHERE ma_code_phieu_nhap LIKE @p",
                new { p = prefix + "%" }, tx)).ToList();

            var max = 0;
            foreach (var ma in ds)
            {
                var so = ma?.Split('-').LastOrDefault();
                if (int.TryParse(so, out var n) && n > max) max = n;
            }
            return prefix + (max + 1).ToString("000");
        }

        private static bool LaEmailHopLe(string email)
        {
            if (email.Contains(' ') || email.Count(c => c == '@') != 1) return false;
            var phan = email.Split('@');
            return phan[0].Length > 0 && phan[1].Contains('.')
                && !phan[1].StartsWith('.') && !phan[1].EndsWith('.');
        }

        private static string? ChuoiRongThanhNull(string? s)
            => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private class SkuGia
        {
            public decimal GiaVon { get; set; }
            public decimal GiaTien { get; set; }
        }
    }
}
