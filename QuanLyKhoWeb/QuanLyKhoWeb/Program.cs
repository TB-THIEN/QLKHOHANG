using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Security.Claims;
using System.Threading.RateLimiting;
using QuanLyKhoWeb.Authorization;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Services;
using QuanLyKhoWeb.Services.Ai;
using QuanLyKhoWeb.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// Yêu cầu đăng nhập mặc định cho MỌI controller/action, trừ chỗ đánh dấu [AllowAnonymous]
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AuthorizeFilter(
        new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));

    // Property string non-nullable (vd. NhaCungCap.TenNhaCungCap) bị MVC coi là bắt buộc
    // và sinh câu báo mặc định tiếng Anh ("The TenNhaCungCap field is required.").
    // Tắt ngầm định này; các controller đã tự kiểm tra và báo lỗi tiếng Việt.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

    // Câu báo lỗi binding mặc định là tiếng Anh ("The field ... must be a number.")
    // và được render thành data-val-number nên hiện cả ở client lẫn server.
    // Đổi sang tiếng Việt cho khớp giao diện.
    var thongBaoBinding = options.ModelBindingMessageProvider;
    thongBaoBinding.SetValueMustBeANumberAccessor(
        tenTruong => $"Ô \"{tenTruong}\" phải là số.");
    thongBaoBinding.SetNonPropertyValueMustBeANumberAccessor(
        () => "Giá trị phải là số.");
    thongBaoBinding.SetValueMustNotBeNullAccessor(
        tenTruong => $"Vui lòng nhập {tenTruong}.");
    thongBaoBinding.SetAttemptedValueIsInvalidAccessor(
        (giaTri, tenTruong) => $"Giá trị \"{giaTri}\" không hợp lệ cho ô \"{tenTruong}\".");
    thongBaoBinding.SetNonPropertyAttemptedValueIsInvalidAccessor(
        giaTri => $"Giá trị \"{giaTri}\" không hợp lệ.");
    thongBaoBinding.SetUnknownValueIsInvalidAccessor(
        tenTruong => $"Giá trị của ô \"{tenTruong}\" không hợp lệ.");
    thongBaoBinding.SetNonPropertyUnknownValueIsInvalidAccessor(
        () => "Giá trị không hợp lệ.");
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuditConnectionInterceptor>();

// Mọi kết nối (EF) đều được gắn tên đăng nhập hiện tại vào SESSION_CONTEXT
// để trigger audit ghi created_user/updated_user đúng người thao tác.
builder.Services.AddDbContext<DoAnQlkContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
        .AddInterceptors(sp.GetRequiredService<AuditConnectionInterceptor>()));

builder.Services.AddScoped<QuanLyKhoWeb.Services.Interfaces.IDbConnectionFactory>(sp =>
    new SqlConnectionFactory(
        builder.Configuration.GetConnectionString("DefaultConnection")!,
        sp.GetRequiredService<IHttpContextAccessor>()));

builder.Services.AddScoped<INguoiDungService, NguoiDungService>();
builder.Services.AddScoped<IDonHangService, DonHangService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<INhanVienService, NhanVienService>();
// Phân quyền động: đọc quyền + menu theo vai trò, ghi cấu hình quyền.
builder.Services.AddScoped<IPhanQuyenService, PhanQuyenService>();
// Tên + logo cửa hàng cho sidebar / trang đăng nhập (cache ngắn trong bộ nhớ).
builder.Services.AddScoped<IThuongHieuService, ThuongHieuService>();

// Trợ lý AI: khóa API đọc từ user-secrets (Ai:ApiKey), không nằm trong appsettings.json.
builder.Services.Configure<AiCauHinh>(builder.Configuration.GetSection(AiCauHinh.SectionName));
builder.Services.AddHttpClient<GeminiClient>((sp, http) =>
{
    var cauHinh = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiCauHinh>>().Value;
    http.Timeout = TimeSpan.FromSeconds(Math.Max(10, cauHinh.TimeoutGiay));
});
builder.Services.AddScoped<KhoCongCu>();
builder.Services.AddScoped<KhoHanhDongCho>();
builder.Services.AddScoped<KhoTaiLieuAi>();
builder.Services.AddScoped<TaiLieuReader>();
builder.Services.AddScoped<IAiThucThiService, AiThucThiService>();
builder.Services.AddScoped<AiTroLy>();

