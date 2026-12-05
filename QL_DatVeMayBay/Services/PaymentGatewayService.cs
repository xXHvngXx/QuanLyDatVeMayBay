using Microsoft.Data.SqlClient;
using QRCoder;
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
        string ComputeSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich);
        bool VerifySignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string signature);
        string ComputeWebhookSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string ketQua, long timestamp, string? maGiaoDichNganHang);
        bool VerifyWebhookSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string ketQua, long timestamp, string? maGiaoDichNganHang, string signature);
        (string RawToken, string TokenHash) CreateQrSessionToken();
        string HashQrToken(string rawToken);
        byte[] GeneratePngQrCode(string payloadUrl);
        string ResolvePublicBaseUrl(HttpRequest request);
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
        private readonly string? _publicBaseUrl;

        public SandboxPaymentGateway(IConfiguration config, IHostEnvironment env)
        {
            string? configuredSecret = config["PaymentGateway:HmacSecret"];
            if (!env.IsDevelopment())
            {
                if (string.IsNullOrWhiteSpace(configuredSecret) || configuredSecret.Length < 32
                    || configuredSecret.Contains("DevOnly", StringComparison.OrdinalIgnoreCase)
                    || configuredSecret.Contains("ChangeMe", StringComparison.OrdinalIgnoreCase)
                    || configuredSecret.Contains("UseUserSecretsInProd", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("PaymentGateway:HmacSecret chưa được cấu hình hợp lệ cho môi trường Production/Staging.");
                }
                _secret = configuredSecret;
            }
            else
            {
                _secret = string.IsNullOrWhiteSpace(configuredSecret)
                    ? "SkyVNAir_LocalDevOnly_HmacSecret_2026_ChangeInProd"
                    : configuredSecret;
            }
            _bankCode = config["PaymentGateway:BankCode"] ?? "MB";
            _bankAccount = config["PaymentGateway:BankAccount"] ?? "0901234567";
            _accountName = config["PaymentGateway:AccountName"] ?? "CONG TY HANG KHONG SKYVN AIR";
            _publicBaseUrl = config["App:PublicBaseUrl"];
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
            return FixedTimeEqualsHex(expected, signature);
        }

        public string ComputeWebhookSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string ketQua, long timestamp, string? maGiaoDichNganHang)
        {
            string payload = $"{maGiaoDich}|{maDatCho}|{Math.Round(soTien, 0):0}|{loaiGiaoDich}|{ketQua.Trim().ToUpperInvariant()}|{timestamp}|{maGiaoDichNganHang?.Trim() ?? ""}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_secret));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public bool VerifyWebhookSignature(string maGiaoDich, string maDatCho, decimal soTien, string loaiGiaoDich, string ketQua, long timestamp, string? maGiaoDichNganHang, string signature)
        {
            if (string.IsNullOrWhiteSpace(signature)) return false;
            string expected = ComputeWebhookSignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich, ketQua, timestamp, maGiaoDichNganHang);
            return FixedTimeEqualsHex(expected, signature);
        }

        private static bool FixedTimeEqualsHex(string expected, string actual)
        {
            byte[] expBytes = Encoding.UTF8.GetBytes(expected);
            byte[] actBytes = Encoding.UTF8.GetBytes(actual.Trim().ToLowerInvariant());
            return expBytes.Length == actBytes.Length && CryptographicOperations.FixedTimeEquals(expBytes, actBytes);
        }

        public (string RawToken, string TokenHash) CreateQrSessionToken()
        {
            byte[] rawBytes = RandomNumberGenerator.GetBytes(32);
            string rawToken = Convert.ToBase64String(rawBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return (rawToken, HashQrToken(rawToken));
        }

        public string HashQrToken(string rawToken)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes((rawToken ?? "").Trim()));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public byte[] GeneratePngQrCode(string payloadUrl)
        {
            using var qrGenerator = new QRCodeGenerator();
            using var qrData = qrGenerator.CreateQrCode(payloadUrl, QRCodeGenerator.ECCLevel.M);
            var qrCode = new PngByteQRCode(qrData);
            return qrCode.GetGraphic(8);
        }

        public string ResolvePublicBaseUrl(HttpRequest request)
        {
            if (!string.IsNullOrWhiteSpace(_publicBaseUrl))
                return _publicBaseUrl.TrimEnd('/');
            return $"{request.Scheme}://{request.Host}".TrimEnd('/');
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
                      AND (TrangThai IN (N'Chờ duyệt', N'Chờ xác nhận ngân hàng') OR (TrangThai = N'Chờ thanh toán' AND HanThanhToan > GETDATE()))
                    ORDER BY CASE WHEN TrangThai IN (N'Chờ duyệt', N'Chờ xác nhận ngân hàng') THEN 0 ELSE 1 END, NgayTao DESC;";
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
