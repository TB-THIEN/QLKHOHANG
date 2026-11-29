using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Services.Interfaces;

namespace QuanLyKhoWeb.Services
{
    // Đọc tên cửa hàng + logo cho sidebar và trang đăng nhập.
    // Cache ngắn để mỗi trang không phải mở thêm truy vấn; controller xóa cache khi lưu.
    public class ThuongHieuService : IThuongHieuService
    {
        private const string KhoaCache = "thuong-hieu-cua-hang";
        private static readonly TimeSpan ThoiGianCache = TimeSpan.FromMinutes(30);

        private readonly DoAnQlkContext _context;
        private readonly IMemoryCache _cache;

        public ThuongHieuService(DoAnQlkContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        public async Task<ThuongHieu> LayAsync()
        {
            if (_cache.TryGetValue(KhoaCache, out ThuongHieu? daLuu) && daLuu != null)
                return daLuu;

            ThuongHieu thuongHieu;
            try
            {
                var ch = await _context.CauHinhCuaHangs.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.MaCauHinh == 1);
                var ten = string.IsNullOrWhiteSpace(ch?.TenCuaHang)
                    ? ThuongHieu.TenMacDinh
                    : ch!.TenCuaHang.Trim();
                var logo = string.IsNullOrWhiteSpace(ch?.DuongDanLogo) ? null : ch!.DuongDanLogo.Trim();
                thuongHieu = new ThuongHieu(ten, logo);
            }
            catch
            {
                // Trang đăng nhập không được vỡ vì lỗi DB: dùng bản mặc định.
                return ThuongHieu.MacDinh;
            }

            _cache.Set(KhoaCache, thuongHieu, ThoiGianCache);
            return thuongHieu;
        }

        public void LamMoi() => _cache.Remove(KhoaCache);
    }
}