// Chống dò mật khẩu / spam OTP.
// - Giới hạn theo IP ở tầng middleware (dưới đây)
// - Khóa theo tài khoản sau 5 lần sai (BaoVeDangNhap, dùng trong AccountController)
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<BaoVeDangNhap>();

// Cho phép gửi token chống giả mạo qua header để các lời gọi fetch() JSON
// (khung chat trợ lý) vẫn được ValidateAntiForgeryToken bảo vệ.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Đăng nhập: 10 lần / phút / IP
    options.AddPolicy("dangnhap", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(LayIp(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    // Gửi mã OTP: 5 lần / 5 phút / IP
    options.AddPolicy("gui-otp", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(LayIp(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        }));

    // Xác nhận OTP + đổi mật khẩu: 10 lần / 5 phút / IP
    options.AddPolicy("xac-nhan-otp", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(LayIp(httpContext), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        }));

    // Trợ lý AI: 20 lượt / 5 phút / tài khoản đăng nhập (không dùng IP vì cùng văn phòng
    // có thể chung một IP). Chưa đăng nhập thì chia theo IP để vẫn có chặn.
    options.AddPolicy("ai", httpContext =>
    {
        var nguoiDung = httpContext.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var khoa = string.IsNullOrEmpty(nguoiDung) ? "ip:" + LayIp(httpContext) : "nd:" + nguoiDung;

        return RateLimitPartition.GetFixedWindowLimiter(khoa, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        });
    });

    options.OnRejected = async (context, token) =>
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;

        var giayCho = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var cho)
            ? Math.Max(1, (int)Math.Ceiling(cho.TotalSeconds))
            : 60;
        response.Headers.RetryAfter = giayCho.ToString();

        // Nút "Gửi mã" gọi bằng fetch() nên phải trả JSON; các form khác trả trang thông báo
        if (context.HttpContext.Request.Path.StartsWithSegments("/Account/GuiMa")
            || context.HttpContext.Request.Path.StartsWithSegments("/TroLy"))
        {
            response.ContentType = "application/json; charset=utf-8";
            await response.WriteAsync(JsonSerializer.Serialize(new
            {
                thanhCong = false,
                thongBao = $"Bạn thao tác quá nhanh. Vui lòng thử lại sau {giayCho} giây."
            }), token);
            return;
        }

        var quayLai = context.HttpContext.Request.Path.StartsWithSegments("/Account/QuenMatKhau")
            ? "/Account/QuenMatKhau"
            : "/Account/DangNhap";
        response.ContentType = "text/html; charset=utf-8";
        await response.WriteAsync(TrangQuaNhieu(quayLai, giayCho), token);
    };
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/DangNhap";
        options.AccessDeniedPath = "/Account/TuChoiTruyCap";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        // Không giữ quyền cũ trong suốt phiên 8 giờ, kể cả khi xác nhận bản nháp AI.
        options.Events.OnValidatePrincipal = async ctx =>
        {
            if (QuyenNguoiDung.MaNguoiDung(ctx.Principal) is not int id ||
                ctx.Principal?.Identity is not ClaimsIdentity identity)
            {
                ctx.RejectPrincipal();
                return;
            }
            var db = ctx.HttpContext.RequestServices.GetRequiredService<DoAnQlkContext>();
            var nhanVien = await db.NguoiDungs
                .Where(n => n.MaNguoiDung == id && n.TrangThaiHoatDong == true)
                .Select(n => new { n.MaVaiTroNavigation.TenVaiTro, n.MaVaiTroNavigation.GiaoHang, n.PhaiDoiMatKhau })
                .SingleOrDefaultAsync(ctx.HttpContext.RequestAborted);
            if (nhanVien == null)
            {
                ctx.RejectPrincipal();
                return;
            }
            // Phạm vi đơn giao cũng phải thay đổi ngay khi đổi vai trò.
            void CapNhat(string loai, string giaTri)
            {
                var cu = identity.FindFirst(loai);
                if (cu?.Value == giaTri) return;
                if (cu != null) identity.RemoveClaim(cu);
                identity.AddClaim(new Claim(loai, giaTri));
                ctx.ShouldRenew = true;
            }
            CapNhat("VaiTro", nhanVien.TenVaiTro);
            CapNhat("GiaoHang", nhanVien.GiaoHang.ToString());
            CapNhat("PhaiDoiMatKhau", nhanVien.PhaiDoiMatKhau.ToString());
            var service = ctx.HttpContext.RequestServices.GetRequiredService<IPhanQuyenService>();
            var quyen = await service.LayQuyenAsync(id, ctx.HttpContext.RequestAborted);
            if (!quyen.ToHashSet().SetEquals(identity.FindAll(QuyenNguoiDung.ClaimQuyen).Select(c => c.Value)))
            {
                foreach (var claim in identity.FindAll(QuyenNguoiDung.ClaimQuyen).ToList())
                    identity.RemoveClaim(claim);
                identity.AddClaims(quyen.Select(q => new Claim(QuyenNguoiDung.ClaimQuyen, q)));
                ctx.ShouldRenew = true;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Mọi endpoint không ghi rõ [AllowAnonymous]/[Authorize] đều phải đăng nhập.
    // Đây là lớp chặn thứ hai bên cạnh AuthorizeFilter toàn cục, để API JSON
    // (fetch) cũng không thể truy cập khi thiếu cookie xác thực.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    // Mỗi nhóm trang một policy riêng, cùng gọi về Authorization/QuyenNguoiDung
    // để controller và view luôn khớp nhau.
    void ThemPolicy(string ten, Func<System.Security.Claims.ClaimsPrincipal, bool> kiemTra)
        => options.AddPolicy(ten, policy => policy.RequireAuthenticatedUser().RequireAssertion(ctx => kiemTra(ctx.User)));

    ThemPolicy("XemTongQuan", u => QuyenNguoiDung.CoQuyen(u, "tong_quan.xem"));
    ThemPolicy("XemNhaCungCap", u => QuyenNguoiDung.CoQuyen(u, "nha_cung_cap.xem"));
    ThemPolicy("XemKhuHang", u => QuyenNguoiDung.CoQuyen(u, "khu_hang.xem"));
    ThemPolicy("XemDonHang", u => QuyenNguoiDung.CoQuyen(u, "don_hang.xem"));
    ThemPolicy("XemSanPham", u => QuyenNguoiDung.CoQuyen(u, "san_pham.xem"));
    ThemPolicy("XemTonKho", QuyenNguoiDung.XemTonKho);
    ThemPolicy("XemKhuyenMai", u => QuyenNguoiDung.CoQuyen(u, "khuyen_mai.xem"));
    ThemPolicy("XemCauHinhCuaHang", u => QuyenNguoiDung.CoQuyen(u, "cau_hinh.xem"));
    ThemPolicy("InChungTu", QuyenNguoiDung.InChungTu);

    // Danh sách nhân viên: quyền nhan_vien.xem (mặc định Quản lý).
    ThemPolicy("XemNhanVien", QuyenNguoiDung.QuanLyNhanVien);
    ThemPolicy("SuaNhanVien", QuyenNguoiDung.SuaNhanVien);
    // Phân quyền động
    ThemPolicy("XemPhanQuyen", QuyenNguoiDung.XemPhanQuyen);
    ThemPolicy("PhanQuyen", QuyenNguoiDung.PhanQuyen);
    ThemPolicy("QuanTriHeThong", QuyenNguoiDung.QuanTriHeThong);
    // Trợ lý AI: dùng được theo quyền ai.su_dung; từng công cụ kiểm tra thêm.
    ThemPolicy("DungTroLyAi", QuyenNguoiDung.DungTroLyAi);
    ThemPolicy("AiTraCuu", QuyenNguoiDung.AiTraCuu);
    ThemPolicy("AiTaoPhieuNhap", QuyenNguoiDung.AiTaoPhieuNhap);
    ThemPolicy("AiTaoNhaCungCap", QuyenNguoiDung.AiTaoNhaCungCap);
    ThemPolicy("AiTaoSanPham", QuyenNguoiDung.AiTaoSanPham);
    ThemPolicy("AiTaoNhanVien", QuyenNguoiDung.AiTaoNhanVien);
    ThemPolicy("AiXuatBaoCao", QuyenNguoiDung.AiXuatBaoCao);
    // Báo cáo: Quản lý + Nhân viên bán hàng
    ThemPolicy("XemBaoCao", QuyenNguoiDung.XemBaoCao);
    ThemPolicy("XuatBaoCao", QuyenNguoiDung.XuatBaoCao);
    // Báo cáo tồn kho/phiếu nhập: Quản lý + Nhân viên kho
    ThemPolicy("XuatBaoCaoTonKho", QuyenNguoiDung.XuatBaoCaoTonKho);
    // Đơn hàng: Quản lý + Nhân viên bán hàng được tạo/hủy
    ThemPolicy("SuaDonHang", QuyenNguoiDung.SuaDonHang);
    // Khuyến mãi: Quản lý + Nhân viên bán hàng
    ThemPolicy("SuaKhuyenMai", QuyenNguoiDung.SuaKhuyenMai);
    // Nhà cung cấp: chỉ Quản lý
    ThemPolicy("SuaNhaCungCap", QuyenNguoiDung.SuaNhaCungCap);
    // Sản phẩm / Khu hàng: Quản lý + Nhân viên kho + Nhân viên bán hàng
    ThemPolicy("SuaSanPham", QuyenNguoiDung.SuaSanPham);
    ThemPolicy("SuaKhuHang", QuyenNguoiDung.SuaKhuHang);
    // Nhập kho (phiếu nhập, quét mã): Quản lý + Nhân viên kho
    ThemPolicy("DuocNhapKho", QuyenNguoiDung.NhapKho);
    // Vận chuyển: gán nhân viên giao / xóa vận đơn
    ThemPolicy("SuaVanChuyen", QuyenNguoiDung.SuaVanChuyen);
    // Xác nhận đã giao: Quản lý + Nhân viên bán hàng + Nhân viên giao hàng
    ThemPolicy("DuocXacNhanGiao", QuyenNguoiDung.XacNhanGiao);
    // Hủy đơn: quyền don_hang.huy
    ThemPolicy("DuocHuyDon", QuyenNguoiDung.HuyDon);
    // Trả hàng: Quản lý + Nhân viên bán hàng
    ThemPolicy("DuocTraHang", QuyenNguoiDung.TraHang);
    // Cấu hình cửa hàng (thông tin người bán trên hóa đơn): chỉ Quản lý
    ThemPolicy("SuaCauHinhCuaHang", QuyenNguoiDung.SuaCauHinhCuaHang);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Gắn header bảo mật (CSP, nosniff, chống nhúng frame...) cho mọi response.
app.UseMiddleware<QuanLyKhoWeb.Middlewares.SecurityHeadersMiddleware>();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Bắt buộc đổi mật khẩu lần đầu trước khi dùng mọi chức năng khác.
// Đặt sau UseStaticFiles nên file tĩnh không bị chặn.
app.UseMiddleware<QuanLyKhoWeb.Middlewares.BatBuocDoiMatKhauMiddleware>();

// Manifest dùng tên cửa hàng như trang đăng nhập. Các URL tính từ thư mục chứa manifest.
app.MapGet("/manifest.webmanifest", async (IThuongHieuService dichVu) =>
{
    var thuongHieu = await dichVu.LayAsync();
    return Results.Json(new
    {
        id = "./",
        name = thuongHieu.TenCuaHang,
        short_name = thuongHieu.TenCuaHang,
        lang = "vi",
        start_url = "./",
        scope = "./",
        display = "standalone",
        theme_color = "#1C7ED6",
        background_color = "#F2F7FC",
        icons = new[]
        {
            new { src = "images/pwa/kho-192.png", sizes = "192x192", type = "image/png", purpose = "any" },
            new { src = "images/pwa/kho-512.png", sizes = "512x512", type = "image/png", purpose = "any" },
            new { src = "images/pwa/kho-512-maskable.png", sizes = "512x512", type = "image/png", purpose = "maskable" }
        }
    }, contentType: "application/manifest+json");
}).AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=DangNhap}/{id?}");

app.Run();

// IP dùng để chia "xô" giới hạn request. Khi chạy sau reverse proxy/load balancer
// cần bật ForwardedHeaders để lấy đúng IP người dùng.
static string LayIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "khong-ro-ip";

static string TrangQuaNhieu(string quayLai, int giayCho) => $"""
    <!DOCTYPE html>
    <html lang="vi">
    <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Quá nhiều yêu cầu</title>
    </head>
    <body style="font-family:system-ui,'Segoe UI',sans-serif;max-width:520px;margin:80px auto;padding:0 20px;line-height:1.6;color:#1f2933">
        <h1 style="font-size:20px;margin-bottom:8px">Bạn thao tác quá nhiều lần</h1>
        <p>Vì lý do an toàn, vui lòng thử lại sau <b>{giayCho} giây</b>.</p>
        <p><a href="{quayLai}" style="color:#0b6bcb">Quay lại</a></p>
    </body>
    </html>
    """;
