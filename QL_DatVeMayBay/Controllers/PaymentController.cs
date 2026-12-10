using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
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
        private readonly IAuditService _audit;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly IWebHostEnvironment _env;
        private readonly ISeatService _seats;
        private readonly INotificationService _notifications;
        private readonly IPublicTunnelService _tunnel;
        private readonly ILogger<PaymentController> _logger;

        public PaymentController(
            IConfiguration config,
            IPaymentGateway gateway,
            IPaymentService paymentService,
            IBookingService bookingService,
            IAuditService audit,
            IHubContext<SeatHub> hubContext,
            IWebHostEnvironment env, ISeatService seats, INotificationService notifications,
            IPublicTunnelService tunnel,
            ILogger<PaymentController> logger)
        {
            _config = config;
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _gateway = gateway;
            _paymentService = paymentService;
            _bookingService = bookingService;
            _audit = audit;
            _hubContext = hubContext;
            _env = env;
            _seats = seats;
            _notifications = notifications;
            _tunnel = tunnel;
            _logger = logger;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        private async Task<(bool Ok, string? Url, string? Error)> CreateQrSessionUrlAsync(string maGiaoDich, string maDatCho, bool forceNew = false)
        {
            string gd = maGiaoDich.Trim();
            string pnr = maDatCho.Trim().ToUpperInvariant();

            // Chờ tối đa 6 giây nếu đường hầm HTTPS công khai đang khởi động để mã QR đầu tiên quét được ngay từ mọi điện thoại
            if (string.IsNullOrWhiteSpace(_tunnel.PublicBaseUrl) && _tunnel.Status is "Starting" or "Reconnecting")
            {
                await _tunnel.WaitForPublicUrlAsync(TimeSpan.FromSeconds(6), HttpContext.RequestAborted);
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT TOP 1 DATEDIFF(SECOND, GETDATE(), HanThanhToan) AS RemSec
                FROM dbo.GiaoDichThanhToan
                WHERE MaGiaoDich = @GD AND MaDatCho = @PNR
                  AND TrangThai = N'Chờ thanh toán'
                  AND HanThanhToan > GETDATE();", conn);
            cmd.Parameters.AddWithValue("@GD", gd);
            cmd.Parameters.AddWithValue("@PNR", pnr);
            object? remObj = await cmd.ExecuteScalarAsync();
            if (remObj == null || remObj == DBNull.Value)
                return (false, null, "Giao dịch không còn ở trạng thái chờ thanh toán hoặc đã hết hạn.");

            int remSec = Math.Clamp(Convert.ToInt32(remObj), 60, 900);
            if (forceNew)
            {
                using var expireOld = new SqlCommand(@"
                    UPDATE dbo.PaymentQrSession
                    SET Status = N'Hết hạn', ConsumedAtUtc = COALESCE(ConsumedAtUtc, SYSUTCDATETIME())
                    WHERE MaGiaoDich = @GD AND ConsumedAtUtc IS NULL;", conn);
                expireOld.Parameters.AddWithValue("@GD", gd);
                await expireOld.ExecuteNonQueryAsync();
            }

            var (rawToken, tokenHash) = _gateway.CreateQrSessionToken();
            using (var ins = new SqlCommand(@"
                INSERT INTO dbo.PaymentQrSession (MaGiaoDich, MaDatCho, TokenHash, ExpiresAtUtc)
                VALUES (@GD, @PNR, @Hash, DATEADD(SECOND, @Sec, SYSUTCDATETIME()));", conn))
            {
                ins.Parameters.AddWithValue("@GD", gd);
                ins.Parameters.AddWithValue("@PNR", pnr);
                ins.Parameters.AddWithValue("@Hash", tokenHash);
                ins.Parameters.AddWithValue("@Sec", remSec);
                await ins.ExecuteNonQueryAsync();
            }

            string url = $"{_gateway.ResolvePublicBaseUrl(Request)}/Payment/MobileConfirm?token={Uri.EscapeDataString(rawToken)}";
            return (true, url, null);
        }

        [Authorize]
        [HttpGet("/Payment/TunnelStatus")]
        public IActionResult TunnelStatus()
        {
            string? pub = _tunnel.PublicBaseUrl;
            return Json(new
            {
                ready = !string.IsNullOrWhiteSpace(pub),
                publicUrl = pub,
                provider = _tunnel.Provider,
                status = _tunnel.Status
            });
        }

        [Authorize]
        [HttpGet("/Payment/QrImage")]
        public async Task<IActionResult> QrImage(string maGiaoDich, string maDatCho, bool forceNew = false)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDich) || string.IsNullOrWhiteSpace(maDatCho))
                return BadRequest();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            var (ok, url, _) = await CreateQrSessionUrlAsync(maGiaoDich, maDatCho, forceNew);
            if (!ok || string.IsNullOrEmpty(url)) return NotFound();

            byte[] png = _gateway.GeneratePngQrCode(url, 12);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(png, "image/png");
        }

        [Authorize]
        [HttpGet("/Payment/QrDownload")]
        public async Task<IActionResult> QrDownload(string maGiaoDich, string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDich) || string.IsNullOrWhiteSpace(maDatCho))
                return BadRequest();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            var (ok, url, _) = await CreateQrSessionUrlAsync(maGiaoDich, maDatCho, forceNew: false);
            if (!ok || string.IsNullOrEmpty(url)) return NotFound();

            byte[] png = _gateway.GeneratePngQrCode(url, 14);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(png, "image/png", $"SkyVN-QR-{maDatCho.Trim().ToUpperInvariant()}.png");
        }

        [Authorize]
        [HttpGet("/Payment/QrLink")]
        public async Task<IActionResult> QrLink(string maGiaoDich, string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDich) || string.IsNullOrWhiteSpace(maDatCho))
                return BadRequest(new { ok = false });
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            var (ok, url, err) = await CreateQrSessionUrlAsync(maGiaoDich, maDatCho, forceNew: false);
            if (!ok || string.IsNullOrEmpty(url))
                return NotFound(new { ok = false, message = err });

            // Link nội bộ theo host hiện tại để mở test trực tiếp trên cùng máy tính
            string localUrl = url;
            if (Uri.TryCreate(url, UriKind.Absolute, out var parsed))
                localUrl = $"{Request.Scheme}://{Request.Host}{parsed.PathAndQuery}";

            return Json(new
            {
                ok = true,
                url,
                localUrl,
                isPublic = _gateway.IsPublicInternetUrl(url),
                provider = _tunnel.Provider,
                tunnelStatus = _tunnel.Status
            });
        }

        [AllowAnonymous]
        [HttpGet("/Payment/MobileConfirm")]
        public async Task<IActionResult> MobileConfirm(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                ViewBag.Error = "Mã QR không hợp lệ hoặc bị thiếu thông tin phiên.";
                return View();
            }

            string tokenHash = _gateway.HashQrToken(token);
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT TOP 1 s.Status, s.ExpiresAtUtc, s.ConsumedAtUtc,
                       g.MaGiaoDich, g.MaDatCho, g.LoaiGiaoDich, g.SoTien, g.NoiDungCK, g.TrangThai, g.HanThanhToan,
                       p.NguoiLienHe, p.TrangThai AS TrangThaiPNR
                FROM dbo.PaymentQrSession s
                JOIN dbo.GiaoDichThanhToan g ON s.MaGiaoDich = g.MaGiaoDich
                JOIN dbo.PhieuDatCho p ON s.MaDatCho = p.MaDatCho
                WHERE s.TokenHash = @Hash;", conn);
            cmd.Parameters.AddWithValue("@Hash", tokenHash);
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync())
            {
                ViewBag.Error = "Phiên mã QR không tồn tại hoặc đã bị thay thế bởi mã mới.";
                return View();
            }

            DateTime expiresAtUtc = rd.GetDateTime(1);
            bool consumed = !rd.IsDBNull(2);
            string txState = rd.GetString(8);
            DateTime hanTT = rd.GetDateTime(9);

            ViewBag.Token = token;
            ViewBag.MaGiaoDich = rd.GetString(3);
            ViewBag.MaDatCho = rd.GetString(4);
            ViewBag.LoaiGiaoDich = rd.GetString(5);
            ViewBag.SoTien = rd.GetDecimal(6);
            ViewBag.NoiDungCK = rd.IsDBNull(7) ? rd.GetString(4) : rd.GetString(7);
            ViewBag.TrangThaiGD = txState;
            ViewBag.NguoiLienHe = rd.IsDBNull(10) ? "" : rd.GetString(10);
            ViewBag.IsExpired = !consumed && (expiresAtUtc <= DateTime.UtcNow || hanTT <= DateTime.Now || txState is "Hết hạn" or "Đã hủy" or "Thất bại");
            ViewBag.IsAlreadyConfirmed = txState == "Thành công" || (consumed && txState == "Thành công");
            return View();
        }

        [AllowAnonymous]
        [HttpPost("/Payment/MobileConfirm")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MobileConfirmPost(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                ViewBag.Error = "Thiếu mã phiên QR.";
                return View("MobileConfirm");
            }

            string tokenHash = _gateway.HashQrToken(token);
            string ip = ClientIp();
            string? maGD = null, maDatCho = null, loaiGD = null, signature = null;
            decimal soTien = 0m;

            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                using var tx = conn.BeginTransaction();
                try
                {
                    using (var q = new SqlCommand(@"
                        SELECT g.MaGiaoDich, g.MaDatCho, g.LoaiGiaoDich, g.SoTien, g.TrangThai, g.HanThanhToan, g.Signature
                        FROM dbo.PaymentQrSession s WITH (UPDLOCK, HOLDLOCK)
                        JOIN dbo.GiaoDichThanhToan g WITH (UPDLOCK, HOLDLOCK) ON s.MaGiaoDich = g.MaGiaoDich
                        WHERE s.TokenHash = @H;", conn, tx))
                    {
                        q.Parameters.AddWithValue("@H", tokenHash);
                        using var rd = await q.ExecuteReaderAsync();
                        if (!await rd.ReadAsync())
                        {
                            DatabaseHelper.SafeRollback(tx);
                            ViewBag.Error = "Mã QR không tồn tại hoặc không hợp lệ.";
                            return View("MobileConfirm");
                        }
                        maGD = rd.GetString(0);
                        maDatCho = rd.GetString(1);
                        loaiGD = rd.GetString(2);
                        soTien = rd.GetDecimal(3);
                        string txState = rd.GetString(4);
                        DateTime hanTT = rd.GetDateTime(5);
                        signature = rd.IsDBNull(6) ? null : rd.GetString(6);
                        if (txState == "Thành công")
                        {
                            DatabaseHelper.SafeRollback(tx);
                            ViewBag.MaGiaoDich = maGD;
                            ViewBag.MaDatCho = maDatCho;
                            ViewBag.LoaiGiaoDich = loaiGD;
                            ViewBag.SoTien = soTien;
                            ViewBag.IsAlreadyConfirmed = true;
                            return View("MobileConfirm");
                        }
                        if (txState != "Chờ thanh toán" || hanTT <= DateTime.Now)
                        {
                            DatabaseHelper.SafeRollback(tx);
                            ViewBag.Error = $"Giao dịch đang ở trạng thái '{txState}' hoặc đã hết hạn thanh toán.";
                            return View("MobileConfirm");
                        }
                    }

                    using (var claim = new SqlCommand(@"
                        UPDATE dbo.PaymentQrSession
                        SET Status = N'Đã xác nhận trên điện thoại',
                            ConsumedAtUtc = SYSUTCDATETIME(),
                            MobileConfirmedAtUtc = SYSUTCDATETIME(),
                            MobileIp = @Ip
                        WHERE TokenHash = @H AND ConsumedAtUtc IS NULL AND ExpiresAtUtc > SYSUTCDATETIME();", conn, tx))
                    {
                        claim.Parameters.AddWithValue("@H", tokenHash);
                        claim.Parameters.AddWithValue("@Ip", ip);
                        if (await claim.ExecuteNonQueryAsync() != 1)
                        {
                            DatabaseHelper.SafeRollback(tx);
                            ViewBag.Error = "Mã QR này đã được sử dụng hoặc đã hết hạn.";
                            return View("MobileConfirm");
                        }
                    }

                    tx.Commit();
                }
                catch (Exception ex)
                {
                    DatabaseHelper.SafeRollback(tx);
                    _logger.LogError(ex, "Lỗi xác nhận phiên QR MobileConfirmPost.");
                    ViewBag.Error = "Không thể xác nhận chuyển khoản lúc này. Vui lòng thử lại.";
                    return View("MobileConfirm");
                }
            }

            // Gọi ConfirmTransactionAsync để xuất vé / hoàn tất đổi vé (DOI_VE) / thanh toán dịch vụ, lập Hóa đơn & đẩy SignalR realtime về PC
            string validSig = string.IsNullOrWhiteSpace(signature)
                ? _gateway.ComputeSignature(maGD!, maDatCho!, soTien, loaiGD!)
                : signature;

            var res = await _paymentService.ConfirmTransactionAsync(
                maGD!, maDatCho!, loaiGD!, soTien,
                "Chuyển khoản ngân hàng (VietQR)", "SUCCESS", validSig, ip);

            if (!res.Success)
            {
                ViewBag.Error = res.ErrorMessage ?? "Không thể hoàn tất thanh toán giao dịch.";
                return View("MobileConfirm");
            }

            // Liên kết đồng bộ tới Admin (Role 1) & Thu ngân (Role 2) qua Thông báo realtime + Nhật ký hệ thống
            string loaiLabel = loaiGD switch
            {
                "DOI_VE" => "Phụ phí đổi vé",
                "DICH_VU" => "Dịch vụ bổ sung",
                _ => "Đặt vé máy bay"
            };
            try
            {
                await _notifications.GuiChoVaiTroAsync(1, "THANH_TOAN_MOBILE_QR",
                    $"Thu tiền QR thành công ({loaiLabel} • {maDatCho})",
                    $"Khách vừa xác nhận chuyển khoản QR trên điện thoại cho {maDatCho} ({soTien:N0}đ — Mã GD: {maGD}). Hệ thống đã ghi nhận doanh thu và xuất chứng từ.",
                    "/Admin/Dashboard", maDatCho, "Thông tin");
                await _notifications.GuiChoVaiTroAsync(2, "THANH_TOAN_MOBILE_QR",
                    $"Đã thu VietQR {soTien:N0}đ ({maDatCho})",
                    $"Giao dịch {maGD} ({loaiLabel}) đã hoàn tất qua Mobile QR và đồng bộ hóa đơn.",
                    "/Admin/ThuNgan", maDatCho, "Thông tin");

                await _audit.LogAsync("MOBILE_QR", tokenHash[..12], "Mobile Banking QR",
                    "MOBILE_QR_PAYMENT_SUCCESS", "GiaoDichThanhToan", maGD!,
                    new { TrangThai = "Chờ thanh toán" },
                    new { TrangThai = "Thành công", maDatCho, loaiGD, soTien, MobileIp = ip }, ip);
            }
            catch (Exception postEx)
            {
                _logger.LogError(postEx, "Lỗi hậu xử lý thông báo/nhật ký sau Mobile QR cho {PNR} ({GD})", maDatCho, maGD);
            }

            ViewBag.MaGiaoDich = maGD;
            ViewBag.MaDatCho = maDatCho;
            ViewBag.LoaiGiaoDich = loaiGD;
            ViewBag.SoTien = soTien;
            ViewBag.IsSuccessSubmit = true;
            return View("MobileConfirm");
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
                DatabaseHelper.SafeRollback(tx);
                TempData["Error"] = ex.Number == 1205 ? "Đơn vừa được xử lý ở phiên khác. Vui lòng thử lại." : DatabaseHelper.ExtractUserSqlMessage(ex);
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
                TempData["Error"] = ex.Number == 1205 ? "Giao dịch đang được xử lý. Vui lòng thử lại." : DatabaseHelper.ExtractUserSqlMessage(ex);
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

        [Authorize]
        [HttpGet("/Payment/Status")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Status(string maDatCho, string maGiaoDich)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT TrangThai FROM dbo.GiaoDichThanhToan WHERE MaDatCho=@PNR AND MaGiaoDich=@GD;", conn);
            cmd.Parameters.AddWithValue("@PNR", maDatCho);
            cmd.Parameters.AddWithValue("@GD", maGiaoDich);
            return await cmd.ExecuteScalarAsync() is string status ? Json(new { status }) : NotFound();
        }

        // Endpoint Webhook thực tế cho cổng thanh toán bên ngoài (không dùng AntiForgery, bắt buộc HMAC + chống replay + IP allow-list)
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        [HttpPost("/api/payment/webhook")]
        public async Task<IActionResult> Webhook([FromBody] PaymentWebhookPayload payload)
        {
            string? webhookSecret = _config["PaymentGateway:WebhookSecret"];
            if (!_config.GetValue<bool>("PaymentGateway:EnableWebhook") || string.IsNullOrWhiteSpace(webhookSecret) || webhookSecret.Length < 32)
                return NotFound();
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
            if (payload.Timestamp < nowUnix - tolerance || payload.Timestamp > nowUnix + tolerance)
            {
                await _audit.LogAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_REPLAY_EXPIRED", "GiaoDichThanhToan", payload.MaGiaoDich,
                    null, new { payload.Timestamp, Now = nowUnix }, ip);
                return Unauthorized(new { ok = false, error = "Timestamp webhook đã quá hạn (chống replay)." });
            }

            if (payload.SoTien <= 0 || payload.SoTien != decimal.Truncate(payload.SoTien)
                || payload.LoaiGiaoDich is not ("VE_MAY_BAY" or "DICH_VU" or "DOI_VE")
                || payload.KetQua != "SUCCESS") return BadRequest();

            string signed = FormattableString.Invariant($"{payload.Timestamp}|{payload.MaGiaoDich}|{payload.MaDatCho}|{payload.LoaiGiaoDich}|{payload.SoTien:0}|{payload.KetQua}");
            byte[] expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(webhookSecret), Encoding.UTF8.GetBytes(signed));
            byte[] supplied;
            try { supplied = Convert.FromHexString(payload.Signature ?? ""); }
            catch (FormatException) { return Unauthorized(); }
            if (!CryptographicOperations.FixedTimeEquals(expected, supplied)) return Unauthorized();

            string quoteSignature = _gateway.ComputeSignature(payload.MaGiaoDich, payload.MaDatCho, payload.SoTien, payload.LoaiGiaoDich);
            var res = await _paymentService.ConfirmTransactionAsync(
                payload.MaGiaoDich, payload.MaDatCho, payload.LoaiGiaoDich, payload.SoTien,
                "VietQR", payload.KetQua, quoteSignature, ip);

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
