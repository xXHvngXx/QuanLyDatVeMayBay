using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public record PaymentWebhookPayload(
        string MaGiaoDich,
        string MaDatCho,
        string LoaiGiaoDich,
        decimal SoTien,
        string? PhuongThuc,
        string KetQua,
        long Timestamp,
        string Signature);

    public class PaymentController : Controller
    {
        private readonly string _connStr;
        private readonly IConfiguration _config;
        private readonly IPaymentGateway _gateway;
        private readonly IPaymentService _paymentService;
        private readonly IBookingService _bookingService;
        private readonly IAssignmentService _assignment;
        private readonly IAuditService _audit;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly IWebHostEnvironment _env;
        private readonly ISeatService _seats;
        private readonly INotificationService _notifications;

        public PaymentController(
            IConfiguration config,
            IPaymentGateway gateway,
            IPaymentService paymentService,
            IBookingService bookingService,
            IAssignmentService assignment,
            IAuditService audit,
            IHubContext<SeatHub> hubContext,
            IWebHostEnvironment env, ISeatService seats, INotificationService notifications)
        {
            _config = config;
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _gateway = gateway;
            _paymentService = paymentService;
            _bookingService = bookingService;
            _assignment = assignment;
            _audit = audit;
            _hubContext = hubContext;
            _env = env;
            _seats = seats;
            _notifications = notifications;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadProof(
            string maGiaoDich,
            string maDatCho,
            string loaiGiaoDich,
            decimal soTien,
            string signature,
            IFormFile? proofImage,
            string? ghiChu)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            if (!_gateway.VerifySignature(maGiaoDich, maDatCho, soTien, loaiGiaoDich, signature))
            {
                TempData["Error"] = "Chữ ký xác thực giao dịch (HMAC) không hợp lệ!";
                return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
            }

            if (proofImage == null || proofImage.Length == 0)
            {
                TempData["Error"] = "Vui lòng chọn ảnh chụp màn hình / biên lai xác nhận chuyển khoản!";
                return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
            }

            if (proofImage.Length > 5 * 1024 * 1024)
            {
                TempData["Error"] = "Dung lượng ảnh xác nhận tối đa 5MB.";
                return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
            }

            string ext = Path.GetExtension(proofImage.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            {
                TempData["Error"] = "Chỉ chấp nhận file ảnh JPG, PNG hoặc WEBP.";
                return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
            }

            using var ms = new MemoryStream();
            await proofImage.CopyToAsync(ms);
            byte[] header = ms.ToArray();
            bool validImageBytes =
                (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) ||
                (header.Length >= 4 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47) ||
                (header.Length >= 12 && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
                    && header[8] == 'W' && header[9] == 'E' && header[10] == 'B' && header[11] == 'P');
            if (!validImageBytes)
            {
                TempData["Error"] = "Tệp tải lên không phải ảnh hợp lệ (JPG/PNG/WEBP).";
                return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
            }

            string folder = Path.Combine(_env.WebRootPath, "uploads", "payment-proofs");
            Directory.CreateDirectory(folder);
            string safePrefix = string.Concat(maDatCho.Where(char.IsLetterOrDigit));
            string fileName = $"{safePrefix}_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext}";
            string fullPath = Path.Combine(folder, fileName);
            await System.IO.File.WriteAllBytesAsync(fullPath, header);
            string relativeUrl = $"/uploads/payment-proofs/{fileName}";

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                using var cmd = new SqlCommand("sp_GuiMinhChungChuyenKhoan", conn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                cmd.Parameters.AddWithValue("@AnhUrl", relativeUrl);
                cmd.Parameters.AddWithValue("@PNR", maDatCho);
                cmd.Parameters.AddWithValue("@BaoGia", signature);
                cmd.Parameters.AddWithValue("@GhiChu", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
                await cmd.ExecuteNonQueryAsync();

                // Tự động phân công giao dịch cho Nhân viên Thu ngân (RoleID = 2) kèm SLA 4 giờ + thông báo realtime
                var assign = await _assignment.PhanCongTuDongAsync(
                    "DUYET_CHUYEN_KHOAN",
                    maGiaoDich,
                    targetRoleId: 2,
                    tieuDeThongBao: $"Duyệt chuyển khoản {maDatCho} ({soTien:N0}đ)",
                    noiDungThongBao: $"Khách {User.GetDisplayName()} vừa tải ảnh minh chứng chuyển khoản cho PNR {maDatCho}, giao dịch {maGiaoDich}.",
                    duongDanXuLy: "/Admin/ThuNgan",
                    slaMinutesOverride: 240);

                await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                {
                    maDatCho,
                    status = "Chờ duyệt",
                    message = $"Đã nhận ảnh xác nhận chuyển khoản, đã phân công Thu ngân {assign.TenNVDuocGiao ?? "trực ca"} kiểm tra!"
                });

                await _audit.LogAsync(User.GetUserType() ?? "KH", User.GetUserId(), User.GetDisplayName(),
                    "UPLOAD_PAYMENT_PROOF", "GiaoDichThanhToan", maGiaoDich, null,
                    new { maDatCho, relativeUrl, assign.MaNVDuocGiao }, ClientIp());

                TempData["Success"] = $"Đã gửi ảnh xác nhận chuyển khoản cho mã PNR {maDatCho}! Giao dịch đã được giao cho Thu ngân {assign.TenNVDuocGiao ?? "trực ca"} kiểm tra và xuất vé.";
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction("Payment", "Booking", new { maDatCho, maGD = maGiaoDich });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeVoucher(string maDatCho, string maGiaoDich, string? maKM)
        {
            string? code = string.IsNullOrWhiteSpace(maKM) ? null : maKM.Trim().ToUpperInvariant();
            if (code?.Length > 20)
            {
                TempData["Error"] = "Mã voucher tối đa 20 ký tự.";
                return PaymentPage(maDatCho, maGiaoDich);
            }
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            await using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                using var cmd = new SqlCommand("dbo.sp_DoiVoucherDonCho", conn, tx) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PNR", maDatCho);
                cmd.Parameters.AddWithValue("@GD", maGiaoDich);
                cmd.Parameters.AddWithValue("@KH", User.GetUserId()!);
                cmd.Parameters.Add("@MaKM", SqlDbType.VarChar, 20).Value = (object?)code ?? DBNull.Value;
                if (await cmd.ExecuteScalarAsync() is not decimal amount)
                    throw new InvalidOperationException("Thiếu kết quả cập nhật voucher.");
                using var refresh = new SqlCommand("""
                    UPDATE dbo.GiaoDichThanhToan SET SoTien=@Tien, Signature=@Sig, QrImageUrl=@QR, NgayCapNhat=GETDATE()
                    WHERE MaGiaoDich=@GD AND MaDatCho=@PNR AND TrangThai=N'Chờ thanh toán';
                    """, conn, tx);
                refresh.Parameters.AddWithValue("@Tien", amount);
                refresh.Parameters.AddWithValue("@Sig", _gateway.ComputeSignature(maGiaoDich, maDatCho, amount, "VE_MAY_BAY"));
                refresh.Parameters.AddWithValue("@QR", _gateway.BuildQrUrl(amount, $"{maDatCho} VE_MAY_BAY"));
                refresh.Parameters.AddWithValue("@GD", maGiaoDich);
                refresh.Parameters.AddWithValue("@PNR", maDatCho);
                await refresh.ExecuteNonQueryAsync();
                tx.Commit();
                TempData["Success"] = code == null ? "Đã gỡ voucher." : $"Đã áp dụng voucher {code}.";
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Number == 1205 ? "Đơn vừa được xử lý ở phiên khác. Vui lòng thử lại." : ex.Message;
            }
            return PaymentPage(maDatCho, maGiaoDich);
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Callback(string maGiaoDich, string maDatCho, string phuongThuc, string ketQua, string signature)
        {
            if (!_env.IsDevelopment()) return NotFound();
            string? channel = phuongThuc switch { "VNPAY" => "VNPay", "MOMO" => "Ví MoMo", _ => null };
            if (channel == null || ketQua is not ("SUCCESS" or "FAILED")) return BadRequest();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            var released = new List<(string Flight, int Seat)>();
            string result = "";
            bool replay = false;
            await using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                using var cmd = new SqlCommand("dbo.sp_ThanhToanMoPhong", conn) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@PNR", maDatCho);
                cmd.Parameters.AddWithValue("@GD", maGiaoDich);
                cmd.Parameters.AddWithValue("@KH", User.GetUserId()!);
                cmd.Parameters.AddWithValue("@BaoGia", signature);
                cmd.Parameters.AddWithValue("@PhuongThuc", channel);
                cmd.Parameters.AddWithValue("@KetQua", ketQua);
                cmd.Parameters.AddWithValue("@MaHD", $"HD{Guid.NewGuid():N}"[..15].ToUpperInvariant());
                using var rows = await cmd.ExecuteReaderAsync();
                do
                {
                    if (rows.GetName(0) == "Result")
                    {
                        if (await rows.ReadAsync())
                        {
                            result = rows.GetString(0);
                            replay = rows.GetBoolean(1);
                        }
                    }
                    else
                    {
                        while (await rows.ReadAsync())
                            released.Add((rows.GetString(0), rows.GetInt32(1)));
                    }
                } while (await rows.NextResultAsync());
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Number == 1205 ? "Giao dịch đang được xử lý. Vui lòng thử lại." : ex.Message;
                return PaymentPage(maDatCho, maGiaoDich);
            }

            if (result == "Thành công")
            {
                if (!replay)
                {
                    await _seats.BroadcastPaymentSeatsAsync(maDatCho, maGiaoDich, "VE_MAY_BAY");
                    await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated",
                        new { maDatCho, maGiaoDich, status = result });
                    await _notifications.GuiAsync("KH", User.GetUserId()!, "THANH_TOAN_THANH_CONG", $"Đã xuất vé {maDatCho}",
                        $"Thanh toán {channel} mô phỏng thành công. Vé và hóa đơn đã có trong hồ sơ.",
                        $"/Booking/Lookup?maDatCho={maDatCho}", maDatCho, guiEmail: true);
                }
                TempData["Success"] = $"Thanh toán {channel} mô phỏng đã được ghi nhận.";
            }
            else
            {
                foreach (var flight in released.GroupBy(s => s.Flight))
                    await _seats.BroadcastSeatChangeAsync(flight.Key, flight.Select(s => s.Seat).ToArray(), false, "available");
                await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated",
                    new { maDatCho, maGiaoDich, status = "Hết hạn giữ chỗ" });
                TempData["Error"] = $"Thanh toán mô phỏng {result.ToLowerInvariant()}. Đơn giữ chỗ đã kết thúc.";
            }
            await _audit.LogAsync("KH", User.GetUserId(), User.GetDisplayName(), "DEMO_PAYMENT", "GiaoDichThanhToan",
                maGiaoDich, null, new { maDatCho, channel, result, replay }, ClientIp());
            return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
        }

        private IActionResult PaymentPage(string pnr, string gd) =>
            RedirectToAction("Payment", "Booking", new { maDatCho = pnr, maGD = gd });

        // Endpoint Webhook thực tế cho cổng thanh toán bên ngoài (không dùng AntiForgery, bắt buộc HMAC + chống replay + IP allow-list)
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        [HttpPost("/api/payment/webhook")]
        public async Task<IActionResult> Webhook([FromBody] PaymentWebhookPayload payload)
        {
            if (!_config.GetValue<bool>("PaymentGateway:EnableWebhook")) return NotFound();
            string ip = ClientIp();
            var allowedIps = _config.GetSection("PaymentGateway:AllowedWebhookIps").Get<string[]>();
            if (allowedIps == null || !allowedIps.Contains(ip))
            {
                await _audit.LogAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_IP_REJECTED", "GiaoDichThanhToan", payload?.MaGiaoDich, null, new { IP = ip }, ip);
                return StatusCode(StatusCodes.Status403Forbidden, new { ok = false, error = "IP không nằm trong danh sách được phép." });
            }

            if (payload == null || string.IsNullOrWhiteSpace(payload.MaGiaoDich) || string.IsNullOrWhiteSpace(payload.MaDatCho))
                return BadRequest(new { ok = false, error = "Thiếu dữ liệu giao dịch." });

            // Chống replay bằng timestamp (mặc định dung sai ±300 giây)
            int tolerance = _config.GetValue<int>("PaymentGateway:WebhookToleranceSeconds", 300);
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (Math.Abs(nowUnix - payload.Timestamp) > tolerance)
            {
                await _audit.LogAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_REPLAY_EXPIRED", "GiaoDichThanhToan", payload.MaGiaoDich,
                    null, new { payload.Timestamp, Now = nowUnix }, ip);
                return Unauthorized(new { ok = false, error = "Timestamp webhook đã quá hạn (chống replay)." });
            }

            var res = await _paymentService.ConfirmTransactionAsync(
                payload.MaGiaoDich, payload.MaDatCho, payload.LoaiGiaoDich, payload.SoTien,
                payload.PhuongThuc ?? "VietQR Webhook", payload.KetQua, payload.Signature, ip);

            if (res.FinalState == "INVALID_SIGNATURE")
                return Unauthorized(new { ok = false, error = res.ErrorMessage });

            return Ok(new
            {
                ok = res.Success,
                maGiaoDich = payload.MaGiaoDich,
                maDatCho = payload.MaDatCho,
                trangThai = res.FinalState,
                idempotentReplay = res.IdempotentReplay,
                error = res.ErrorMessage
            });
        }
    }
}
