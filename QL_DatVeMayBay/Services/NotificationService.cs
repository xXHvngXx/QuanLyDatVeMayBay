using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;

namespace QL_DatVeMayBay.Services
{
    public record NotificationItem(
        long MaThongBao,
        string LoaiNguoiNhan,
        string MaNguoiNhan,
        string LoaiThongBao,
        string TieuDe,
        string NoiDung,
        string? DuongDan,
        string? MaThamChieu,
        string MucDo,
        bool DaDoc,
        DateTime NgayTao);

    public interface INotificationService
    {
        Task<long> GuiAsync(
            string loaiNguoiNhan,
            string maNguoiNhan,
            string loaiThongBao,
            string tieuDe,
            string noiDung,
            string? duongDan = null,
            string? maThamChieu = null,
            string mucDo = "Thông tin",
            bool guiEmail = false,
            string? emailOverride = null);

        Task GuiChoVaiTroAsync(
            int roleId,
            string loaiThongBao,
            string tieuDe,
            string noiDung,
            string? duongDan = null,
            string? maThamChieu = null,
            string mucDo = "Thông tin",
            bool chiTruongNhom = false);

        Task<int> DemChuaDocAsync(string loaiNguoiNhan, string maNguoiNhan);
        Task<List<NotificationItem>> LayGanNhatAsync(string loaiNguoiNhan, string maNguoiNhan, int top = 10, bool? chiChuaDoc = null, string? mucDo = null);
        Task DanhDauDaDocAsync(long maThongBao, string loaiNguoiNhan, string maNguoiNhan);
        Task DanhDauTatCaDaDocAsync(string loaiNguoiNhan, string maNguoiNhan);
        Task XoaAsync(long maThongBao, string loaiNguoiNhan, string maNguoiNhan);
    }

