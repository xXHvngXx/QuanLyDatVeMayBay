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
        private readonly string _publicBaseUrl;
        private readonly IHttpContextAccessor _http;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IEmailQueueService _emailQueue;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(
            IConfiguration config,
            IHubContext<NotificationHub> hubContext,
            IEmailQueueService emailQueue,
            ILogger<NotificationService> logger, IHttpContextAccessor http)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _publicBaseUrl = config["App:PublicBaseUrl"]?.TrimEnd('/') ?? "";
            _http = http;
            _hubContext = hubContext;
            _emailQueue = emailQueue;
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

                if (guiEmail)
                {
                    string? targetEmail = emailOverride;
                    if (string.IsNullOrWhiteSpace(targetEmail))
                    {
                        string qEmail = loaiNguoiNhan == "KH"
                            ? "SELECT Email FROM dbo.KhachHang WHERE MaKH = @Id"
                            : "SELECT Email FROM dbo.NhanVien WHERE MaNV = @Id";
                        using var cmdE = new SqlCommand(qEmail, conn);
                        cmdE.Parameters.AddWithValue("@Id", maNguoiNhan);
                        targetEmail = (await cmdE.ExecuteScalarAsync())?.ToString();
                    }

                    if (!string.IsNullOrWhiteSpace(targetEmail))
                    {
                        var request = _http.HttpContext?.Request;
                        string baseUrl = _publicBaseUrl.Length != 0 ? _publicBaseUrl :
                            request == null ? "" : $"{request.Scheme}://{request.Host}";
                        string linkHtml = string.IsNullOrWhiteSpace(duongDan) ? "" :
                            $"<p><a href='{System.Net.WebUtility.HtmlEncode(baseUrl + duongDan)}'>Mở hồ sơ SkyVN Air</a></p>";
                        if (loaiThongBao == "THANH_TOAN_THANH_CONG" && !string.IsNullOrWhiteSpace(maThamChieu))
                        {
                            string pnr = Uri.EscapeDataString(maThamChieu);
                            string root = System.Net.WebUtility.HtmlEncode(baseUrl);
                            linkHtml += $"<p><a href='{root}/Booking/ExportETicketPdf?maDatCho={pnr}'>Tải vé điện tử</a> · " +
                                $"<a href='{root}/Booking/Invoice?maDatCho={pnr}&amp;pdf=true'>Tải hóa đơn PDF</a></p>";
                        }
                        string html = $@"
                            <div style='font-family:Arial,sans-serif;max-width:600px;margin:0 auto;border:1px solid #e5e7eb;border-radius:8px;overflow:hidden'>
                                <div style='background:#d71920;color:#fff;padding:16px 20px'><h2 style='margin:0'>SkyVN Air — Thông báo</h2></div>
                                <div style='padding:20px'>
                                    <h3 style='margin-top:0;color:#111827'>{System.Net.WebUtility.HtmlEncode(tieuDe)}</h3>
                                    <p style='color:#374151;line-height:1.6'>{System.Net.WebUtility.HtmlEncode(noiDung)}</p>
                                    {linkHtml}
                                    <hr style='border:none;border-top:1px solid #e5e7eb;margin:20px 0'/>
                                    <small style='color:#6b7280'>Email được gửi tự động từ hệ thống SkyVN Air (1900 1008).</small>
                                </div>
                            </div>";
                        await _emailQueue.EnqueueAsync(targetEmail, $"[SkyVN Air] {tieuDe}", html);
                    }
                }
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
