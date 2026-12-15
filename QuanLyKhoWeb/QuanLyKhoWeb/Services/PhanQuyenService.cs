using Dapper;
using QuanLyKhoWeb.Models.PhanQuyen;
using QuanLyKhoWeb.Services.Interfaces;
using System.Data;

namespace QuanLyKhoWeb.Services
{
    // Toàn bộ phân quyền động đọc/ghi qua Dapper để không phải mở rộng DbContext
    // cho các bảng cấu hình mới. Quyền của người dùng là hợp của vai trò chính
    // (nguoi_dung.ma_vai_tro) và các vai trò phụ (nguoi_dung_vai_tro).
    public class PhanQuyenService : IPhanQuyenService
    {
        private readonly IDbConnectionFactory _factory;

        public PhanQuyenService(IDbConnectionFactory factory) => _factory = factory;

        private const string DsVaiTroCuaNguoiDung = @"
            SELECT ma_vai_tro FROM dbo.nguoi_dung_vai_tro WHERE ma_nguoi_dung = @maNguoiDung AND la_vai_tro_chinh = 0
            UNION
            SELECT ma_vai_tro FROM dbo.nguoi_dung WHERE ma_nguoi_dung = @maNguoiDung AND deleted = 0";

        public async Task<List<string>> LayQuyenAsync(int maNguoiDung, CancellationToken ct = default)
        {
            const string sql = @"
                SELECT DISTINCT hd.ma_code
                FROM dbo.quyen_vai_tro qv
                INNER JOIN dbo.hanh_dong hd ON hd.ma_hanh_dong = qv.ma_hanh_dong AND hd.deleted = 0
                INNER JOIN dbo.chuc_nang cn ON cn.ma_chuc_nang = hd.ma_chuc_nang AND cn.deleted = 0 AND cn.hoat_dong = 1
                INNER JOIN dbo.vai_tro vt ON vt.ma_vai_tro = qv.ma_vai_tro AND vt.deleted = 0
                WHERE qv.deleted = 0 AND qv.duoc_phep = 1
                  AND EXISTS (SELECT 1 FROM dbo.nguoi_dung WHERE ma_nguoi_dung = @maNguoiDung AND deleted = 0 AND trang_thai_hoat_dong = 1)
                  AND qv.ma_vai_tro IN (" + DsVaiTroCuaNguoiDung + @")
                ORDER BY hd.ma_code";

            using var conn = _factory.CreateConnection();
            var ds = await conn.QueryAsync<string>(new CommandDefinition(
                sql, new { maNguoiDung }, cancellationToken: ct));
            return ds.ToList();
        }

        public async Task<List<MenuHienThi>> LayMenuAsync(System.Security.Claims.ClaimsPrincipal user, CancellationToken ct = default)
        {
            var quyen = user.FindAll(Authorization.QuyenNguoiDung.ClaimQuyen).Select(c => c.Value).ToList();
            if (Authorization.QuyenNguoiDung.XemPhanQuyen(user)) quyen.Add("vai_tro.xem");
            const string sql = @"
                SELECT m.ma_menu AS MaMenu,
                       m.ma_menu_cha AS MaMenuCha,
                       m.ten_menu AS TenMenu,
                       m.url AS Url,
                       m.icon AS Icon,
                       m.thu_tu AS ThuTu,
                        CASE WHEN m.ma_chuc_nang IS NULL OR cn.ma_code + '.xem' IN @quyen
                             THEN 1 ELSE 0 END AS DuocPhep
                FROM dbo.menu m
                LEFT JOIN dbo.chuc_nang cn ON cn.ma_chuc_nang = m.ma_chuc_nang AND cn.deleted = 0 AND cn.hoat_dong = 1
                WHERE m.deleted = 0 AND m.hien_thi = 1
                ORDER BY m.thu_tu, m.ma_menu";

            using var conn = _factory.CreateConnection();
            var tatCa = (await conn.QueryAsync<MenuHienThi>(new CommandDefinition(
                sql, new { quyen }, cancellationToken: ct))).ToList();

            // Chỉ giữ mục được phép; mục nhóm (url rỗng) chỉ hiện khi có ít nhất
            // một mục con được phép. Nhờ vậy menu tự co giãn theo quyền từng vai trò.
            var duocPhep = tatCa.Where(x => x.DuocPhep).ToList();
            foreach (var cha in duocPhep.Where(x => x.MaMenuCha == null).OrderBy(x => x.ThuTu).ToList())
            {
                cha.Con = duocPhep
                    .Where(x => x.MaMenuCha == cha.MaMenu)
                    .OrderBy(x => x.ThuTu)
                    .ToList();

                if (string.IsNullOrWhiteSpace(cha.Url) && cha.Con.Count == 0)
                    duocPhep.Remove(cha);
            }

            return duocPhep.Where(x => x.MaMenuCha == null).OrderBy(x => x.ThuTu).ToList();
        }

