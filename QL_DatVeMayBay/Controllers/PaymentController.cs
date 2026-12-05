using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;
using System.Security.Cryptography;
using System.Text;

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
        string Signature,
        string? MaGiaoDichNganHang = null);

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
        [HttpGet("/Payment/QrImage")]
        public async Task<IActionResult> QrImage(string maGiaoDich, string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDich) || string.IsNullOrWhiteSpace(maDatCho))
                return BadRequest();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT TOP 1 DATEDIFF(SECOND, GETDATE(), HanThanhToan) AS RemSec
                FROM dbo.GiaoDichThanhToan
                WHERE MaGiaoDich = @GD AND MaDatCho = @PNR
                  AND TrangThai IN (N'Chờ thanh toán', N'Chờ xác nhận ngân hàng')
                  AND HanThanhToan > GETDATE();", conn);
            cmd.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
            cmd.Parameters.AddWithValue("@PNR", maDatCho.Trim().ToUpperInvariant());
            object? remObj = await cmd.ExecuteScalarAsync();
            if (remObj == null || remObj == DBNull.Value)
                return NotFound();

            int remSec = Math.Clamp(Convert.ToInt32(remObj), 60, 900);

            // Chống spam sinh token QR: tối đa 6 phiên / phút / giao dịch; mỗi lần sinh mới thì QR cũ chưa dùng bị vô hiệu hóa
            using (var rate = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.PaymentQrSession
                WHERE MaGiaoDich = @GD AND CreatedAtUtc > DATEADD(MINUTE, -1, SYSUTCDATETIME());", conn))
            {
                rate.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
                if (Convert.ToInt32(await rate.ExecuteScalarAsync()) >= 6)
                    return StatusCode(StatusCodes.Status429TooManyRequests);
            }
            using (var expireOld = new SqlCommand(@"
                UPDATE dbo.PaymentQrSession SET Status = N'Hết hạn', ConsumedAtUtc = COALESCE(ConsumedAtUtc, SYSUTCDATETIME())
                WHERE MaGiaoDich = @GD AND ConsumedAtUtc IS NULL;", conn))
            {
                expireOld.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
                await expireOld.ExecuteNonQueryAsync();
            }
            var (rawToken, tokenHash) = _gateway.CreateQrSessionToken();

            using var ins = new SqlCommand(@"
                INSERT INTO dbo.PaymentQrSession (MaGiaoDich, MaDatCho, TokenHash, ExpiresAtUtc)
                VALUES (@GD, @PNR, @Hash, DATEADD(SECOND, @Sec, SYSUTCDATETIME()));", conn);
            ins.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
            ins.Parameters.AddWithValue("@PNR", maDatCho.Trim().ToUpperInvariant());
            ins.Parameters.AddWithValue("@Hash", tokenHash);
            ins.Parameters.AddWithValue("@Sec", remSec);
            await ins.ExecuteNonQueryAsync();

            string url = $"{_gateway.ResolvePublicBaseUrl(Request)}/Payment/MobileConfirm?token={Uri.EscapeDataString(rawToken)}";
            byte[] png = _gateway.GeneratePngQrCode(url);
            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(png, "image/png");
        }

        [Authorize]
        [HttpGet("/Payment/Status")]
        public async Task<IActionResult> Status(string maDatCho, string maGiaoDich)
        {
            if (string.IsNullOrWhiteSpace(maDatCho) || string.IsNullOrWhiteSpace(maGiaoDich))
                return BadRequest(new { ok = false });
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp()))
                return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT g.TrangThai, p.TrangThai AS TrangThaiPNR, g.HanThanhToan, g.LyDoTuChoi
                FROM dbo.GiaoDichThanhToan g
                JOIN dbo.PhieuDatCho p ON p.MaDatCho = g.MaDatCho
                WHERE g.MaGiaoDich = @GD AND g.MaDatCho = @PNR;", conn);
            cmd.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
            cmd.Parameters.AddWithValue("@PNR", maDatCho.Trim().ToUpperInvariant());
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync()) return NotFound(new { ok = false });

            return Json(new
            {
                ok = true,
                trangThai = rd.GetString(0),
                trangThaiPnr = rd.GetString(1),
                hanThanhToan = rd.GetDateTime(2).ToString("HH:mm dd/MM/yyyy"),
                lyDoTuChoi = rd.IsDBNull(3) ? null : rd.GetString(3)
            });
        }

        [AllowAnonymous]
        [HttpGet("/Payment/MobileConfirm")]
        public async Task<IActionResult> MobileConfirm(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                ViewBag.Error = "Mã QR không hợp lệ hoặc bị thiếu thông tin.";
                return View();
            }

            string tokenHash = _gateway.HashQrToken(token);
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT TOP 1 s.Status AS SessionStatus, s.ExpiresAtUtc, s.ConsumedAtUtc,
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
                ViewBag.Error = "Phiên QR không tồn tại hoặc đã bị thu hồi.";
                return View();
            }

            DateTime expiresAtUtc = rd.GetDateTime(1);
            bool consumed = !rd.IsDBNull(2);
            string txState = rd.GetString(8);
            DateTime hanTT = rd.GetDateTime(9);

            ViewBag.Token = token;
            ViewBag.SessionStatus = rd.GetString(0);
            ViewBag.MaGiaoDich = rd.GetString(3);
            ViewBag.MaDatCho = rd.GetString(4);
            ViewBag.LoaiGiaoDich = rd.GetString(5);
            ViewBag.SoTien = rd.GetDecimal(6);
            ViewBag.NoiDungCK = rd.IsDBNull(7) ? rd.GetString(4) : rd.GetString(7);
            ViewBag.TrangThaiGD = txState;
            ViewBag.NguoiLienHe = rd.IsDBNull(10) ? "" : rd.GetString(10);
            ViewBag.IsExpired = !consumed && (expiresAtUtc <= DateTime.UtcNow || hanTT <= DateTime.Now || txState is "Hết hạn" or "Đã hủy" or "Thất bại");
            ViewBag.IsAlreadyConfirmed = consumed || txState is "Chờ xác nhận ngân hàng" or "Chờ duyệt" or "Thành công";
            return View();
        }

        [AllowAnonymous]
        [HttpPost("/Payment/MobileConfirm")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MobileConfirmPost(string? token, string? ghiChu)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                ViewBag.Error = "Thiếu mã phiên QR.";
                return View("MobileConfirm");
            }
            if (!string.IsNullOrWhiteSpace(ghiChu) && ghiChu.Trim().Length > 200)
                ghiChu = ghiChu.Trim()[..200];

            string tokenHash = _gateway.HashQrToken(token);
            string ip = ClientIp();
            string? maGD = null;
            string? maDatCho = null;
            string? loaiGD = null;
            decimal soTien = 0m;
            string? maKH = null;

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                string? lookupPnr = null;
                using (var qLookup = new SqlCommand("SELECT MaGiaoDich, MaDatCho FROM dbo.PaymentQrSession WHERE TokenHash = @H;", conn, tx))
                {
                    qLookup.Parameters.AddWithValue("@H", tokenHash);
                    using var rdL = await qLookup.ExecuteReaderAsync();
                    if (await rdL.ReadAsync())
                    {
                        maGD = rdL.GetString(0);
                        lookupPnr = rdL.GetString(1);
                    }
                }
                if (string.IsNullOrEmpty(maGD) || string.IsNullOrEmpty(lookupPnr))
                {
                    tx.Rollback();
                    ViewBag.Error = "Mã QR không tồn tại hoặc không hợp lệ.";
                    return View("MobileConfirm");
                }

                // Khóa PhieuDatCho -> GiaoDichThanhToan -> PaymentQrSession theo đúng thứ tự chống deadlock
                string pnrState = "";
                using (var lockPnr = new SqlCommand("SELECT TrangThai, MaKH FROM dbo.PhieuDatCho WITH (UPDLOCK, HOLDLOCK) WHERE MaDatCho = @PNR;", conn, tx))
                {
                    lockPnr.Parameters.AddWithValue("@PNR", lookupPnr);
                    using var rdP = await lockPnr.ExecuteReaderAsync();
                    if (await rdP.ReadAsync())
                    {
                        pnrState = rdP.GetString(0);
                        maKH = rdP.IsDBNull(1) ? null : rdP.GetString(1);
                    }
                }

                string txState = "";
                DateTime hanTT = DateTime.MinValue;
                using (var lockGd = new SqlCommand("SELECT MaDatCho, LoaiGiaoDich, SoTien, TrangThai, HanThanhToan FROM dbo.GiaoDichThanhToan WITH (UPDLOCK, HOLDLOCK) WHERE MaGiaoDich = @GD;", conn, tx))
                {
                    lockGd.Parameters.AddWithValue("@GD", maGD);
                    using var rdG = await lockGd.ExecuteReaderAsync();
                    if (await rdG.ReadAsync())
                    {
                        maDatCho = rdG.GetString(0);
                        loaiGD = rdG.GetString(1);
                        soTien = rdG.GetDecimal(2);
                        txState = rdG.GetString(3);
                        hanTT = rdG.GetDateTime(4);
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
                        tx.Rollback();
                        ViewBag.Error = "Mã QR này đã được sử dụng hoặc đã hết hạn 15 phút.";
                        return View("MobileConfirm");
                    }
                }

                if (txState != "Chờ thanh toán" || hanTT <= DateTime.Now || (loaiGD == "VE_MAY_BAY" && pnrState != "Chờ thanh toán"))
                {
                    tx.Rollback();
                    ViewBag.Error = $"Giao dịch hiện ở trạng thái '{txState}' hoặc đã hết hạn giữ chỗ, không thể xác nhận.";
                    return View("MobileConfirm");
                }

                DateTime? minFlight = null;
                using (var qF = new SqlCommand("SELECT MIN(cb.NgayGioBay) FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaDatCho = @PNR AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé');", conn, tx))
                {
                    qF.Parameters.AddWithValue("@PNR", maDatCho!);
                    object? fObj = await qF.ExecuteScalarAsync();
                    if (fObj != null && fObj != DBNull.Value) minFlight = Convert.ToDateTime(fObj);
                }
                if (minFlight.HasValue && minFlight.Value < DateTime.Now.AddMinutes(60))
                {
                    tx.Rollback();
                    ViewBag.Error = "Chuyến bay còn dưới 60 phút trước giờ cất cánh, vui lòng thanh toán trực tiếp tại quầy sân bay.";
                    return View("MobileConfirm");
                }

                // Giới hạn số PNR đang chờ đối soát của cùng khách (chống chiếm ghế hàng loạt chỉ bằng cách quét QR)
                if (!string.IsNullOrEmpty(maKH))
                {
                    using var qPending = new SqlCommand(@"
                        SELECT COUNT(*) FROM dbo.PhieuDatCho
                        WHERE MaKH = @KH AND TrangThai = N'Chờ duyệt thanh toán' AND MaDatCho <> @PNR;
                        ", conn, tx);
                    qPending.Parameters.AddWithValue("@KH", maKH);
                    qPending.Parameters.AddWithValue("@PNR", maDatCho!);
                    int maxPending = _config.GetValue<int>("Payment:MaxPendingPnrPerCustomer", 3);
                    if (Convert.ToInt32(await qPending.ExecuteScalarAsync()) >= maxPending)
                    {
                        tx.Rollback();
                        ViewBag.Error = "Tài khoản đang có quá nhiều đơn chờ đối soát thanh toán. Vui lòng chờ Thu ngân xử lý trước khi xác nhận thêm.";
                        return View("MobileConfirm");
                    }
                }

                // Hạn ngắn cho nhánh Mobile QR chưa có biên lai (mặc định 30 phút, cấu hình HanDuyetMobileQrPhut), không phải 4 giờ
                int hanPhut = 30;
                using (var qCfg = new SqlCommand("SELECT TRY_CONVERT(int, GiaTri) FROM dbo.CauHinhHeThong WHERE MaCauHinh = 'HanDuyetMobileQrPhut';", conn, tx))
                {
                    object? cfg = await qCfg.ExecuteScalarAsync();
                    if (cfg != null && cfg != DBNull.Value) hanPhut = Math.Clamp(Convert.ToInt32(cfg), 5, 240);
                }
                DateTime hanDuyet = DateTime.Now.AddMinutes(hanPhut);
                if (minFlight.HasValue && hanDuyet > minFlight.Value.AddMinutes(-60))
                    hanDuyet = minFlight.Value.AddMinutes(-60);

                using (var upGd = new SqlCommand(@"
                    UPDATE dbo.GiaoDichThanhToan
                    SET TrangThai = N'Chờ xác nhận ngân hàng',
                        PhuongThuc = N'Chuyển khoản ngân hàng (VietQR)',
                        HanDuyetMinhChung = @HanDuyet,
                        GhiChu = COALESCE(@Note, GhiChu),
                        NgayCapNhat = GETDATE()
                    WHERE MaGiaoDich = @GD;", conn, tx))
                {
                    upGd.Parameters.AddWithValue("@HanDuyet", hanDuyet);
                    upGd.Parameters.AddWithValue("@Note", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : $"Mobile QR: {ghiChu.Trim()}");
                    upGd.Parameters.AddWithValue("@GD", maGD);
                    await upGd.ExecuteNonQueryAsync();
                }

                using (var expireSiblings = new SqlCommand("UPDATE dbo.PaymentQrSession SET Status = N'Hết hạn', ConsumedAtUtc = COALESCE(ConsumedAtUtc, SYSUTCDATETIME()) WHERE MaGiaoDich = @GD AND ConsumedAtUtc IS NULL;", conn, tx))
                {
                    expireSiblings.Parameters.AddWithValue("@GD", maGD);
                    await expireSiblings.ExecuteNonQueryAsync();
                }

                if (loaiGD == "VE_MAY_BAY")
                {
                    using var upPnr = new SqlCommand("UPDATE dbo.PhieuDatCho SET TrangThai = N'Chờ duyệt thanh toán' WHERE MaDatCho = @PNR AND TrangThai = N'Chờ thanh toán';", conn, tx);
                    upPnr.Parameters.AddWithValue("@PNR", maDatCho!);
                    await upPnr.ExecuteNonQueryAsync();
                }

                await _audit.LogInTransactionAsync(conn, tx, "MOBILE_QR", tokenHash[..12], "MobileQRConfirm",
                    "MOBILE_QR_CONFIRM", "GiaoDichThanhToan", maGD,
                    new { TrangThai = txState },
                    new { TrangThai = "Chờ xác nhận ngân hàng", maDatCho, soTien, MobileIp = ip }, ip);

                tx.Commit();
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { }
                // Không lộ ex.Message cho người ẩn danh; chỉ ghi nhật ký nội bộ
                try { await _audit.LogAsync("ANONYMOUS", null, "MobileQR", "MOBILE_QR_ERROR", "GiaoDichThanhToan", maGD ?? "?", null, new { Error = ex.GetType().Name }, ip); } catch { }
                ViewBag.Error = "Không thể xác nhận giao dịch trên điện thoại lúc này. Vui lòng thử lại hoặc liên hệ Thu ngân.";
                return View("MobileConfirm");
            }

            var assign = await _assignment.PhanCongTuDongAsync(
                "DUYET_CHUYEN_KHOAN",
                maGD!,
                targetRoleId: 2,
                tieuDeThongBao: $"Đối soát Mobile QR {maDatCho} ({soTien:N0}đ)",
                noiDungThongBao: $"Khách vừa bấm xác nhận chuyển khoản trên điện thoại cho PNR {maDatCho}, giao dịch {maGD}. Cần Thu ngân kiểm tra sao kê.",
                duongDanXuLy: "/Admin/ThuNgan",
                slaMinutesOverride: 25);

            await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
            {
                maDatCho,
                maGiaoDich = maGD,
                status = "Chờ xác nhận ngân hàng",
                message = $"Điện thoại đã xác nhận chuyển khoản! Đã chuyển Thu ngân {assign.TenNVDuocGiao ?? "trực ca"} đối soát ngân hàng."
            });

            if (!string.IsNullOrEmpty(maKH))
            {
                await _notifications.GuiAsync("KH", maKH, "MOBILE_QR_CONFIRMED",
                    $"Đã ghi nhận xác nhận trên điện thoại cho {maDatCho}",
                    $"Giao dịch {maGD} ({soTien:N0}đ) đang ở trạng thái Chờ xác nhận ngân hàng. Thu ngân sẽ đối soát sao kê và xuất vé trong ít phút.",
                    $"/Booking/Payment?maDatCho={maDatCho}&maGD={maGD}", maDatCho);
            }

            ViewBag.MaGiaoDich = maGD;
            ViewBag.MaDatCho = maDatCho;
            ViewBag.SoTien = soTien;
            ViewBag.IsSuccessSubmit = true;
            return View("MobileConfirm");
        }

        [Authorize]
        [HttpGet("/Payment/ProofImage/{id:int}")]
        public async Task<IActionResult> ProofImage(int id)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT MaDatCho, FileNameStored FROM dbo.MinhChungThanhToan WHERE MaMinhChung = @Id;", conn);
            cmd.Parameters.AddWithValue("@Id", id);
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync()) return NotFound();
            string maDatCho = rd.GetString(0);
            string storedName = Path.GetFileName(rd.GetString(1));
            await rd.CloseAsync();

            bool isAuthorized = User.HasStaffRole(2) || await _bookingService.IsCustomerOwnerAsync(User, maDatCho, ClientIp());
            if (!isAuthorized)
            {
                await _audit.LogAsync(User.GetUserType() ?? "UNKNOWN", User.GetUserId(), User.GetDisplayName(),
                    "IDOR_BLOCKED", "MinhChungThanhToan", id.ToString(), null, new { maDatCho }, ClientIp());
                return Forbid();
            }

            string privatePath = Path.Combine(_env.ContentRootPath, "App_Data", "uploads", "payment-proofs", storedName);
            // Không còn fallback sang wwwroot: chứng từ tài chính chỉ phục vụ qua action đã kiểm quyền (ChatGPT 1.4)
            string? resolved = System.IO.File.Exists(privatePath) ? privatePath : null;
            if (resolved == null) return NotFound();

            string mime = Path.GetExtension(storedName).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            };
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "no-store";
            return PhysicalFile(resolved, mime);
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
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
            if (!await _bookingService.IsCustomerOwnerAsync(User, maDatCho, ClientIp()))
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

            string folder = Path.Combine(_env.ContentRootPath, "App_Data", "uploads", "payment-proofs");
            Directory.CreateDirectory(folder);
            string safePrefix = string.Concat(maDatCho.Where(char.IsLetterOrDigit));
            string fileName = $"{safePrefix}_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext}";
            string fullPath = Path.Combine(folder, fileName);
            await System.IO.File.WriteAllBytesAsync(fullPath, header);

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                int maMinhChung = 0;
                using (var cmd = new SqlCommand("sp_GuiMinhChungChuyenKhoan", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                    cmd.Parameters.AddWithValue("@AnhUrl", fileName);
                    cmd.Parameters.AddWithValue("@PNR", maDatCho);
                    cmd.Parameters.AddWithValue("@BaoGia", signature);
                    cmd.Parameters.AddWithValue("@GhiChu", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
                    cmd.Parameters.AddWithValue("@LoaiNguoiGui", "KH");
                    cmd.Parameters.AddWithValue("@MaNguoiGui", User.GetUserId()!);
                    using var rd = await cmd.ExecuteReaderAsync();
                    if (await rd.ReadAsync() && rd.FieldCount > 3 && !rd.IsDBNull(3))
                        maMinhChung = Convert.ToInt32(rd.GetValue(3));
                }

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
                    maGiaoDich,
                    status = "Chờ duyệt",
                    message = $"Đã nhận ảnh xác nhận chuyển khoản, đã phân công Thu ngân {assign.TenNVDuocGiao ?? "trực ca"} kiểm tra!"
                });

                await _audit.LogAsync("KH", User.GetUserId(), User.GetDisplayName(),
                    "UPLOAD_PAYMENT_PROOF", "GiaoDichThanhToan", maGiaoDich, null,
                    new { maDatCho, maMinhChung, fileName, assign.MaNVDuocGiao }, ClientIp());

                TempData["Success"] = $"Đã gửi ảnh xác nhận chuyển khoản cho mã PNR {maDatCho}! Giao dịch đã được giao cho Thu ngân {assign.TenNVDuocGiao ?? "trực ca"} kiểm tra và xuất vé.";
            }
            catch (SqlException ex)
            {
                try { if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath); } catch { }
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
            if (!await _bookingService.IsCustomerOwnerAsync(User, maDatCho, ClientIp()))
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
            if (!await _bookingService.IsCustomerOwnerAsync(User, maDatCho, ClientIp()))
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
            return RedirectToAction("Lookup", "Booking", new { maDatCho });
        }

        private IActionResult PaymentPage(string pnr, string gd) =>
            RedirectToAction("Payment", "Booking", new { maDatCho = pnr, maGD = gd });

        // Endpoint Webhook thực tế cho cổng thanh toán bên ngoài (không dùng AntiForgery, bắt buộc HMAC + chống replay + IP allow-list)
        // Quy trình nguyên tử: xác thực -> ĐĂNG KÝ sự kiện (INSERT trước, unique key) -> xử lý -> cập nhật trạng thái sự kiện.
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

            string? normResult = payload.KetQua?.Trim().ToUpperInvariant() switch
            {
                "SUCCESS" => "SUCCESS",
                "FAILED" => "FAILED",
                _ => null
            };
            if (normResult == null)
                return BadRequest(new { ok = false, error = "KetQua chỉ chấp nhận SUCCESS hoặc FAILED." });

            // SUCCESS bắt buộc có mã tham chiếu ngân hàng ổn định để làm khóa chống replay & đối soát sao kê
            string? bankRef = string.IsNullOrWhiteSpace(payload.MaGiaoDichNganHang) ? null : payload.MaGiaoDichNganHang.Trim();
            if (normResult == "SUCCESS" && bankRef == null)
                return BadRequest(new { ok = false, error = "Webhook SUCCESS bắt buộc có MaGiaoDichNganHang." });
            if (bankRef != null && bankRef.Length > 100)
                return BadRequest(new { ok = false, error = "MaGiaoDichNganHang quá dài." });

            // Chống replay bằng timestamp (mặc định dung sai ±300 giây)
            int tolerance = _config.GetValue<int>("PaymentGateway:WebhookToleranceSeconds", 300);
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (Math.Abs(nowUnix - payload.Timestamp) > tolerance)
            {
                await _audit.LogAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_REPLAY_EXPIRED", "GiaoDichThanhToan", payload.MaGiaoDich,
                    null, new { payload.Timestamp, Now = nowUnix }, ip);
                return Unauthorized(new { ok = false, error = "Timestamp webhook đã quá hạn (chống replay)." });
            }

            if (!_gateway.VerifyWebhookSignature(payload.MaGiaoDich, payload.MaDatCho, payload.SoTien,
                payload.LoaiGiaoDich, normResult, payload.Timestamp, bankRef, payload.Signature))
            {
                await _audit.LogAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_INVALID_SIGNATURE", "GiaoDichThanhToan", payload.MaGiaoDich,
                    null, new { payload.MaDatCho, payload.SoTien, payload.MaGiaoDichNganHang }, ip);
                return Unauthorized(new { ok = false, error = "Chữ ký HMAC webhook không hợp lệ." });
            }

            // Khóa sự kiện ổn định, KHÔNG phụ thuộc timestamp: SUCCESS theo mã ngân hàng, FAILED theo mã giao dịch
            string providerTxnId = bankRef ?? $"FAILED|{payload.MaGiaoDich}";
            if (providerTxnId.Length > 120) providerTxnId = providerTxnId[..120];
            string payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{payload.MaGiaoDich}|{payload.MaDatCho}|{payload.LoaiGiaoDich}|{Math.Round(payload.SoTien, 0):0}|{normResult}|{bankRef ?? ""}"))).ToLowerInvariant();
            const string provider = "VIETQR_SANDBOX";

            long eventId;
            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                try
                {
                    using var ins = new SqlCommand(@"
                        INSERT INTO dbo.WebhookEvent (Provider, ProviderTxnId, MaGiaoDich, SoTien, KetQua, PayloadHash, ClientIp, ProcessedState)
                        OUTPUT inserted.EventId
                        VALUES (@P, @Pid, @GD, @Tien, @KQ, @Hash, @Ip, N'Đang xử lý');", conn);
                    ins.Parameters.AddWithValue("@P", provider);
                    ins.Parameters.AddWithValue("@Pid", providerTxnId);
                    ins.Parameters.AddWithValue("@GD", payload.MaGiaoDich);
                    ins.Parameters.AddWithValue("@Tien", payload.SoTien);
                    ins.Parameters.AddWithValue("@KQ", normResult);
                    ins.Parameters.AddWithValue("@Hash", payloadHash);
                    ins.Parameters.AddWithValue("@Ip", ip);
                    eventId = Convert.ToInt64(await ins.ExecuteScalarAsync());
                }
                catch (SqlException ex) when (ex.Number is 2601 or 2627)
                {
                    // Đã có sự kiện cùng khóa: so sánh payload hash rồi mới coi là replay hợp lệ
                    using var sel = new SqlCommand(@"
                        SELECT EventId, PayloadHash, ProcessedState, ReceivedAtUtc FROM dbo.WebhookEvent
                        WHERE Provider = @P AND ProviderTxnId = @Pid;", conn);
                    sel.Parameters.AddWithValue("@P", provider);
                    sel.Parameters.AddWithValue("@Pid", providerTxnId);
                    long existingId; string existingHash, existingState; DateTime receivedUtc;
                    using (var rd = await sel.ExecuteReaderAsync())
                    {
                        if (!await rd.ReadAsync()) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { ok = false, error = "Thử lại sau." });
                        existingId = rd.GetInt64(0); existingHash = rd.GetString(1); existingState = rd.GetString(2); receivedUtc = rd.GetDateTime(3);
                    }

                    if (!string.Equals(existingHash, payloadHash, StringComparison.OrdinalIgnoreCase))
                    {
                        await _audit.LogCriticalAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_PAYLOAD_MISMATCH", "WebhookEvent", existingId.ToString(),
                            null, new { payload.MaGiaoDich, payload.MaDatCho, payload.SoTien, providerTxnId }, diaChiIp: ip,
                            reason: "Cùng mã giao dịch ngân hàng nhưng nội dung webhook khác sự kiện gốc", result: "BLOCKED");
                        return StatusCode(StatusCodes.Status409Conflict, new { ok = false, error = "Mã giao dịch ngân hàng đã được dùng cho một nội dung khác." });
                    }

                    if (existingState == "Đang xử lý")
                    {
                        // Sự kiện treo do tiến trình trước chết giữa chừng (>2 phút) thì cho xử lý lại; còn lại trả 409 để nhà cung cấp retry
                        if (receivedUtc > DateTime.UtcNow.AddMinutes(-2))
                            return StatusCode(StatusCodes.Status409Conflict, new { ok = false, error = "Sự kiện đang được xử lý, vui lòng thử lại." });
                        eventId = existingId;
                    }
                    else
                    {
                        return Ok(new
                        {
                            ok = existingState == "Thành công",
                            maGiaoDich = payload.MaGiaoDich,
                            maDatCho = payload.MaDatCho,
                            trangThai = existingState,
                            idempotentReplay = true,
                            error = existingState == "Thành công" ? null : $"Webhook đã xử lý trước đó với trạng thái: {existingState}"
                        });
                    }
                }
            }

            var res = await _paymentService.ConfirmTransactionAsync(
                payload.MaGiaoDich, payload.MaDatCho, payload.LoaiGiaoDich, payload.SoTien,
                payload.PhuongThuc ?? "VietQR Webhook", normResult, payload.Signature, ip,
                maGiaoDichNganHang: bankRef, isWebhook: true, timestamp: payload.Timestamp);

            if (res.FinalState is "ERROR" or "INVALID_SIGNATURE" or "INVALID_RESULT")
            {
                // Lỗi tạm thời / không xử lý được: gỡ khóa sự kiện để nhà cung cấp retry; ghi audit để không "nuốt im lặng"
                using (var conn = new SqlConnection(_connStr))
                {
                    await conn.OpenAsync();
                    using var del = new SqlCommand("DELETE FROM dbo.WebhookEvent WHERE EventId = @Id AND ProcessedState = N'Đang xử lý';", conn);
                    del.Parameters.AddWithValue("@Id", eventId);
                    await del.ExecuteNonQueryAsync();
                }
                await _audit.LogCriticalAsync("ANONYMOUS", null, "Webhook", "WEBHOOK_PROCESS_ERROR", "GiaoDichThanhToan", payload.MaGiaoDich,
                    null, new { payload.MaDatCho, payload.SoTien, res.FinalState, res.ErrorMessage }, diaChiIp: ip,
                    reason: "Xử lý webhook thất bại, chờ nhà cung cấp gửi lại", result: "ERROR");
                if (res.FinalState == "INVALID_SIGNATURE")
                    return Unauthorized(new { ok = false, error = res.ErrorMessage });
                return StatusCode(res.FinalState == "ERROR" ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status400BadRequest,
                    new { ok = false, maGiaoDich = payload.MaGiaoDich, trangThai = res.FinalState, error = "Không xử lý được giao dịch, vui lòng thử lại." });
            }

            using (var conn = new SqlConnection(_connStr))
            {
                await conn.OpenAsync();
                using var upd = new SqlCommand("UPDATE dbo.WebhookEvent SET ProcessedState = @S WHERE EventId = @Id;", conn);
                upd.Parameters.AddWithValue("@S", res.FinalState);
                upd.Parameters.AddWithValue("@Id", eventId);
                await upd.ExecuteNonQueryAsync();
            }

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
