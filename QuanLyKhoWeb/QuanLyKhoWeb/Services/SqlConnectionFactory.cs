using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using QuanLyKhoWeb.Data;
using QuanLyKhoWeb.Services.Interfaces;

namespace QuanLyKhoWeb.Services
{
    public class SqlConnectionFactory : IDbConnectionFactory
    {
        private readonly string _connectionString;
        private readonly IHttpContextAccessor _http;

        public SqlConnectionFactory(string connectionString, IHttpContextAccessor http)
        {
            _connectionString = connectionString;
            _http = http;
        }

        public IDbConnection CreateConnection()
        {
            var conn = new SqlConnection(_connectionString);

            // Dapper mở kết nối sau khi nhận từ factory. Gắn người dùng hiện tại
            // ngay khi kết nối mở để trigger audit ghi đúng tên đăng nhập.
            conn.StateChange += (_, e) =>
            {
                if (e.CurrentState == ConnectionState.Open)
                    AuditSession.Gan(conn, AuditSession.LayNguoiDung(_http));
            };

            return conn;
        }
    }
}