        public async Task<List<VaiTroPhanQuyen>> LayVaiTroAsync(CancellationToken ct = default)
        {
            const string sql = @"
                SELECT vt.ma_vai_tro AS MaVaiTro,
                       vt.ten_vai_tro AS TenVaiTro,
                       vt.co_quyen_huy_don AS CoQuyenHuyDon,
                       vt.giao_hang AS GiaoHang,
                        (SELECT COUNT(*) FROM dbo.nguoi_dung_vai_tro nd
                         WHERE nd.ma_vai_tro = vt.ma_vai_tro) AS SoNguoiDung,
                       (SELECT COUNT(*) FROM dbo.quyen_vai_tro qv
                         WHERE qv.ma_vai_tro = vt.ma_vai_tro
                           AND qv.deleted = 0 AND qv.duoc_phep = 1) AS SoQuyen
                FROM dbo.vai_tro vt
                WHERE vt.deleted = 0
                ORDER BY vt.ma_vai_tro";

            using var conn = _factory.CreateConnection();
            return (await conn.QueryAsync<VaiTroPhanQuyen>(new CommandDefinition(sql, cancellationToken: ct))).ToList();
        }

        public async Task<VaiTroPhanQuyen?> LayVaiTroAsync(int maVaiTro, CancellationToken ct = default)
        {
            const string sql = @"
                SELECT vt.ma_vai_tro AS MaVaiTro,
                       vt.ten_vai_tro AS TenVaiTro,
                       vt.co_quyen_huy_don AS CoQuyenHuyDon,
                       vt.giao_hang AS GiaoHang,
                        (SELECT COUNT(*) FROM dbo.nguoi_dung_vai_tro nd
                         WHERE nd.ma_vai_tro = vt.ma_vai_tro) AS SoNguoiDung,
                       (SELECT COUNT(*) FROM dbo.quyen_vai_tro qv
                         WHERE qv.ma_vai_tro = vt.ma_vai_tro
                           AND qv.deleted = 0 AND qv.duoc_phep = 1) AS SoQuyen
                FROM dbo.vai_tro vt
                WHERE vt.ma_vai_tro = @maVaiTro AND vt.deleted = 0";

            using var conn = _factory.CreateConnection();
            return await conn.QueryFirstOrDefaultAsync<VaiTroPhanQuyen>(new CommandDefinition(
                sql, new { maVaiTro }, cancellationToken: ct));
        }

        public async Task<List<ChucNangPhanQuyen>> LayMaTranQuyenAsync(int maVaiTro, CancellationToken ct = default)
        {
            const string sql = @"
                SELECT cn.ma_chuc_nang AS MaChucNang,
                       cn.ma_code AS MaCodeChucNang,
                       cn.ten_chuc_nang AS TenChucNang,
                       cn.icon AS Icon,
                       hd.ma_hanh_dong AS MaHanhDong,
                       hd.ma_code AS MaCodeHanhDong,
                       hd.ten_hanh_dong AS TenHanhDong,
                       hd.policy AS Policy,
                       CASE WHEN qv.ma_quyen IS NULL THEN 0 ELSE 1 END AS DuocPhep
                FROM dbo.chuc_nang cn
                LEFT JOIN dbo.hanh_dong hd
                       ON hd.ma_chuc_nang = cn.ma_chuc_nang AND hd.deleted = 0
                LEFT JOIN dbo.quyen_vai_tro qv
                       ON qv.ma_hanh_dong = hd.ma_hanh_dong
                      AND qv.ma_vai_tro = @maVaiTro
                      AND qv.deleted = 0 AND qv.duoc_phep = 1
                WHERE cn.deleted = 0 AND cn.hoat_dong = 1
                ORDER BY cn.thu_tu, cn.ma_chuc_nang, hd.thu_tu, hd.ma_hanh_dong";

            using var conn = _factory.CreateConnection();
            var dong = (await conn.QueryAsync<DongMaTran>(new CommandDefinition(
                sql, new { maVaiTro }, cancellationToken: ct))).ToList();

            var ketQua = new List<ChucNangPhanQuyen>();
            foreach (var nhom in dong.GroupBy(x => new
            {
                x.MaChucNang,
                x.MaCodeChucNang,
                x.TenChucNang,
                x.Icon
            }))
            {
                var cn = new ChucNangPhanQuyen
                {
                    MaChucNang = nhom.Key.MaChucNang,
                    MaCode = nhom.Key.MaCodeChucNang,
                    TenChucNang = nhom.Key.TenChucNang,
                    Icon = nhom.Key.Icon
                };

                foreach (var d in nhom.Where(x => x.MaHanhDong.HasValue))
                {
                    cn.HanhDongs.Add(new HanhDongPhanQuyen
                    {
                        MaHanhDong = d.MaHanhDong!.Value,
                        MaCode = d.MaCodeHanhDong ?? string.Empty,
                        TenHanhDong = d.TenHanhDong ?? string.Empty,
                        Policy = d.Policy,
                        DuocPhep = d.DuocPhep
                    });
                }

                ketQua.Add(cn);
            }

            return ketQua;
        }

