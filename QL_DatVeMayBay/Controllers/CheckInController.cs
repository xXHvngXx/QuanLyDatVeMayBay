using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class CheckInController : Controller
    {
        private readonly IBookingService _bookingService;
        private readonly IPdfDocumentService _pdfService;
        private readonly IPaymentGateway _gateway;
        private readonly IAuditService _audit;
        private readonly INotificationService _notification;

        public CheckInController(
            IBookingService bookingService,
            IPdfDocumentService pdfService,
            IPaymentGateway gateway,
            IAuditService audit,
            INotificationService notification)
        {
            _bookingService = bookingService;
            _pdfService = pdfService;
            _gateway = gateway;
            _audit = audit;
            _notification = notification;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        private string CreateGuestBoardingToken(string maVe)
        {
            long exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds();
            string sig = _gateway.ComputeSignature(maVe.Trim().ToUpperInvariant(), "GUEST_BP", exp, "CHECKIN");
            return $"{exp}.{sig}";
        }

        private bool VerifyGuestBoardingToken(string maVe, string? guestToken)
        {
            if (string.IsNullOrWhiteSpace(guestToken)) return false;
            var parts = guestToken.Split('.', 2);
            if (parts.Length != 2 || !long.TryParse(parts[0], out long exp)) return false;
            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) return false;
            return _gateway.VerifySignature(maVe.Trim().ToUpperInvariant(), "GUEST_BP", exp, "CHECKIN", parts[1]);
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? maDatCho, string? tenHanhKhach, string? soGiayTo)
        {
            if (!string.IsNullOrWhiteSpace(maDatCho))
            {
                string ip = ClientIp();
                string pnr = maDatCho.Trim().ToUpperInvariant();
                bool isOwnerOrStaff = await _bookingService.CanAccessBookingAsync(User, pnr, ip);

                if (!isOwnerOrStaff && _bookingService.IsLookupRateLimited(ip))
                {
                    ViewBag.Error = "Bạn đã nhập sai thông tin check-in quá 5 lần liên tiếp. Vui lòng thử lại sau 15 phút hoặc đăng nhập tài khoản đặt vé.";
                    return View();
                }

                // Khách vãng lai bắt buộc nhập đúng Họ tên hành khách + Số giấy tờ (CCCD/Hộ chiếu) để chống tra cứu trái phép
                if (!isOwnerOrStaff && (string.IsNullOrWhiteSpace(tenHanhKhach) || string.IsNullOrWhiteSpace(soGiayTo)))
                {
                    ViewBag.Error = "Vui lòng đăng nhập tài khoản đặt vé, hoặc nhập chính xác cả Họ tên hành khách và Số giấy tờ (CCCD/Hộ chiếu) để làm thủ tục Check-in.";
                    return View();
                }

                string query = isOwnerOrStaff
                    ? @"SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                        WHERE v.MaDatCho = @PNR
                          AND (@TenHK IS NULL OR UPPER(TenHanhKhach) LIKE N'%' + UPPER(@TenHK) + N'%')
                        ORDER BY HuongBay ASC, ThuTuChang ASC;"
                    : @"SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                        WHERE v.MaDatCho = @PNR
                          AND UPPER(LTRIM(RTRIM(TenHanhKhach))) = UPPER(LTRIM(RTRIM(@TenHK)))
                          AND UPPER(LTRIM(RTRIM(SoGiayTo))) = UPPER(LTRIM(RTRIM(@SoGT)))
                        ORDER BY HuongBay ASC, ThuTuChang ASC;";

                DataTable dt = DatabaseHelper.ExecuteQuery(
                    query,
                    CommandType.Text,
                    new SqlParameter("@PNR", pnr),
                    new SqlParameter("@TenHK", string.IsNullOrWhiteSpace(tenHanhKhach) ? DBNull.Value : tenHanhKhach.Trim()),
                    new SqlParameter("@SoGT", string.IsNullOrWhiteSpace(soGiayTo) ? DBNull.Value : soGiayTo.Trim())
                );

                if (dt.Rows.Count > 0)
                {
                    if (!isOwnerOrStaff) _bookingService.ResetLookupFailure(ip);
                    ViewBag.IsOwnerOrStaff = isOwnerOrStaff;
                    ViewBag.DanhSachVe = dt;
                    var codes = new Dictionary<string, string>();
                    var guestTokens = new Dictionary<string, string>();
                    foreach (DataRow ticket in dt.Rows)
                    {
                        if (ticket["TrangThaiVe"].ToString() != "Đã Check-in") continue;
                        var doc = BuildBoardingModel(ticket);
                        string code = await _pdfService.RegisterVerificationAsync(doc);
                        codes[doc.MaThamChieu] = Convert.ToBase64String(_pdfService.GenerateQrPng($"{doc.BaseVerifyUrl}/Verify/{code}", 3));
                        guestTokens[doc.MaThamChieu] = CreateGuestBoardingToken(doc.MaThamChieu);
                    }
                    ViewBag.BoardingQr = codes;
                    ViewBag.GuestPdfTokens = guestTokens;
                }
                else
                {
                    if (!isOwnerOrStaff) _bookingService.RecordLookupFailure(ip);
                    ViewBag.Error = "Không tìm thấy vé phù hợp với mã PNR và thông tin hành khách đã xác thực!";
                }
            }
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmCheckIn(string maVe, string maDatCho, string? tenHanhKhach, string? soGiayTo, bool xacNhanAnToan)
        {
            try
            {
                string ip = ClientIp();
                string pnr = maDatCho.Trim().ToUpperInvariant();
                if (!xacNhanAnToan)
                    throw new InvalidOperationException("Vui lòng xác nhận quy định an toàn hành lý.");
                bool isOwnerOrStaff = await _bookingService.CanAccessTicketAsync(User, maVe, ip);
                if (!isOwnerOrStaff && _bookingService.IsLookupRateLimited(ip))
                    throw new InvalidOperationException("Tạm khóa thao tác check-in công khai do vượt quá số lần thử sai. Vui lòng thử lại sau 15 phút.");

                DataTable dt = DatabaseHelper.ExecuteQuery(
                    "SELECT v.*, pdc.MaKH, cb.TrangThai AS TinhTrangChuyen FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaVe = @MaVe AND v.MaDatCho = @PNR",
                    CommandType.Text,
                    new SqlParameter("@MaVe", maVe),
                    new SqlParameter("@PNR", pnr));

                if (dt.Rows.Count == 0)
                {
                    if (!isOwnerOrStaff) _bookingService.RecordLookupFailure(ip);
                    throw new Exception("Không tìm thấy thông tin vé hợp lệ!");
                }

                DataRow row = dt.Rows[0];
                if (!isOwnerOrStaff)
                {
                    bool docMatch = !string.IsNullOrWhiteSpace(soGiayTo) &&
                                    string.Equals(row["SoGiayTo"]?.ToString()?.Trim(), soGiayTo.Trim(), StringComparison.OrdinalIgnoreCase) &&
                                    !string.IsNullOrWhiteSpace(tenHanhKhach) &&
                                    string.Equals(row["TenHanhKhach"]?.ToString()?.Trim(), tenHanhKhach.Trim(), StringComparison.OrdinalIgnoreCase);
                    if (!docMatch)
                    {
                        _bookingService.RecordLookupFailure(ip);
                        return Forbid();
                    }
                    _bookingService.ResetLookupFailure(ip);
                }

                // Kiểm tra hành khách Em bé đi kèm: không hỗ trợ online check-in
                int infantCount = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                    "SELECT COUNT(*) FROM dbo.VeMayBay WHERE MaDatCho = @PNR AND LoaiHanhKhach = N'Em bé' AND TrangThai IN (N'Đã xuất vé', N'Đã Check-in');",
                    CommandType.Text, new SqlParameter("@PNR", pnr)));
                if (infantCount > 0)
                    throw new InvalidOperationException("Đơn đặt chỗ có hành khách Em bé đi kèm (< 2 tuổi) — theo quy định an toàn bay, vui lòng làm thủ tục Check-in trực tiếp tại quầy sân bay.");

                string trangThai = row["TrangThaiVe"].ToString()!;
                if (row["TinhTrangChuyen"].ToString() is "Đã hủy" or "Đã cất cánh" or "Đã hạ cánh" or "Đã đóng cửa" or "Đóng check-in")
                    throw new InvalidOperationException("Chuyến bay đã đóng làm thủ tục trực tuyến.");
                if (trangThai != "Đã xuất vé")
                    throw new Exception($"Vé đang ở trạng thái '{trangThai}', không thể thực hiện Check-in!");

                DateTime gioBay = Convert.ToDateTime(row["NgayGioBay"]);
                double gioConLai = (gioBay - DateTime.Now).TotalHours;
                if (gioConLai < 1.0)
                    throw new Exception("Quầy làm thủ tục trực tuyến đã đóng (trước giờ cất cánh dưới 60 phút). Vui lòng làm thủ tục trực tiếp tại sân bay!");
                if (gioConLai > 24.0)
                    throw new Exception($"Check-in trực tuyến chỉ mở trong vòng 24 giờ đến 1 giờ trước giờ bay (hiện còn {gioConLai:0.0} giờ). Vui lòng quay lại sau!");

                int updated = DatabaseHelper.ExecuteNonQuery(@"
                    UPDATE v SET TrangThai = N'Đã Check-in', KenhCheckIn = N'ONLINE', NgayCheckIn = GETDATE()
                    FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                    WHERE v.MaVe = @MaVe AND v.TrangThai = N'Đã xuất vé'
                      AND cb.NgayGioBay BETWEEN DATEADD(MINUTE, 60, GETDATE()) AND DATEADD(HOUR, 24, GETDATE())
                      AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh', N'Đã đóng cửa', N'Đóng check-in');",
                    CommandType.Text, new SqlParameter("@MaVe", maVe));
                if (updated != 1)
                    throw new InvalidOperationException("Trạng thái vé hoặc chuyến bay vừa thay đổi. Vui lòng tra cứu lại.");

                string actorType = User.GetUserType() ?? "KH";
                string actorId = User.GetUserId() ?? row["MaKH"].ToString()!;
                string actorName = User.Identity?.IsAuthenticated == true ? User.GetDisplayName() : row["TenHanhKhach"].ToString()!;

                await _audit.LogAsync(actorType, actorId, actorName, "ONLINE_CHECKIN", "VeMayBay", maVe,
                    new { TrangThai = "Đã xuất vé" }, new { TrangThai = "Đã Check-in" }, ip);

                await _notification.GuiAsync("KH", row["MaKH"].ToString()!, "CHECKIN_THANH_CONG",
                    $"Check-in thành công vé {maVe}",
                    $"Hành khách {row["TenHanhKhach"]} đã làm thủ tục chuyến {row["MaChuyenBay"]}, ghế {row["SoGhe"]}. Bạn có thể tải Thẻ lên tàu (Boarding Pass) ngay bây giờ.",
                    $"/CheckIn/BoardingPassPdf?maVe={maVe}",
                    maVe);

                TempData["Success"] = $"Check-in thành công cho vé {maVe}! Thẻ lên máy bay điện tử (Boarding Pass) đã sẵn sàng tải xuống.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction("Index", new { maDatCho, tenHanhKhach, soGiayTo });
        }

        [HttpGet]
        public async Task<IActionResult> BoardingPassPdf(string maVe, string? guestToken = null)
        {
            if (string.IsNullOrWhiteSpace(maVe)) return NotFound();
            bool validGuest = VerifyGuestBoardingToken(maVe, guestToken);
            if (!validGuest)
            {
                if (User.Identity?.IsAuthenticated != true) return Challenge();
                if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp()))
                    return Forbid();
            }

            DataTable dt = DatabaseHelper.ExecuteQuery(
                "SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE MaVe = @MaVe;",
                CommandType.Text,
                new SqlParameter("@MaVe", maVe.Trim()));

            if (dt.Rows.Count == 0) return NotFound();
            DataRow v = dt.Rows[0];
            if (v["TrangThaiVe"].ToString() != "Đã Check-in")
            {
                TempData["Error"] = "Chỉ xuất Thẻ lên máy bay (Boarding Pass) sau khi vé đã Check-in.";
                return RedirectToAction("Index", new { maDatCho = v["MaDatCho"] });
            }

            var (bytes, _) = await _pdfService.GenerateAsync(BuildBoardingModel(v));
            return File(bytes, "application/pdf", $"BoardingPass_{maVe}.pdf");
        }

        private PdfDocumentModel BuildBoardingModel(DataRow v)
        {
            string maVe = v["MaVe"].ToString()!;
            DateTime gioBay = Convert.ToDateTime(v["NgayGioBay"]);
            string issuer = User.IsStaff() ? $"{User.GetDisplayName()} ({User.GetUserId()})" : "Online Check-in (Khách tự làm thủ tục)";

            return new PdfDocumentModel
            {
                LoaiChungTu = "BOARDING_PASS",
                MaThamChieu = maVe,
                TieuDe = "THẺ LÊN MÁY BAY (BOARDING PASS)",
                PhuDe = $"Chuyến bay {v["MaChuyenBay"]} • {v["MaSanBayDi"]} → {v["MaSanBayDen"]}",
                NguoiLap = issuer,
                NguoiDuyet = "Bộ phận Kiểm soát An ninh & Cổng lên tàu",
                NguoiNhan = v["TenHanhKhach"].ToString(),
                BaseVerifyUrl = _gateway.ResolvePublicBaseUrl(Request),
                ThongTinChung = new()
                {
                    ("Mã đặt chỗ (PNR)", v["MaDatCho"].ToString()!),
                    ("Mã vé điện tử", maVe),
                    ("Hành khách", $"{v["TenHanhKhach"]} ({v["LoaiHanhKhach"]})"),
                    ("Giấy tờ tùy thân", $"{v["LoaiGiayTo"]}: {v["SoGiayTo"]}"),
                    ("Chuyến bay / Hãng", $"{v["MaChuyenBay"]} — {v["HangBay"]}"),
                    ("Hành trình", $"{v["ThanhPhoDi"]} ({v["MaSanBayDi"]}) → {v["ThanhPhoDen"]} ({v["MaSanBayDen"]})"),
                    ("Giờ khởi hành", gioBay.ToString("HH:mm dd/MM/yyyy")),
                    ("Giờ lên tàu (Boarding)", gioBay.AddMinutes(-30).ToString("HH:mm dd/MM/yyyy")),
                    ("Cửa lên máy bay", v["CongRaTau"] == DBNull.Value ? "Chưa công bố" : v["CongRaTau"].ToString()!),
                    ("Số ghế / Hạng", $"{v["SoGhe"]} ({v["TenHangGhe"]})")
                },
                GhiChuChanTrang = new()
                {
                    "Vui lòng có mặt tại cửa khởi hành tối thiểu 30 phút trước giờ bay.",
                    "Cửa khởi hành đóng trước giờ bay 15 phút. Hành khách mang theo bản gốc CCCD/Hộ chiếu khớp thông tin trên thẻ."
                }
            };
        }
    }
}
