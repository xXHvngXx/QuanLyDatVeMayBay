using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace QL_DatVeMayBay.Services
{
    public interface IAuditService
    {
        Task LogAsync(
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null);
    }

    public class AuditService : IAuditService
    {
        private readonly string _connStr;
        private readonly ILogger<AuditService> _logger;
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public AuditService(IConfiguration config, ILogger<AuditService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _logger = logger;
        }

        public async Task LogAsync(
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null)
        {
            try
            {
                string? oldJson = SerializeSafe(giaTriCu);
                string? newJson = SerializeSafe(giaTriMoi);

                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                const string sql = @"
                    INSERT INTO dbo.NhatKyHeThong
                    (LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, BangTacDong, KhoaBanGhi, GiaTriCu, GiaTriMoi, DiaChiIP, NgayTao)
                    VALUES
                    (@Loai, @Ma, @Ten, @HanhDong, @Bang, @Khoa, @Cu, @Moi, @IP, GETDATE());";
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@Loai", Truncate(loaiNguoiThucHien, 15) ?? "SYSTEM");
                cmd.Parameters.AddWithValue("@Ma", (object?)Truncate(maNguoiThucHien, 30) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Ten", (object?)Truncate(tenNguoiThucHien, 120) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@HanhDong", Truncate(hanhDong, 80) ?? "UNKNOWN");
                cmd.Parameters.AddWithValue("@Bang", Truncate(bangTacDong, 60) ?? "UNKNOWN");
                cmd.Parameters.AddWithValue("@Khoa", (object?)Truncate(khoaBanGhi, 80) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Cu", (object?)oldJson ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@Moi", (object?)newJson ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@IP", (object?)Truncate(diaChiIp, 64) ?? DBNull.Value);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể ghi nhật ký hệ thống cho hành động {Action} trên {Table}", hanhDong, bangTacDong);
            }
        }

        private static string? Truncate(string? value, int maxLen)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= maxLen ? value : value[..maxLen];
        }

        private static string? SerializeSafe(object? value)
        {
            if (value == null) return null;
            if (value is string s) return s;
            return JsonSerializer.Serialize(value, JsonOpts);
        }
    }
}
