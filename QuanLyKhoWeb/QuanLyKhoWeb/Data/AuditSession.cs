using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;

namespace QuanLyKhoWeb.Data;

// Gắn tên đăng nhập đang thao tác vào SESSION_CONTEXT của kết nối SQL.
// Trigger audit trong database đọc giá trị này để ghi created_user/updated_user.
// Khi không có phiên đăng nhập (đăng nhập, quên mật khẩu...) thì dùng "system".
public static class AuditSession
{
    public const string KhoaSession = "audit_user";

    public static string LayNguoiDung(IHttpContextAccessor? http)
    {
        var user = http?.HttpContext?.User;
        var tenDangNhap = user?.FindFirst("TenDangNhap")?.Value;
        if (!string.IsNullOrWhiteSpace(tenDangNhap))
            return tenDangNhap;

        var ma = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return string.IsNullOrWhiteSpace(ma) ? "system" : $"user:{ma}";
    }

    public static void Gan(DbConnection connection, string nguoiDung)
    {
        if (connection is not SqlConnection sql || sql.State != System.Data.ConnectionState.Open)
            return;

        using var cmd = sql.CreateCommand();
        cmd.CommandText = "EXEC sp_set_session_context @key = N'audit_user', @value = @value;";
        var thamSo = cmd.CreateParameter();
        thamSo.ParameterName = "@value";
        thamSo.Value = nguoiDung;
        cmd.Parameters.Add(thamSo);
        cmd.ExecuteNonQuery();
    }
}