        public async Task LuuQuyenAsync(int maVaiTro, IEnumerable<int> maHanhDongs,
            bool giaoHang, bool duocHuyDon, string? nguoiCapNhat, CancellationToken ct = default)
        {
            var ds = (maHanhDongs ?? Enumerable.Empty<int>()).Distinct().ToList();

            using var conn = _factory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            await conn.ExecuteAsync(new CommandDefinition(
                "UPDATE dbo.quyen_vai_tro SET duoc_phep = 0 WHERE ma_vai_tro = @maVaiTro AND deleted = 0",
                new { maVaiTro }, transaction: tx, cancellationToken: ct));

            if (ds.Count > 0)
            {
                await conn.ExecuteAsync(new CommandDefinition(@"
                    MERGE dbo.quyen_vai_tro AS t
                    USING (SELECT ma_hanh_dong FROM dbo.hanh_dong WHERE deleted = 0 AND ma_hanh_dong IN @ds) AS s
                    ON t.ma_vai_tro = @maVaiTro AND t.ma_hanh_dong = s.ma_hanh_dong AND t.deleted = 0
                    WHEN MATCHED THEN UPDATE SET duoc_phep = 1, updated_user = @nguoiCapNhat, updated_date = SYSDATETIME()
                    WHEN NOT MATCHED THEN INSERT (ma_vai_tro, ma_hanh_dong, duoc_phep, created_user)
                        VALUES (@maVaiTro, s.ma_hanh_dong, 1, @nguoiCapNhat);",
                    new { maVaiTro, ds, nguoiCapNhat },
                    transaction: tx, cancellationToken: ct));
            }

            // Ô tích "Được hủy đơn hàng" trên trang Phân quyền quyết định quyền don_hang.huy:
            // tick thì cấp, bỏ tick thì thu hồi (đồng bộ với tick cùng tên trong ma trận).
            if (duocHuyDon)
            {
                await conn.ExecuteAsync(new CommandDefinition(@"
                    MERGE dbo.quyen_vai_tro AS t
                    USING (SELECT ma_hanh_dong FROM dbo.hanh_dong WHERE deleted = 0 AND ma_code = 'don_hang.huy') AS s
                    ON t.ma_vai_tro = @maVaiTro AND t.ma_hanh_dong = s.ma_hanh_dong AND t.deleted = 0
                    WHEN MATCHED THEN UPDATE SET duoc_phep = 1, updated_user = @nguoiCapNhat, updated_date = SYSDATETIME()
                    WHEN NOT MATCHED THEN INSERT (ma_vai_tro, ma_hanh_dong, duoc_phep, created_user)
                        VALUES (@maVaiTro, s.ma_hanh_dong, 1, @nguoiCapNhat);",
                    new { maVaiTro, nguoiCapNhat }, transaction: tx, cancellationToken: ct));
            }
            else
            {
                await conn.ExecuteAsync(new CommandDefinition(@"
                    UPDATE dbo.quyen_vai_tro SET duoc_phep = 0, updated_user = @nguoiCapNhat, updated_date = SYSDATETIME()
                    WHERE ma_vai_tro = @maVaiTro AND deleted = 0
                      AND ma_hanh_dong IN (SELECT ma_hanh_dong FROM dbo.hanh_dong WHERE ma_code = 'don_hang.huy');",
                    new { maVaiTro, nguoiCapNhat }, transaction: tx, cancellationToken: ct));
            }

            await conn.ExecuteAsync(new CommandDefinition(@"
                UPDATE dbo.vai_tro
                SET updated_date = SYSDATETIME(), updated_user = @nguoiCapNhat,
                    giao_hang = @giaoHang,
                    co_quyen_huy_don = CASE WHEN EXISTS (
                        SELECT 1 FROM dbo.quyen_vai_tro q JOIN dbo.hanh_dong h ON h.ma_hanh_dong = q.ma_hanh_dong
                        WHERE q.ma_vai_tro = @maVaiTro AND q.deleted = 0 AND q.duoc_phep = 1 AND h.ma_code = 'don_hang.huy'
                    ) THEN 1 ELSE 0 END
                WHERE ma_vai_tro = @maVaiTro",
                new { maVaiTro, giaoHang, nguoiCapNhat }, transaction: tx, cancellationToken: ct));

            tx.Commit();
        }

