using Microsoft.Data.SqlClient;
using System.Net;
using System.Net.Mail;

namespace QL_DatVeMayBay.Services
{
    public interface IEmailQueueService
    {
        Task EnqueueAsync(string denEmail, string tieuDe, string noiDungHtml);
    }

    public class EmailQueueService : IEmailQueueService
    {
        private readonly string _connStr;
        private readonly ILogger<EmailQueueService> _logger;

        public EmailQueueService(IConfiguration config, ILogger<EmailQueueService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _logger = logger;
        }

        public async Task EnqueueAsync(string denEmail, string tieuDe, string noiDungHtml)
        {
            if (string.IsNullOrWhiteSpace(denEmail)) return;
            try
            {
                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                const string sql = @"
                    INSERT INTO dbo.HangDoiEmail (DenEmail, TieuDe, NoiDungHtml, TrangThai, SoLanThu, NgayTao)
                    VALUES (@Den, @TieuDe, @Html, N'Chờ gửi', 0, GETDATE());";
                using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@Den", denEmail.Trim());
                cmd.Parameters.AddWithValue("@TieuDe", tieuDe.Trim());
                cmd.Parameters.AddWithValue("@Html", noiDungHtml);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi xếp hàng email gửi tới {Email}", denEmail);
            }
        }
    }

    public class EmailSenderBackgroundService : BackgroundService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailSenderBackgroundService> _logger;

        public EmailSenderBackgroundService(IConfiguration config, ILogger<EmailSenderBackgroundService> logger)
        {
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi trong EmailSenderBackgroundService.");
                }

                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        private async Task ProcessBatchAsync(CancellationToken ct)
        {
            string? connStr = _config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connStr)) return;

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync(ct);

            var batch = new List<(long Id, string To, string Subject, string Html, int Attempts)>();
            const string q = @"
                SELECT TOP 20 MaEmail, DenEmail, TieuDe, NoiDungHtml, SoLanThu
                FROM dbo.HangDoiEmail
                WHERE TrangThai = N'Chờ gửi' AND SoLanThu < 3
                ORDER BY NgayTao ASC;";
            using (var cmd = new SqlCommand(q, conn))
            using (var rd = await cmd.ExecuteReaderAsync(ct))
            {
                while (await rd.ReadAsync(ct))
                {
                    batch.Add((rd.GetInt64(0), rd.GetString(1), rd.GetString(2), rd.GetString(3), rd.GetInt32(4)));
                }
            }

            if (batch.Count == 0) return;

            string smtpHost = _config["Smtp:Host"] ?? string.Empty;
            int smtpPort = int.TryParse(_config["Smtp:Port"], out int p) ? p : 587;
            bool enableSsl = !string.Equals(_config["Smtp:EnableSsl"], "false", StringComparison.OrdinalIgnoreCase);
            string smtpUser = _config["Smtp:Username"] ?? string.Empty;
            string smtpPass = _config["Smtp:Password"] ?? string.Empty;
            string fromEmail = _config["Smtp:FromEmail"] ?? "noreply@skyvn.vn";
            string fromName = _config["Smtp:FromName"] ?? "SkyVN Air";

            bool smtpConfigured = !string.IsNullOrWhiteSpace(smtpHost);

            foreach (var item in batch)
            {
                if (!smtpConfigured)
                {
                    // Chế độ demo không cần SMTP thật: đánh dấu "Đã mô phỏng gửi" để Admin xem nội dung email
                    using var up = new SqlCommand(@"
                        UPDATE dbo.HangDoiEmail
                        SET TrangThai = N'Đã mô phỏng gửi', SoLanThu = SoLanThu + 1, NgayGui = GETDATE(), LoiGanNhat = NULL
                        WHERE MaEmail = @Id;", conn);
                    up.Parameters.AddWithValue("@Id", item.Id);
                    await up.ExecuteNonQueryAsync(ct);
                    continue;
                }

                try
                {
                    using var client = new SmtpClient(smtpHost, smtpPort)
                    {
                        EnableSsl = enableSsl,
                        Credentials = string.IsNullOrWhiteSpace(smtpUser)
                            ? CredentialCache.DefaultNetworkCredentials
                            : new NetworkCredential(smtpUser, smtpPass)
                    };
                    using var msg = new MailMessage(new MailAddress(fromEmail, fromName), new MailAddress(item.To))
                    {
                        Subject = item.Subject,
                        Body = item.Html,
                        IsBodyHtml = true
                    };
                    await client.SendMailAsync(msg, ct);

                    using var upOk = new SqlCommand(@"
                        UPDATE dbo.HangDoiEmail
                        SET TrangThai = N'Đã gửi', SoLanThu = SoLanThu + 1, NgayGui = GETDATE(), LoiGanNhat = NULL
                        WHERE MaEmail = @Id;", conn);
                    upOk.Parameters.AddWithValue("@Id", item.Id);
                    await upOk.ExecuteNonQueryAsync(ct);
                }
                catch (Exception ex)
                {
                    int nextAttempts = item.Attempts + 1;
                    string nextStatus = nextAttempts >= 3 ? "Lỗi" : "Chờ gửi";
                    using var upErr = new SqlCommand(@"
                        UPDATE dbo.HangDoiEmail
                        SET TrangThai = @St, SoLanThu = @Att, LoiGanNhat = @Err
                        WHERE MaEmail = @Id;", conn);
                    upErr.Parameters.AddWithValue("@St", nextStatus);
                    upErr.Parameters.AddWithValue("@Att", nextAttempts);
                    upErr.Parameters.AddWithValue("@Err", ex.Message.Length > 480 ? ex.Message[..480] : ex.Message);
                    upErr.Parameters.AddWithValue("@Id", item.Id);
                    await upErr.ExecuteNonQueryAsync(ct);
                }
            }
        }
    }
}
