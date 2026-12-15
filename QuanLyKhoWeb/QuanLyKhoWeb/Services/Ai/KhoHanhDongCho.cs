using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using QuanLyKhoWeb.Services.Interfaces;
using System.Security.Cryptography;

namespace QuanLyKhoWeb.Services.Ai
{
    // Một thao tác ghi mà trợ lý đã chuẩn bị nhưng CHƯA thực hiện.
    // Người dùng phải bấm "Xác nhận" thì mới gọi service ghi dữ liệu.
    public class HanhDongCho
    {
        public string Id { get; init; } = string.Empty;
        public int MaNguoiDung { get; init; }
        public string Loai { get; init; } = string.Empty;
        public string TieuDe { get; init; } = string.Empty;

        // Dữ liệu đã được kiểm tra hợp lệ, sẵn sàng ghi khi người dùng xác nhận.
        // Mỗi loại hành động dùng đúng một trường tương ứng.
        public NhanVienTaoMoi? NhanVien { get; init; }
        public NhaCungCapTaoMoi? NhaCungCap { get; init; }
        public SanPhamTaoMoi? SanPham { get; init; }
        public PhieuNhapTaoMoi? PhieuNhap { get; init; }

        // Các dòng tóm tắt để người dùng đọc trước khi xác nhận (nhãn, giá trị).
        public List<KeyValuePair<string, string>> TomTat { get; init; } = new();

        public DateTime HetHan { get; init; }
    }

    // Giữ "hành động chờ" trong bộ nhớ đệm của tiến trình.
    // Khóa luôn gắn với mã người dùng nên người khác không thể xác nhận hộ.
    public class KhoHanhDongCho
    {
        private readonly IMemoryCache _cache;
        private readonly AiCauHinh _cauHinh;

        public KhoHanhDongCho(IMemoryCache cache, IOptions<AiCauHinh> cauHinh)
        {
            _cache = cache;
            _cauHinh = cauHinh.Value;
        }

        public HanhDongCho Them(int maNguoiDung, string loai, string tieuDe,
            IEnumerable<KeyValuePair<string, string>> tomTat,
            NhanVienTaoMoi? nhanVien = null,
            NhaCungCapTaoMoi? nhaCungCap = null,
            SanPhamTaoMoi? sanPham = null,
            PhieuNhapTaoMoi? phieuNhap = null)
        {
            // 12 byte ngẫu nhiên -> 24 ký tự hex, đủ khó đoán để không ai dò được id của người khác.
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            var han = DateTime.UtcNow.AddMinutes(Math.Max(1, _cauHinh.PhutChoXacNhan));

            var hanhDong = new HanhDongCho
            {
                Id = id,
                MaNguoiDung = maNguoiDung,
                Loai = loai,
                TieuDe = tieuDe,
                NhanVien = nhanVien,
                NhaCungCap = nhaCungCap,
                SanPham = sanPham,
                PhieuNhap = phieuNhap,
                TomTat = tomTat.ToList(),
                HetHan = han
            };

            _cache.Set(Khoa(maNguoiDung, id), hanhDong, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Math.Max(1, _cauHinh.PhutChoXacNhan))
            });
            return hanhDong;
        }

        // Khóa chung giữa các request, chỉ trong lúc lấy và xóa khỏi bộ nhớ đệm.
        private static readonly object KhoaXacNhan = new();
        public HanhDongCho? LayVaXoa(int maNguoiDung, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            lock (KhoaXacNhan)
            {
                var key = Khoa(maNguoiDung, id);
                var nhap = _cache.Get<HanhDongCho>(key);
                _cache.Remove(key);
                return nhap;
            }
        }

        // Xoá sau khi dùng để một xác nhận không thể chạy hai lần.
        public void Xoa(int maNguoiDung, string id) => LayVaXoa(maNguoiDung, id);

        private static string Khoa(int maNguoiDung, string id) => $"ai-hanh-dong:{maNguoiDung}:{id}";
    }
}
