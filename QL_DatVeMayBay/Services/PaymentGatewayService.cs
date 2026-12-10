using Microsoft.Data.SqlClient;
using QRCoder;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace QL_DatVeMayBay.Services
{
    public record PaymentInitiationResult(
        string MaGiaoDich,
        string MaDatCho,
        string LoaiGiaoDich,
        decimal SoTien,
        string NoiDungCK,
        string QrImageUrl,
        string Signature,
        DateTime HanThanhToan);

    public interface IPaymentGateway
    {
        string BuildQrUrl(decimal amount, string addInfo);
        (string RawToken, string TokenHash) CreateQrSessionToken();
        string HashQrToken(string rawToken);
        byte[] GeneratePngQrCode(string content, int pixelsPerModule = 10);
        string ResolvePublicBaseUrl(HttpRequest request);
        bool IsPublicInternetUrl(string url);
        string ComputeSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich);
        bool VerifySignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string signature);
        Task<PaymentInitiationResult> CreateOrGetTransactionAsync(
            SqlConnection conn,
            string maDatCho,
            string loaiGiaoDich,
            string phuongThuc,
            decimal soTien,
            DateTime hanThanhToan,
            string? maGiaoDichOverride = null, SqlTransaction? transaction = null);
    }

    public class SandboxPaymentGateway : IPaymentGateway
    {
        private readonly string _secret;
        private readonly string _bankCode;
        private readonly string _bankAccount;
        private readonly string _accountName;

        private readonly IConfiguration _config;
        private readonly IPublicTunnelService _tunnel;

        public SandboxPaymentGateway(IConfiguration config, IPublicTunnelService tunnel)
        {
            _config = config;
            _tunnel = tunnel;
            string? sec = config["PaymentGateway:HmacSecret"];
            _secret = string.IsNullOrWhiteSpace(sec) ? "SkyVNAir_Sandbox_HMAC_Secret_2026_ChangeInProd" : sec.Trim();
            string? bc = config["PaymentGateway:BankCode"];
            _bankCode = string.IsNullOrWhiteSpace(bc) ? "MB" : bc.Trim();
            string? ba = config["PaymentGateway:BankAccount"];
            _bankAccount = string.IsNullOrWhiteSpace(ba) ? "0901234567" : ba.Trim();
            string? an = config["PaymentGateway:AccountName"];
            _accountName = string.IsNullOrWhiteSpace(an) ? "CONG TY HANG KHONG SKYVN AIR" : an.Trim();
        }

        public (string RawToken, string TokenHash) CreateQrSessionToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(32);
            string raw = Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
            return (raw, HashQrToken(raw));
        }

        public string HashQrToken(string rawToken)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes((rawToken ?? string.Empty).Trim()));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public byte[] GeneratePngQrCode(string content, int pixelsPerModule = 10)
        {
            using var qrGen = new QRCodeGenerator();
            using var qrData = qrGen.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
            var qrCode = new PngByteQRCode(qrData);
            return qrCode.GetGraphic(pixelsPerModule);
        }

        public string ResolvePublicBaseUrl(HttpRequest request)
        {
            // 1. Domain thật cấu hình sẵn trong appsettings.json
            string? configured = _config["App:PublicBaseUrl"];
            if (!string.IsNullOrWhiteSpace(configured))
                return configured.Trim().TrimEnd('/');

            // 2. Đường hầm HTTPS công khai tự động (Cloudflare Tunnel / localhost.run) -> quét từ MỌI điện thoại (4G/5G/từ xa)
            if (!string.IsNullOrWhiteSpace(_tunnel.PublicBaseUrl))
                return _tunnel.PublicBaseUrl.Trim().TrimEnd('/');

            // 3. Nếu người dùng đã truy cập trực tiếp qua tên miền công khai
            string host = request.Host.Host;
            if (!IsLocalOrPrivateHost(host))
                return $"{request.Scheme}://{request.Host}";

            // 4. Fallback cuối cùng: IP LAN nội bộ
            int? port = request.Host.Port;
            string? lanIp = GetLocalLanIpv4();
            if (!string.IsNullOrEmpty(lanIp))
            {
                string portPart = port.HasValue ? $":{port.Value}" : "";
                return $"{request.Scheme}://{lanIp}{portPart}";
            }
            return $"{request.Scheme}://{request.Host}";
        }

        public bool IsPublicInternetUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return false;
            return !IsLocalOrPrivateHost(uri.Host);
        }

        private static bool IsLocalOrPrivateHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return true;
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1" || host == "::1")
                return true;
            if (IPAddress.TryParse(host, out var ip))
            {
                if (IPAddress.IsLoopback(ip)) return true;
                byte[] b = ip.GetAddressBytes();
                if (b.Length == 4)
                {
                    if (b[0] == 10) return true;
                    if (b[0] == 192 && b[1] == 168) return true;
                    if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
                }
            }
            return false;
        }

        private static string? GetLocalLanIpv4()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                            return ip;
                    }
                }
            }
            catch { }
            return null;
        }

        public string ComputeSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich)
        {
            string payload = $"{maGiaoDich}|{maDatCho}|{Math.Round(soTien, 0):0}|{loaiGiaoDich}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_secret));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public bool VerifySignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string signature)
        {
            if (string.IsNullOrWhiteSpace(signature)) return false;
            string expected = ComputeSignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected),
                Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant()));
        }

        public async Task<PaymentInitiationResult> CreateOrGetTransactionAsync(
            SqlConnection conn,
            string maDatCho,
            string loaiGiaoDich,
            string phuongThuc,
            decimal soTien,
            DateTime hanThanhToan,
            string? maGiaoDichOverride = null,
            SqlTransaction? transaction = null)
        {
            // Tái sử dụng giao dịch đang chờ nếu cùng đơn & cùng số tiền
            if (string.IsNullOrEmpty(maGiaoDichOverride))
            {
                const string checkSql = @"
                    SELECT TOP 1 MaGiaoDich, SoTien, NoiDungCK, QrImageUrl, Signature, HanThanhToan
                    FROM GiaoDichThanhToan
                    WHERE MaDatCho = @Ma AND LoaiGiaoDich = @Loai
                      AND (TrangThai = N'Chờ duyệt' OR (TrangThai = N'Chờ thanh toán' AND HanThanhToan > GETDATE()))
                    ORDER BY CASE WHEN TrangThai = N'Chờ duyệt' THEN 0 ELSE 1 END, NgayTao DESC;";
                using var checkCmd = new SqlCommand(checkSql, conn, transaction);
                checkCmd.Parameters.AddWithValue("@Ma", maDatCho);
                checkCmd.Parameters.AddWithValue("@Loai", loaiGiaoDich);
                using var rd = await checkCmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    var existingId = rd.GetString(0);
                    var existingAmt = rd.GetDecimal(1);
                    if (Math.Abs(existingAmt - soTien) < 1m)
                    {
                        return new PaymentInitiationResult(
                            existingId,
                            maDatCho,
                            loaiGiaoDich,
                            existingAmt,
                            rd.IsDBNull(2) ? maDatCho : rd.GetString(2),
                            rd.IsDBNull(3) ? BuildQrUrl(existingAmt, maDatCho) : rd.GetString(3),
                            rd.IsDBNull(4) ? ComputeSignature(existingId, maDatCho, existingAmt, loaiGiaoDich) : rd.GetString(4),
                            rd.GetDateTime(5));
                    }
                }
            }

            string maGD = maGiaoDichOverride ?? $"TXN_{maDatCho}_{DateTime.Now:yyyyMMddHHmmss}_{Random.Shared.Next(100, 999)}";
            string noiDung = $"{maDatCho} {loaiGiaoDich}";
            string qrUrl = BuildQrUrl(soTien, noiDung);
            string sig = ComputeSignature(maGD, maDatCho, soTien, loaiGiaoDich);

            const string insertSql = @"
                INSERT INTO GiaoDichThanhToan
                (MaGiaoDich, MaDatCho, LoaiGiaoDich, PhuongThuc, SoTien, NoiDungCK, QrImageUrl, TrangThai, Signature, NgayTao, HanThanhToan)
                VALUES
                (@MaGD, @MaDC, @Loai, @PT, @Tien, @ND, @QR, N'Chờ thanh toán', @Sig, GETDATE(), @Han);";

            using var cmd = new SqlCommand(insertSql, conn, transaction);
            cmd.Parameters.AddWithValue("@MaGD", maGD);
            cmd.Parameters.AddWithValue("@MaDC", maDatCho);
            cmd.Parameters.AddWithValue("@Loai", loaiGiaoDich);
            cmd.Parameters.AddWithValue("@PT", string.IsNullOrWhiteSpace(phuongThuc) ? "Chuyển khoản ngân hàng (VietQR)" : phuongThuc);
            cmd.Parameters.AddWithValue("@Tien", soTien);
            cmd.Parameters.AddWithValue("@ND", noiDung);
            cmd.Parameters.AddWithValue("@QR", qrUrl);
            cmd.Parameters.AddWithValue("@Sig", sig);
            cmd.Parameters.AddWithValue("@Han", hanThanhToan);
            await cmd.ExecuteNonQueryAsync();

            return new PaymentInitiationResult(maGD, maDatCho, loaiGiaoDich, soTien, noiDung, qrUrl, sig, hanThanhToan);
        }

        public string BuildQrUrl(decimal amount, string addInfo)
        {
            long amt = (long)Math.Round(amount, 0);
            return $"https://img.vietqr.io/image/{_bankCode}-{_bankAccount}-compact2.png?amount={amt}&addInfo={Uri.EscapeDataString(addInfo)}&accountName={Uri.EscapeDataString(_accountName)}";
        }
    }
}