    public class NotificationService : INotificationService
    {
        private readonly string _connStr;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(
            IConfiguration config,
            IHubContext<NotificationHub> hubContext,
            ILogger<NotificationService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task<long> GuiAsync(
            string loaiNguoiNhan,
            string maNguoiNhan,
            string loaiThongBao,
            string tieuDe,
            string noiDung,
            string? duongDan = null,
            string? maThamChieu = null,
            string mucDo = "Thông tin",
            bool guiEmail = false,
            string? emailOverride = null)
        {
            if (string.IsNullOrWhiteSpace(maNguoiNhan)) return 0;

            string safeMucDo = mucDo is "Thông tin" or "Cảnh báo" or "Khẩn" ? mucDo : "Thông tin";
            long newId = 0;

            try
            {
                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                const string sql = @"
                    INSERT INTO dbo.ThongBao
                    (LoaiNguoiNhan, MaNguoiNhan, LoaiThongBao, TieuDe, NoiDung, DuongDan, MaThamChieu, MucDo, DaDoc, NgayTao)
                    OUTPUT INSERTED.MaThongBao
                    VALUES
                    (@LoaiNN, @MaNN, @LoaiTB, @TieuDe, @NoiDung, @DuongDan, @MaTC, @MucDo, 0, GETDATE());";
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@LoaiNN", loaiNguoiNhan);
                cmd.Parameters.AddWithValue("@MaNN", maNguoiNhan);
                cmd.Parameters.AddWithValue("@LoaiTB", loaiThongBao);
                cmd.Parameters.AddWithValue("@TieuDe", tieuDe);
                cmd.Parameters.AddWithValue("@NoiDung", noiDung);
                cmd.Parameters.AddWithValue("@DuongDan", (object?)duongDan ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@MaTC", (object?)maThamChieu ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@MucDo", safeMucDo);
                newId = Convert.ToInt64(await cmd.ExecuteScalarAsync());

                // Đẩy realtime qua NotificationHub
                int unreadCount = await DemChuaDocAsync(loaiNguoiNhan, maNguoiNhan);
                await _hubContext.Clients.Group($"USER_{loaiNguoiNhan}_{maNguoiNhan}").SendAsync("ReceiveNotification", new
                {
                    maThongBao = newId,
                    loaiThongBao,
                    tieuDe,
                    noiDung,
                    duongDan = duongDan ?? "/ThongBao",
                    maThamChieu,
                    mucDo = safeMucDo,
                    ngayTao = DateTime.Now.ToString("HH:mm dd/MM/yyyy"),
                    unreadCount
                });


            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi gửi thông báo cho {Type}:{Id}", loaiNguoiNhan, maNguoiNhan);
            }

            return newId;
        }

        public async Task GuiChoVaiTroAsync(
            int roleId,
            string loaiThongBao,
            string tieuDe,
            string noiDung,
            string? duongDan = null,
            string? maThamChieu = null,
            string mucDo = "Thông tin",
            bool chiTruongNhom = false)
        {
            try
            {
                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                string sql = chiTruongNhom
                    ? "SELECT MaNV FROM dbo.NhanVien WHERE TrangThai = 1 AND (RoleID = 1 OR (RoleID = @Role AND LaTruongNhom = 1))"
                    : "SELECT MaNV FROM dbo.NhanVien WHERE TrangThai = 1 AND RoleID = @Role";
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@Role", roleId);
                var ids = new List<string>();
                using (var rd = await cmd.ExecuteReaderAsync())
                {
                    while (await rd.ReadAsync()) ids.Add(rd.GetString(0));
                }
                foreach (var nvId in ids.Distinct())
                {
                    await GuiAsync("NV", nvId, loaiThongBao, tieuDe, noiDung, duongDan, maThamChieu, mucDo);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi gửi thông báo cho vai trò RoleID={RoleId} ({LoaiThongBao})", roleId, loaiThongBao);
            }
        }

        public async Task<int> DemChuaDocAsync(string loaiNguoiNhan, string maNguoiNhan)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.ThongBao WHERE LoaiNguoiNhan = @Loai AND MaNguoiNhan = @Ma AND DaDoc = 0;", conn);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiNhan);
            cmd.Parameters.AddWithValue("@Ma", maNguoiNhan);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }

        public async Task<List<NotificationItem>> LayGanNhatAsync(string loaiNguoiNhan, string maNguoiNhan, int top = 10, bool? chiChuaDoc = null, string? mucDo = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string sql = $@"
                SELECT TOP ({Math.Clamp(top, 1, 200)})
                    MaThongBao, LoaiNguoiNhan, MaNguoiNhan, LoaiThongBao, TieuDe, NoiDung, DuongDan, MaThamChieu, MucDo, DaDoc, NgayTao
                FROM dbo.ThongBao
                WHERE LoaiNguoiNhan = @Loai AND MaNguoiNhan = @Ma
                  AND (@ChiChuaDoc IS NULL OR (@ChiChuaDoc = 1 AND DaDoc = 0))
                  AND (@MucDo IS NULL OR @MucDo = '' OR MucDo = @MucDo)
                ORDER BY NgayTao DESC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiNhan);
            cmd.Parameters.AddWithValue("@Ma", maNguoiNhan);
            cmd.Parameters.AddWithValue("@ChiChuaDoc", chiChuaDoc.HasValue ? (chiChuaDoc.Value ? 1 : 0) : DBNull.Value);
            cmd.Parameters.AddWithValue("@MucDo", string.IsNullOrWhiteSpace(mucDo) ? DBNull.Value : mucDo);

            var list = new List<NotificationItem>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                list.Add(new NotificationItem(
                    rd.GetInt64(0),
                    rd.GetString(1),
                    rd.GetString(2),
                    rd.GetString(3),
                    rd.GetString(4),
                    rd.GetString(5),
                    rd.IsDBNull(6) ? null : rd.GetString(6),
                    rd.IsDBNull(7) ? null : rd.GetString(7),
                    rd.GetString(8),
                    rd.GetBoolean(9),
                    rd.GetDateTime(10)));
            }
            return list;
        }

        public async Task DanhDauDaDocAsync(long maThongBao, string loaiNguoiNhan, string maNguoiNhan)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(
                "UPDATE dbo.ThongBao SET DaDoc = 1, NgayDoc = ISNULL(NgayDoc, GETDATE()) WHERE MaThongBao = @Id AND LoaiNguoiNhan = @Loai AND MaNguoiNhan = @Ma;", conn);
            cmd.Parameters.AddWithValue("@Id", maThongBao);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiNhan);
            cmd.Parameters.AddWithValue("@Ma", maNguoiNhan);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task DanhDauTatCaDaDocAsync(string loaiNguoiNhan, string maNguoiNhan)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(
                "UPDATE dbo.ThongBao SET DaDoc = 1, NgayDoc = GETDATE() WHERE LoaiNguoiNhan = @Loai AND MaNguoiNhan = @Ma AND DaDoc = 0;", conn);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiNhan);
            cmd.Parameters.AddWithValue("@Ma", maNguoiNhan);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task XoaAsync(long maThongBao, string loaiNguoiNhan, string maNguoiNhan)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(
                "DELETE FROM dbo.ThongBao WHERE MaThongBao = @Id AND LoaiNguoiNhan = @Loai AND MaNguoiNhan = @Ma;", conn);
            cmd.Parameters.AddWithValue("@Id", maThongBao);
            cmd.Parameters.AddWithValue("@Loai", loaiNguoiNhan);
            cmd.Parameters.AddWithValue("@Ma", maNguoiNhan);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
