using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Hubs;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public record PaymentProcessResult(bool Success, string FinalState, bool IdempotentReplay, string? ErrorMessage);

    public interface IPaymentService
    {
        Task<PaymentProcessResult> ConfirmTransactionAsync(
            string maGiaoDich,
            string maDatCho,
            string loaiGiaoDich,
            decimal soTien,
            string? phuongThuc,
            string ketQua,
            string signature,
            string? ipAddress = null);
    }

    public class PaymentService : IPaymentService
    {
        private readonly string _connStr;
        private readonly IPaymentGateway _gateway;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly ISeatService _seatService;
        private readonly INotificationService _notification;
        private readonly IAuditService _audit;
        private readonly ILogger<PaymentService> _logger;

        public PaymentService(
            IConfiguration config,
            IPaymentGateway gateway,
            IHubContext<SeatHub> hubContext,
            ISeatService seatService,
            INotificationService notification,
            IAuditService audit,
            ILogger<PaymentService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _gateway = gateway;
            _hubContext = hubContext;
            _seatService = seatService;
            _notification = notification;
            _audit = audit;
            _logger = logger;
        }

        public async Task<PaymentProcessResult> ConfirmTransactionAsync(
            string maGiaoDich,
            string maDatCho,
            string loaiGiaoDich,
            decimal soTien,
            string? phuongThuc,
            string ketQua,
            string signature,
            string? ipAddress = null)
        {
            if (!_gateway.VerifySignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich, signature))
            {
                await _audit.LogAsync("ANONYMOUS", null, "PaymentCallback", "PAYMENT_INVALID_SIGNATURE", "GiaoDichThanhToan", maGiaoDich,
                    null, new { maDatCho, soTien, loaiGiaoDich }, ipAddress);
                return new PaymentProcessResult(false, "INVALID_SIGNATURE", false, "Chữ ký xác thực giao dịch (HMAC) không hợp lệ!");
            }

            string normalizedResult = ketQua?.Trim().ToUpperInvariant() switch
            {
                "SUCCESS" => "SUCCESS",
                "FAILED" => "FAILED",
                _ => "CANCELLED"
            };

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string newHd = "HD" + DateTime.Now.ToString("yyMMddHHmm") + Random.Shared.Next(100, 999);
                if (newHd.Length > 15) newHd = newHd[..15];

                string finalState = "";
                bool replay = false;

                using (var cmd = new SqlCommand("sp_XacNhanThanhToanGiaoDich", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                    cmd.Parameters.AddWithValue("@KetQua", normalizedResult);
                    cmd.Parameters.AddWithValue("@MaHDMoi", newHd);
                    cmd.Parameters.AddWithValue("@ExpectedPNR", maDatCho);
                    cmd.Parameters.AddWithValue("@ExpectedType", loaiGiaoDich);
                    cmd.Parameters.Add("@ExpectedAmount", SqlDbType.Money).Value = soTien;
                    cmd.Parameters.AddWithValue("@Method", string.IsNullOrWhiteSpace(phuongThuc) ? "VietQR" : phuongThuc);
                    using var rd = await cmd.ExecuteReaderAsync();
                    do
                    {
                        if (rd.FieldCount >= 4 && await rd.ReadAsync())
                        {
                            finalState = rd.GetString(2);
                            replay = rd.GetInt32(3) == 1;
                            break;
                        }
                    } while (await rd.NextResultAsync());
                }

                if (finalState == "Thành công" && !replay)
                {
                    try
                    {
                        await _seatService.BroadcastPaymentSeatsAsync(maDatCho, maGiaoDich, loaiGiaoDich);

                        await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                        {
                            maDatCho,
                            maGiaoDich,
                            status = "Thành công",
                            message = "Giao dịch đã được xác nhận thành công!"
                        });

                        string? maKH = null;
                        using (var qKH = new SqlCommand("SELECT MaKH FROM PhieuDatCho WHERE MaDatCho = @Ma;", conn))
                        {
                            qKH.Parameters.AddWithValue("@Ma", maDatCho);
                            maKH = (await qKH.ExecuteScalarAsync())?.ToString();
                        }
                        if (!string.IsNullOrEmpty(maKH))
                        {
                            await _notification.GuiAsync("KH", maKH, "THANH_TOAN_THANH_CONG",
                                $"Thanh toán thành công đơn {maDatCho}",
                                $"Giao dịch {maGiaoDich} ({soTien:N0}đ) đã được xác nhận. Vé điện tử của bạn đã sẵn sàng!",
                                $"/Booking/Lookup?maDatCho={maDatCho}",
                                maDatCho,
                                "Thông tin",
                                guiEmail: true);
                        }
                        await _audit.LogAsync("HE_THONG", "SYSTEM", "Cổng thanh toán", "PAYMENT_CONFIRMED", "GiaoDichThanhToan", maGiaoDich,
                            null, new { maDatCho, soTien, loaiGiaoDich, phuongThuc }, ipAddress);
                    }
                    catch (Exception postEx)
                    {
                        _logger.LogError(postEx, "Lỗi hậu xử lý sau khi xác nhận thanh toán thành công cho đơn {PNR} ({MaGiaoDich})", maDatCho, maGiaoDich);
                    }
                }

                return new PaymentProcessResult(normalizedResult == "SUCCESS", finalState, replay, null);
            }
            catch (SqlException ex)
            {
                return new PaymentProcessResult(false, "ERROR", false, DatabaseHelper.ExtractUserSqlMessage(ex));
            }
        }
    }
}
