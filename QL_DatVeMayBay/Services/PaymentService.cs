using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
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
            string? ipAddress = null,
            string? maGiaoDichNganHang = null,
            bool isWebhook = false,
            long? timestamp = null);

        /// <summary>Xử lý hậu quả khi tiền đã về nhưng không xuất vé: quá hạn giữ chỗ / sai số tiền (lập việc hoàn tiền cho Thu ngân, nhả ghế, báo khách, audit).</summary>
        Task HandleMoneyReceivedWithoutTicketAsync(string maGiaoDich, string maDatCho, string loaiGiaoDich, string finalState,
            decimal soTienThucNhan, string? maGiaoDichNganHang, string? ipAddress);

        /// <summary>Phát SignalR nhả ghế cho các vé vừa bị hủy của PNR (sau khi đơn bị kết thúc ở tầng SQL).</summary>
        Task BroadcastReleasedSeatsAsync(string maDatCho);
    }

    public class PaymentService : IPaymentService
    {
        private readonly string _connStr;
        private readonly IPaymentGateway _gateway;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly ISeatService _seatService;
        private readonly INotificationService _notification;
        private readonly IAssignmentService _assignment;
        private readonly IAuditService _audit;

        public PaymentService(
            IConfiguration config,
            IPaymentGateway gateway,
            IHubContext<SeatHub> hubContext,
            ISeatService seatService,
            INotificationService notification,
            IAssignmentService assignment,
            IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _gateway = gateway;
            _hubContext = hubContext;
            _seatService = seatService;
            _notification = notification;
            _assignment = assignment;
            _audit = audit;
        }

        public async Task<PaymentProcessResult> ConfirmTransactionAsync(
            string maGiaoDich,
            string maDatCho,
            string loaiGiaoDich,
            decimal soTien,
            string? phuongThuc,
            string ketQua,
            string signature,
            string? ipAddress = null,
            string? maGiaoDichNganHang = null,
            bool isWebhook = false,
            long? timestamp = null)
        {
            string? normalizedResult = ketQua?.Trim().ToUpperInvariant() switch
            {
                "SUCCESS" => "SUCCESS",
                "FAILED" => "FAILED",
                _ => null
            };
            if (normalizedResult == null)
                return new PaymentProcessResult(false, "INVALID_RESULT", false, "Kết quả giao dịch chỉ chấp nhận SUCCESS hoặc FAILED.");

            bool sigOk = isWebhook
                ? timestamp.HasValue && _gateway.VerifyWebhookSignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich, normalizedResult, timestamp.Value, maGiaoDichNganHang, signature)
                : _gateway.VerifySignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich, signature);

            if (!sigOk)
            {
                await _audit.LogAsync("ANONYMOUS", null, "PaymentCallback", "PAYMENT_INVALID_SIGNATURE", "GiaoDichThanhToan", maGiaoDich,
                    null, new { maDatCho, soTien, loaiGiaoDich, isWebhook }, ipAddress);
                return new PaymentProcessResult(false, "INVALID_SIGNATURE", false, "Chữ ký xác thực giao dịch (HMAC) không hợp lệ!");
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string finalState = "";
                bool replay = false;

                using (var cmd = new SqlCommand("sp_XacNhanThanhToanGiaoDich", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                    cmd.Parameters.AddWithValue("@KetQua", normalizedResult);
                    cmd.Parameters.AddWithValue("@MaHDMoi", DBNull.Value);
                    cmd.Parameters.AddWithValue("@MaDatChoExpected", maDatCho.Trim().ToUpperInvariant());
                    cmd.Parameters.AddWithValue("@LoaiGDExpected", loaiGiaoDich.Trim().ToUpperInvariant());
                    if (isWebhook)
                        cmd.Parameters.AddWithValue("@SoTienThucNhan", soTien);   // webhook: số tiền ngân hàng thực nhận, SP tự phân loại đủ/thừa/thiếu
                    else
                        cmd.Parameters.AddWithValue("@SoTienExpected", soTien);
                    cmd.Parameters.AddWithValue("@MaGiaoDichNganHang", string.IsNullOrWhiteSpace(maGiaoDichNganHang) ? DBNull.Value : maGiaoDichNganHang.Trim());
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

                string? maKH = null;
                if (!replay)
                {
                    using var qKH = new SqlCommand("SELECT MaKH FROM PhieuDatCho WHERE MaDatCho = @Ma;", conn);
                    qKH.Parameters.AddWithValue("@Ma", maDatCho);
                    maKH = (await qKH.ExecuteScalarAsync())?.ToString();
                }

                if (finalState == "Thành công" && !replay)
                {
                    await _seatService.BroadcastPaymentSeatsAsync(maDatCho, maGiaoDich, loaiGiaoDich);

                    await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                    {
                        maDatCho,
                        maGiaoDich,
                        status = "Thành công",
                        message = "Giao dịch đã được xác nhận thành công!"
                    });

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
                    await _audit.LogAsync("HE_THONG", maGiaoDich, "Cổng thanh toán", "PAYMENT_CONFIRMED", "GiaoDichThanhToan", maGiaoDich,
                        null, new { maDatCho, soTien, loaiGiaoDich, phuongThuc, maGiaoDichNganHang }, ipAddress);
                }
                else if (finalState is "Đã nhận tiền - quá hạn" or "Đã nhận tiền - sai số tiền" && !replay)
                {
                    await HandleMoneyReceivedWithoutTicketAsync(maGiaoDich, maDatCho, loaiGiaoDich, finalState, soTien, maGiaoDichNganHang, ipAddress);
                }
                else if (finalState == "Thất bại" && !replay)
                {
                    await BroadcastReleasedSeatsAsync(maDatCho);
                    await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                    {
                        maDatCho,
                        maGiaoDich,
                        status = "Thất bại",
                        message = "Giao dịch thanh toán không thành công."
                    });
                    await _audit.LogAsync("HE_THONG", maGiaoDich, "Cổng thanh toán", "PAYMENT_FAILED", "GiaoDichThanhToan", maGiaoDich,
                        null, new { maDatCho, soTien, loaiGiaoDich }, ipAddress);
                }

                bool success = string.Equals(finalState, "Thành công", StringComparison.Ordinal);
                string? errMsg = finalState == "Đã nhận tiền - quá hạn"
                    ? "Đã nhận tiền nhưng giao dịch đã quá hạn giữ chỗ; hệ thống đã chuyển Thu ngân hoàn tiền."
                    : finalState == "Đã nhận tiền - sai số tiền"
                        ? "Số tiền ngân hàng nhận không khớp số phải thu; hệ thống đã chuyển Thu ngân hoàn tiền."
                        : (success ? null : $"Trạng thái giao dịch cuối cùng: {finalState}");

                return new PaymentProcessResult(success, finalState, replay, errMsg);
            }
            catch (SqlException ex)
            {
                return new PaymentProcessResult(false, "ERROR", false, ex.Message);
            }
        }

        public async Task HandleMoneyReceivedWithoutTicketAsync(string maGiaoDich, string maDatCho, string loaiGiaoDich, string finalState,
            decimal soTienThucNhan, string? maGiaoDichNganHang, string? ipAddress)
        {
            bool quaHan = finalState == "Đã nhận tiền - quá hạn";
            string? maKH = null;
            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                using var qKH = new SqlCommand("SELECT MaKH FROM dbo.PhieuDatCho WHERE MaDatCho = @Ma;", conn);
                qKH.Parameters.AddWithValue("@Ma", maDatCho);
                maKH = (await qKH.ExecuteScalarAsync())?.ToString();
            }

            await BroadcastReleasedSeatsAsync(maDatCho);

            await _assignment.PhanCongTuDongAsync(
                "HOAN_TIEN",
                maGiaoDich,
                targetRoleId: 2,
                tieuDeThongBao: quaHan
                    ? $"Tiền vào quá hạn PNR {maDatCho} ({soTienThucNhan:N0}đ)"
                    : $"Tiền vào sai số tiền PNR {maDatCho} ({soTienThucNhan:N0}đ)",
                noiDungThongBao: quaHan
                    ? $"Giao dịch {maGiaoDich} nhận được tiền sau khi đơn hết hạn giữ chỗ. Thu ngân kiểm tra hoàn tiền cho khách."
                    : $"Giao dịch {maGiaoDich}: ngân hàng nhận {soTienThucNhan:N0}đ khác số phải thu. Thu ngân hoàn lại cho khách.",
                duongDanXuLy: "/Admin/ThuNgan?tab=hoantien",
                slaMinutesOverride: 120);

            await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
            {
                maDatCho,
                maGiaoDich,
                status = finalState,
                message = quaHan
                    ? "Hệ thống ghi nhận tiền chuyển khoản nhưng đơn giữ chỗ đã quá hạn. Thu ngân đã lập hồ sơ hoàn tiền."
                    : "Hệ thống ghi nhận số tiền chuyển khoản không khớp số phải thanh toán. Thu ngân đã lập hồ sơ hoàn tiền."
            });

            if (!string.IsNullOrEmpty(maKH))
            {
                await _notification.GuiAsync("KH", maKH, quaHan ? "THANH_TOAN_QUA_HAN" : "THANH_TOAN_SAI_SO_TIEN",
                    quaHan ? $"Giao dịch {maDatCho} nhận tiền sau khi hết hạn giữ chỗ" : $"Giao dịch {maDatCho} nhận sai số tiền",
                    quaHan
                        ? $"Hệ thống đã ghi nhận khoản tiền {soTienThucNhan:N0}đ của giao dịch {maGiaoDich} nhưng đơn đã quá hạn giữ chỗ. Bộ phận Thu ngân đang xử lý hoàn tiền."
                        : $"Hệ thống đã ghi nhận {soTienThucNhan:N0}đ của giao dịch {maGiaoDich} nhưng không khớp số tiền cần thanh toán. Bộ phận Thu ngân đang hoàn tiền cho bạn.",
                    $"/Booking/Lookup?maDatCho={maDatCho}",
                    maDatCho,
                    "Cảnh báo",
                    guiEmail: true);
            }
            await _audit.LogCriticalAsync("HE_THONG", maGiaoDich, "Cổng thanh toán",
                quaHan ? "PAYMENT_LATE_OVERPAID" : "PAYMENT_AMOUNT_MISMATCH",
                "GiaoDichThanhToan", maGiaoDich, null, new { maDatCho, loaiGiaoDich, soTienThucNhan, maGiaoDichNganHang, finalState },
                diaChiIp: ipAddress, reason: quaHan ? "Nhận tiền khi đơn đã quá hạn giữ chỗ" : "Số tiền ngân hàng nhận khác số phải thu", result: "WARNING");
        }

        public async Task BroadcastReleasedSeatsAsync(string maDatCho)
        {
            var released = new List<(string Flight, int Seat)>();
            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                using var cmd = new SqlCommand(@"
                    SELECT MaChuyenBay, MaGhe FROM dbo.VeMayBay
                    WHERE MaDatCho = @Ma AND TrangThai = N'Đã hủy' AND MaGhe IS NOT NULL;", conn);
                cmd.Parameters.AddWithValue("@Ma", maDatCho);
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync()) released.Add((rd.GetString(0), rd.GetInt32(1)));
            }
            foreach (var flight in released.GroupBy(r => r.Flight))
                await _seatService.BroadcastSeatChangeAsync(flight.Key, flight.Select(s => s.Seat).ToArray(), false, "available");
        }
    }
}