        public async Task<int> TaoVaiTroAsync(string tenVaiTro, bool coQuyenHuyDon, bool giaoHang,
            string? nguoiCapNhat, CancellationToken ct = default)
        {
            using var conn = _factory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            var id = await conn.ExecuteScalarAsync<int>(new CommandDefinition(@"
                INSERT INTO dbo.vai_tro (ten_vai_tro, co_quyen_huy_don, giao_hang, ngay_tao, created_user)
                VALUES (@tenVaiTro, @coQuyenHuyDon, @giaoHang, SYSDATETIME(), @nguoiCapNhat);
                SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new { tenVaiTro, coQuyenHuyDon, giaoHang, nguoiCapNhat },
                transaction: tx, cancellationToken: ct));

            // Vai trò mới luôn thấy trang Tổng quan; các quyền khác do quản trị tick thêm.
            await conn.ExecuteAsync(new CommandDefinition(@"
                INSERT INTO dbo.quyen_vai_tro (ma_vai_tro, ma_hanh_dong, duoc_phep, created_user)
                SELECT @id, ma_hanh_dong, 1, @nguoiCapNhat
                FROM dbo.hanh_dong WHERE deleted = 0 AND (ma_code = 'tong_quan.xem'
                    OR (@coQuyenHuyDon = 1 AND ma_code IN ('don_hang.xem', 'don_hang.huy')))",
                new { id, nguoiCapNhat, coQuyenHuyDon }, transaction: tx, cancellationToken: ct));

            tx.Commit();
            return id;
        }

        public async Task<bool> XoaVaiTroAsync(int maVaiTro, CancellationToken ct = default)
        {
            using var conn = _factory.CreateConnection();
            conn.Open();
            using var tx = conn.BeginTransaction();

            var soNguoi = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
                @"SELECT COUNT(*) FROM (
                    SELECT ma_nguoi_dung FROM dbo.nguoi_dung_vai_tro WITH (UPDLOCK,HOLDLOCK) WHERE ma_vai_tro = @maVaiTro
                    UNION SELECT ma_nguoi_dung FROM dbo.nguoi_dung WITH (UPDLOCK,HOLDLOCK) WHERE ma_vai_tro = @maVaiTro
                  ) AS usersOfRole",
                new { maVaiTro }, transaction: tx, cancellationToken: ct));

            if (soNguoi > 0)
            {
                tx.Rollback();
                return false;
            }

            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM dbo.quyen_vai_tro WHERE ma_vai_tro = @maVaiTro",
                new { maVaiTro }, transaction: tx, cancellationToken: ct));
            await conn.ExecuteAsync(new CommandDefinition(
                "DELETE FROM dbo.vai_tro WHERE ma_vai_tro = @maVaiTro",
                new { maVaiTro }, transaction: tx, cancellationToken: ct));

            tx.Commit();
            return true;
        }

        public class DongMaTran
        {
            public int MaChucNang { get; set; }
            public string MaCodeChucNang { get; set; } = string.Empty;
            public string TenChucNang { get; set; } = string.Empty;
            public string? Icon { get; set; }
            public int? MaHanhDong { get; set; }
            public string? MaCodeHanhDong { get; set; }
            public string? TenHanhDong { get; set; }
            public string? Policy { get; set; }
            public bool DuocPhep { get; set; }
        }
    }
}
