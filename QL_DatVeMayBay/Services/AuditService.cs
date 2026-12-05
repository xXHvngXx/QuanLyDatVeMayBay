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
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB");

        Task LogCriticalAsync(
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB");

        Task LogInTransactionAsync(
            SqlConnection conn,
            SqlTransaction? tx,
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB");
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
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB")
        {
            try
            {
                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                await LogInTransactionAsync(conn, null, loaiNguoiThucHien, maNguoiThucHien, tenNguoiThucHien,
                    hanhDong, bangTacDong, khoaBanGhi, giaTriCu, giaTriMoi, diaChiIp, actorRole, reason, result, correlationId, source);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể ghi nhật ký hệ thống cho hành động {Action} trên {Table}", hanhDong, bangTacDong);
            }
        }

        public async Task LogCriticalAsync(
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB")
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            await LogInTransactionAsync(conn, null, loaiNguoiThucHien, maNguoiThucHien, tenNguoiThucHien,
                hanhDong, bangTacDong, khoaBanGhi, giaTriCu, giaTriMoi, diaChiIp, actorRole, reason, result, correlationId, source);
        }

        public async Task LogInTransactionAsync(
            SqlConnection conn,
            SqlTransaction? tx,
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string? tenNguoiThucHien,
            string hanhDong,
            string bangTacDong,
            string? khoaBanGhi,
            object? giaTriCu = null,
            object? giaTriMoi = null,
            string? diaChiIp = null,
            string? actorRole = null,
            string? reason = null,
            string result = "SUCCESS",
            string? correlationId = null,
            string source = "WEB")
        {
            string? oldJson = SerializeSafe(giaTriCu);
            string? newJson = SerializeSafe(giaTriMoi);

            const string sql = @"
                INSERT INTO dbo.NhatKyHeThong
                (LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, BangTacDong, KhoaBanGhi,
                 GiaTriCu, GiaTriMoi, DiaChiIP, NgayTao, ActorRole, Result, Reason, CorrelationId, Source, OccurredAtUtc)
                VALUES
                (@Loai, @Ma, @Ten, @HanhDong, @Bang, @Khoa,
                 @Cu, @Moi, @IP, GETDATE(), @Role, @Result, @Reason, @CorrId, @Source, SYSUTCDATETIME());";
            using var cmd = new SqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiThucHien);
            cmd.Parameters.AddWithValue("@Ma", (object?)maNguoiThucHien ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Ten", (object?)tenNguoiThucHien ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@HanhDong", hanhDong);
            cmd.Parameters.AddWithValue("@Bang", bangTacDong);
            cmd.Parameters.AddWithValue("@Khoa", (object?)khoaBanGhi ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Cu", (object?)oldJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Moi", (object?)newJson ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IP", (object?)diaChiIp ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Role", (object?)actorRole ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Result", (object?)result ?? "SUCCESS");
            cmd.Parameters.AddWithValue("@Reason", (object?)reason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CorrId", (object?)correlationId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Source", (object?)source ?? "WEB");
            await cmd.ExecuteNonQueryAsync();
        }

        private static string? SerializeSafe(object? value)
        {
            if (value == null) return null;
            if (value is string s) return s;
            return JsonSerializer.Serialize(value, JsonOpts);
        }
    }
}
