using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace QuanLyKhoWeb.Data;

// EF mở kết nối nào thì gắn người dùng hiện tại vào session của kết nối đó.
// Nhờ vậy trigger audit ghi đúng tên đăng nhập cho cả EF, Dapper và SP.
public sealed class AuditConnectionInterceptor : DbConnectionInterceptor
{
    private readonly IHttpContextAccessor _http;

    public AuditConnectionInterceptor(IHttpContextAccessor http)
    {
        _http = http;
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        AuditSession.Gan(connection, AuditSession.LayNguoiDung(_http));
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        AuditSession.Gan(connection, AuditSession.LayNguoiDung(_http));
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }
}
