using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;

namespace QuanLyKhoWeb.Services.Ai
{
    // Nội dung một tệp đã được máy chủ đọc thành văn bản, chờ người dùng gửi kèm câu hỏi.
    public class TaiLieuDaTai
    {
        public string Id { get; init; } = string.Empty;
        public string Ten { get; init; } = string.Empty;
        public string NoiDung { get; init; } = string.Empty;
        public bool BiCat { get; init; }
        public int SoKyTu => NoiDung.Length;
        public DateTime HetHan { get; init; }
    }

    // Giữ tạm văn bản trích từ tệp trong bộ nhớ đệm. Khóa gắn với mã người dùng nên
    // người khác không đọc được tệp của nhau kể cả khi biết id.
    public class KhoTaiLieuAi
    {
        private static readonly TimeSpan ThoiGianSong = TimeSpan.FromMinutes(20);
        private const int SoTepToiDa = 5;

        private readonly IMemoryCache _cache;

        public KhoTaiLieuAi(IMemoryCache cache) => _cache = cache;

        public TaiLieuDaTai Them(int maNguoiDung, string ten, string noiDung, bool biCat)
        {
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant();
            var hetHan = DateTime.UtcNow.Add(ThoiGianSong);

            var taiLieu = new TaiLieuDaTai
            {
                Id = id,
                Ten = ten,
                NoiDung = noiDung,
                BiCat = biCat,
                HetHan = hetHan
            };

            _cache.Set(Khoa(maNguoiDung, id), taiLieu, hetHan);
            return taiLieu;
        }

        public List<TaiLieuDaTai> LayNhieu(int maNguoiDung, IEnumerable<string>? ids)
        {
            var ketQua = new List<TaiLieuDaTai>();
            if (ids == null) return ketQua;

            foreach (var id in ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(SoTepToiDa))
            {
                var t = _cache.Get<TaiLieuDaTai>(Khoa(maNguoiDung, id.Trim()));
                if (t != null) ketQua.Add(t);
            }
            return ketQua;
        }

        public void Xoa(int maNguoiDung, string id)
            => _cache.Remove(Khoa(maNguoiDung, id));

        private static string Khoa(int maNguoiDung, string id) => $"ai-tai-lieu:{maNguoiDung}:{id}";
    }
}
