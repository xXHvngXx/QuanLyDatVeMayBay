using System.Net;
using System.Net.Mail;

namespace QL_DatVeMayBay.Services;

public sealed class PasswordResetMailer(IConfiguration config, ILogger<PasswordResetMailer> logger)
{
    public async Task SendAsync(string to, string subject, string html)
    {
        string? host = config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            logger.LogWarning("Gửi liên kết đặt lại mật khẩu chưa được cấu hình.");
            return;
        }

        using var client = new SmtpClient(host, config.GetValue("Smtp:Port", 587))
        {
            EnableSsl = config.GetValue("Smtp:EnableSsl", true),
            Credentials = new NetworkCredential(config["Smtp:Username"], config["Smtp:Password"])
        };
        using var message = new MailMessage(config["Smtp:FromEmail"] ?? "noreply@skyvn.vn", to, subject, html) { IsBodyHtml = true };
        await client.SendMailAsync(message);
    }
}
