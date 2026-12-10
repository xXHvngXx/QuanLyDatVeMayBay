using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class BookingLookupController : Controller
    {
        private readonly string _connStr;
        private readonly IBookingService _bookingService;
        private readonly IPricingService _pricingService;
        private readonly ISeatService _seatService;
        private readonly IPaymentGateway _paymentGateway;
        private readonly ITicketService _ticketService;
        private readonly IRefundService _refundService;
        private readonly IAuditService _audit;
        private readonly ILogger<BookingLookupController> _logger;

        public BookingLookupController(
            IConfiguration config,
            IBookingService bookingService,
            IPricingService pricingService,
            ISeatService seatService,
            IPaymentGateway paymentGateway,
            ITicketService ticketService,
            IRefundService refundService,
            IAuditService audit,
            ILogger<BookingLookupController> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
            _pricingService = pricingService;
            _seatService = seatService;
            _paymentGateway = paymentGateway;
            _ticketService = ticketService;
            _refundService = refundService;
            _audit = audit;
            _logger = logger;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/Booking/MyBookings")]
        public async Task<IActionResult> MyBookings()
        {
            string maKH = User.GetUserId()!;
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var list = new List<Dictionary<string, object>>();
            using (var cmd = new SqlCommand(@"
                SELECT v.*,
                       CASE WHEN EXISTS (
                           SELECT 1 FROM dbo.VeMayBay vm
                           JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = vm.MaChuyenBay
                           WHERE vm.MaDatCho = v.MaDatCho
                             AND vm.TrangThai NOT IN (N'Đã hủy', N'Đã đổi')
                       ) AND NOT EXISTS (
                           SELECT 1 FROM dbo.VeMayBay vm
                           JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = vm.MaChuyenBay
                           WHERE vm.MaDatCho = v.MaDatCho
                             AND vm.TrangThai NOT IN (N'Đã hủy', N'Đã đổi')
                             AND cb.NgayGioBay > GETDATE()
                             AND cb.TrangThai NOT IN (N'Đã cất cánh', N'Đã hạ cánh')
                       ) THEN 1 ELSE 0 END AS DaKhoiHanh
                FROM vw_LichSuDatVeKhachHang v
                WHERE v.MaKH = @MaKH
                ORDER BY v.NgayDat DESC, v.MaDatCho DESC;", conn))
            {
                cmd.Parameters.AddWithValue("@MaKH", maKH);
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    var row = new Dictionary<string, object>();
                    for (int i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
                    list.Add(row);
                }
            }

            var ticketsByPnr = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
            using (var cmdVe = new SqlCommand(@"
                SELECT v.MaVe, v.MaDatCho, v.TenHanhKhach, v.LoaiHanhKhach, v.MaChuyenBay,
                       v.MaSanBayDi, v.MaSanBayDen, v.NgayGioBay, v.SoGhe, v.TenHangGhe,
                       v.GiaVe, v.TrangThaiVe, v.HuongBay, v.ThuTuChang,
                       cb.TrangThai AS TinhTrangChuyen,
                       ISNULL(yc.DoSuCoChuyenBay, 0) AS DoSuCoChuyenBay,
                       ISNULL(yc.TrangThai, N'') AS TrangThaiYC,
                       ISNULL(yc.SoTienHoan, 0) AS SoTienHoanYC,
                       ISNULL(ht.TrangThai, N'') AS TrangThaiHoan,
                       ISNULL(ht.SoTienHoan, 0) AS SoTienDaHoan
                FROM dbo.vw_ChiTietVeVaHanhKhach v
                JOIN dbo.PhieuDatCho p ON v.MaDatCho = p.MaDatCho
                JOIN dbo.ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                OUTER APPLY (
                    SELECT TOP 1 y.DoSuCoChuyenBay, y.TrangThai, y.SoTienHoan, y.MaYeuCau
                    FROM dbo.YeuCauHuyDoiVe y
                    WHERE y.MaVe = v.MaVe AND y.LoaiYeuCau = N'Hủy vé'
                    ORDER BY y.MaYeuCau DESC
                ) yc
                OUTER APPLY (
                    SELECT TOP 1 h.TrangThai, h.SoTienHoan
                    FROM dbo.HoanTien h
                    WHERE h.MaVe = v.MaVe
                    ORDER BY h.MaHoanTien DESC
                ) ht
                WHERE p.MaKH = @MaKH
                ORDER BY v.MaDatCho, v.HuongBay, v.ThuTuChang, v.MaVe;", conn))
            {
                cmdVe.Parameters.AddWithValue("@MaKH", maKH);
                using var rdv = await cmdVe.ExecuteReaderAsync();
                while (await rdv.ReadAsync())
                {
                    var d = new Dictionary<string, object>();
                    for (int i = 0; i < rdv.FieldCount; i++) d[rdv.GetName(i)] = rdv.IsDBNull(i) ? "" : rdv.GetValue(i);
                    string pnrKey = d["MaDatCho"].ToString()!;
                    if (!ticketsByPnr.TryGetValue(pnrKey, out var bucket))
                    {
                        bucket = new List<Dictionary<string, object>>();
                        ticketsByPnr[pnrKey] = bucket;
                    }
                    bucket.Add(d);
                }
            }

            ViewBag.Bookings = list;
            ViewBag.TicketsByPnr = ticketsByPnr;
            ViewBag.ReviewOptions = await BookingReviewQueries.LoadReviewOptionsAsync(conn, maKH, null);
            ViewBag.DichVuBoSung = await _bookingService.GetAddonServicesAsync();
            return View("~/Views/Booking/MyBookings.cshtml");
        }

        [Authorize]
        [HttpPost("/Booking/BuyAddonAfterBooking")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BuyAddonAfterBooking(string maDatCho, List<string> serviceIds, string? returnUrl)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            if (serviceIds == null || serviceIds.Count == 0)
            {
                TempData["Error"] = "Vui lòng chọn ít nhất 1 dịch vụ bổ sung.";
                return returnUrl == "Lookup" ? RedirectToAction("Lookup", new { maDatCho }) : RedirectToAction("MyBookings");
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            DateTime? earliestFlight = null;
            string pnrStatus = "";
            using (var cmdCheck = new SqlCommand(@"
                SELECT p.TrangThai, MIN(cb.NgayGioBay) AS EarliestFlight
                FROM PhieuDatCho p
                JOIN VeMayBay v ON p.MaDatCho = v.MaDatCho
                JOIN ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                WHERE p.MaDatCho = @Ma AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
                GROUP BY p.TrangThai;", conn))
            {
                cmdCheck.Parameters.AddWithValue("@Ma", maDatCho);
                using var rd = await cmdCheck.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    pnrStatus = rd.GetString(0);
                    earliestFlight = rd.IsDBNull(1) ? null : rd.GetDateTime(1);
                }
            }

            if (pnrStatus != "Đã thanh toán")
            {
                TempData["Error"] = "Chỉ được mua thêm dịch vụ cho đơn đặt chỗ đã thanh toán vé.";
                return returnUrl == "Lookup" ? RedirectToAction("Lookup", new { maDatCho }) : RedirectToAction("MyBookings");
            }
            if (earliestFlight.HasValue && (earliestFlight.Value - DateTime.Now).TotalHours < 3.0)
            {
                TempData["Error"] = "Đã dưới 3 giờ trước giờ khởi hành — không thể mua thêm hành lý / suất ăn trực tuyến.";
                return returnUrl == "Lookup" ? RedirectToAction("Lookup", new { maDatCho }) : RedirectToAction("MyBookings");
            }

            string maGD = $"ADDON_{maDatCho}_{DateTime.Now:yyyyMMddHHmmss}_{Random.Shared.Next(100, 999)}";
            using var addonTransaction = conn.BeginTransaction();
            decimal totalAddon = await _bookingService.InsertAddonServicesAsync(conn, maDatCho, serviceIds, "Chờ thanh toán", maGD, addonTransaction);
            if (totalAddon <= 0)
            {
                TempData["Error"] = "Không tính được chi phí dịch vụ hợp lệ.";
                return RedirectToAction("MyBookings");
            }

            DateTime hanAddon = DateTime.Now.AddMinutes(15);
            if (earliestFlight.HasValue && hanAddon > earliestFlight.Value.AddHours(-1))
                hanAddon = earliestFlight.Value.AddHours(-1);

            await _paymentGateway.CreateOrGetTransactionAsync(conn, maDatCho, "DICH_VU", "VietQR", totalAddon, hanAddon, maGD, addonTransaction);
            addonTransaction.Commit();
            TempData["Info"] = $"Đã tạo giao dịch thanh toán dịch vụ bổ sung {totalAddon:N0} VNĐ. Vui lòng quét VietQR để hoàn tất!";
            return RedirectToAction("Payment", "Booking", new { maDatCho, maGD });
        }

        [Authorize]
        [HttpPost("/Booking/ChangeSeatAfterBooking")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeSeatAfterBooking(string maDatCho, string maVe, int maGheMoi)
        {
            if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();
            var (ok, msg) = await _ticketService.ChangeSeatAsync(maVe, maGheMoi, User.GetUserType() ?? "KH", User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg;
            else TempData["Error"] = msg;
            return RedirectToAction("Lookup", new { maDatCho });
        }

        [HttpGet("/Booking/Lookup")]
        public async Task<IActionResult> Lookup(string? maDatCho, string? hoTenHoacSdt = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho))
            {
                if (User.IsStaff()) return Redirect("/Admin/Dashboard");
                if (User.IsCustomer()) return RedirectToAction("MyBookings");
                return RedirectToAction("Login", "Account", new { returnUrl = "/Booking/MyBookings" });
            }

            string pnr = maDatCho.Trim().ToUpperInvariant();
            string ip = ClientIp();
            bool isOwnerOrStaff = await _bookingService.CanAccessBookingAsync(User, pnr, ip);

            if (!isOwnerOrStaff)
            {
                if (_bookingService.IsLookupRateLimited(ip))
                {
                    ViewBag.NotFound = "Bạn đã tra cứu sai quá 5 lần trong 15 phút. Vui lòng thử lại sau hoặc đăng nhập tài khoản!";
                    return View("~/Views/Booking/Lookup.cshtml");
                }

                if (string.IsNullOrWhiteSpace(hoTenHoacSdt))
                {
                    ViewBag.NotFound = "Để bảo mật thông tin hồ sơ đặt chỗ, khách chưa đăng nhập bắt buộc nhập chính xác Họ tên hành khách/người đặt hoặc Số điện thoại liên hệ kèm Mã PNR.";
                    return View("~/Views/Booking/Lookup.cshtml");
                }
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var dtDon = new DataTable();
            string sqlDon = isOwnerOrStaff
                ? "SELECT v.* FROM vw_LichSuDatVeKhachHang v WHERE v.MaDatCho = @Ma;"
                : @"SELECT v.*
                    FROM vw_LichSuDatVeKhachHang v
                    WHERE v.MaDatCho = @Ma
                      AND (
                          LTRIM(RTRIM(v.SDT)) = @Verify
                          OR LTRIM(RTRIM(ISNULL(v.SDTLienHe, ''))) = @Verify
                          OR UPPER(LTRIM(RTRIM(v.TenKH))) = UPPER(@Verify)
                          OR UPPER(LTRIM(RTRIM(ISNULL(v.NguoiLienHe, '')))) = UPPER(@Verify)
                          OR EXISTS (
                              SELECT 1 FROM VeMayBay vm
                              WHERE vm.MaDatCho = v.MaDatCho
                                AND UPPER(LTRIM(RTRIM(vm.TenHanhKhach))) = UPPER(@Verify)
                          )
                      );";
            using (var da = new SqlDataAdapter(sqlDon, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                da.SelectCommand.Parameters.AddWithValue("@Verify", string.IsNullOrWhiteSpace(hoTenHoacSdt) ? "" : hoTenHoacSdt.Trim());
                da.Fill(dtDon);
            }

            if (dtDon.Rows.Count == 0)
            {
                if (!isOwnerOrStaff)
                {
                    _bookingService.RecordLookupFailure(ip);
                    await _audit.LogAsync("ANONYMOUS", null, "LookupGuest", "LOOKUP_FAILED", "PhieuDatCho", pnr, null, new { Verify = hoTenHoacSdt }, ip);
                }
                ViewBag.NotFound = $"Không tìm thấy hồ sơ đặt chỗ khớp với mã PNR {pnr} và thông tin xác minh đã nhập.";
                return View("~/Views/Booking/Lookup.cshtml");
            }

            if (!isOwnerOrStaff) _bookingService.ResetLookupFailure(ip);

            ViewBag.DonDatCho = dtDon.Rows[0];
            ViewBag.CanMutate = isOwnerOrStaff;

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter(@"
                SELECT v.*, cb.TrangThai AS TinhTrangChuyen,
                       ISNULL(yc.DoSuCoChuyenBay, 0) AS DoSuCoChuyenBay,
                       ISNULL(yc.TrangThai, N'') AS TrangThaiYC,
                       ISNULL(ht.TrangThai, N'') AS TrangThaiHoan,
                       ISNULL(ht.SoTienHoan, 0) AS SoTienDaHoan
                FROM dbo.vw_ChiTietVeVaHanhKhach v
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                OUTER APPLY (
                    SELECT TOP 1 y.DoSuCoChuyenBay, y.TrangThai
                    FROM dbo.YeuCauHuyDoiVe y
                    WHERE y.MaVe = v.MaVe AND y.LoaiYeuCau = N'Hủy vé'
                    ORDER BY y.MaYeuCau DESC
                ) yc
                OUTER APPLY (
                    SELECT TOP 1 h.TrangThai, h.SoTienHoan
                    FROM dbo.HoanTien h
                    WHERE h.MaVe = v.MaVe
                    ORDER BY h.MaHoanTien DESC
                ) ht
                WHERE v.MaDatCho = @Ma
                ORDER BY v.HuongBay, v.ThuTuChang", conn))
            {
                daVe.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daVe.Fill(dtVe);
            }
            ViewBag.DanhSachVe = dtVe;

            var refundMap = new Dictionary<string, DataRow>();
            foreach (DataRow v in dtVe.Rows)
            {
                string maVe = v["MaVe"].ToString()!;
                var dtRef = new DataTable();
                using var daRef = new SqlDataAdapter("SELECT * FROM dbo.fn_TinhTienHoanTraHuyVe(@MaVe)", conn);
                daRef.SelectCommand.Parameters.AddWithValue("@MaVe", maVe);
                daRef.Fill(dtRef);
                if (dtRef.Rows.Count > 0) refundMap[maVe] = dtRef.Rows[0];
            }
            ViewBag.RefundPreview = refundMap;
            if (isOwnerOrStaff)
            {
                var requests = new DataTable();
                using var adapter = new SqlDataAdapter("""
                    SELECT y.MaYeuCau, y.MaVe, y.TrangThai, y.MaGiaoDichThuThem
                    FROM dbo.YeuCauHuyDoiVe y JOIN dbo.VeMayBay v ON v.MaVe = y.MaVe
                    WHERE v.MaDatCho = @PNR AND y.LoaiYeuCau = N'Đổi vé'
                      AND y.TrangThai NOT IN (N'Đã hoàn tất',N'Bị từ chối',N'Khách đã hủy yêu cầu')
                    ORDER BY y.MaYeuCau DESC;
                    """, conn);
                adapter.SelectCommand.Parameters.AddWithValue("@PNR", pnr);
                adapter.Fill(requests);
                ViewBag.PendingExchanges = requests;
            }

            var dtCB = new DataTable();
            try
            {
                using (var daCB = new SqlDataAdapter(@"
                WITH Available AS (
                    SELECT v.MaVe, cb.MaChuyenBay, cb.MaTuyenBay, cb.MaSanBayDi, cb.MaSanBayDen, cb.NgayGioBay, cb.LaTuyenQuocTe,
                           ROW_NUMBER() OVER (PARTITION BY v.MaVe ORDER BY cb.NgayGioBay, cb.MaChuyenBay) AS Position
                    FROM dbo.VeMayBay v
                    JOIN dbo.ChuyenBay oldFlight ON oldFlight.MaChuyenBay = v.MaChuyenBay
                    JOIN dbo.vw_DanhSachChuyenBayChiTiet cb ON cb.MaTuyenBay = oldFlight.MaTuyenBay AND cb.MaChuyenBay <> v.MaChuyenBay
                    WHERE cb.TrangThaiChuyenBay = N'Đang mở bán' AND cb.SoGheTrong > 0
                      AND cb.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                      AND v.MaDatCho = @Ma AND v.TrangThai = N'Đã xuất vé' AND v.LoaiHanhKhach <> N'Em bé'
                      AND oldFlight.NgayGioBay >= DATEADD(HOUR, 24, GETDATE())
                      AND oldFlight.TrangThai NOT IN (N'Đã cất cánh', N'Đã hạ cánh', N'Đã hủy')
                )
                SELECT * FROM Available WHERE Position <= 80 ORDER BY NgayGioBay;", conn))
                {
                    daCB.SelectCommand.CommandTimeout = 30;
                    daCB.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                    daCB.Fill(dtCB);
                }
                if (dtCB.Rows.Count > 0)
                {
                    ViewBag.ExchangeFee = await _pricingService.GetExchangeFeeAsync();
                    ViewBag.DomesticAdultTax = await _pricingService.GetTaxFeeAsync(false, "Người lớn");
                    ViewBag.DomesticChildTax = await _pricingService.GetTaxFeeAsync(false, "Trẻ em");
                    ViewBag.IntlAdultTax = await _pricingService.GetTaxFeeAsync(true, "Người lớn");
                    ViewBag.IntlChildTax = await _pricingService.GetTaxFeeAsync(true, "Trẻ em");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không tải được danh sách chuyến bay hỗ trợ đổi vé cho PNR {PNR}", pnr);
            }
            ViewBag.ChuyenBayKhac = dtCB;
            if (User.IsCustomer() && isOwnerOrStaff)
            {
                try
                {
                    ViewBag.ReviewOptions = await BookingReviewQueries.LoadReviewOptionsAsync(conn, User.GetUserId()!, pnr);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Không tải được tùy chọn đánh giá cho PNR {PNR}", pnr);
                }
            }
            ViewBag.DichVuBoSung = await _bookingService.GetAddonServicesAsync();

            return View("~/Views/Booking/Lookup.cshtml");
        }

        [HttpGet("/Booking/GetAvailableSeats")]
        public async Task<IActionResult> GetAvailableSeats(string maChuyenBay)
        {
            var list = await _seatService.GetAvailableSeatsAsync(maChuyenBay);
            return Json(list);
        }

        [HttpGet("/Booking/GetSeatMapStatus")]
        public async Task<IActionResult> GetSeatMapStatus(string maChuyenBay)
        {
            var seats = await _seatService.GetSeatsForFlightAsync(maChuyenBay);
            return Json(seats);
        }

        [Authorize]
        [HttpPost("/Booking/CancelTicket")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelTicket(string maDatCho, string maVe, string lyDo, string? taiKhoanNhanHoan = null)
        {
            if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();

            var res = await _refundService.SubmitCancelRequestAsync(
                maVe, lyDo, taiKhoanNhanHoan, User.GetUserId()!, User.GetDisplayName(), false, ClientIp());
            if (res.Success) TempData["Success"] = res.Message;
            else TempData["Error"] = res.Message;

            return RedirectToAction("Lookup", new { maDatCho });
        }

        [Authorize]
        [HttpPost("/Booking/RescheduleTicket")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RescheduleTicket(string maDatCho, string maVeCu, string maChuyenBayMoi, int maGheMoi, string maHangGheMoi, string? lyDo = null)
        {
            if (!await _bookingService.CanAccessTicketAsync(User, maVeCu, ClientIp())) return Forbid();

            var res = await _refundService.SubmitRescheduleRequestAsync(
                maVeCu, maChuyenBayMoi, maGheMoi, maHangGheMoi, lyDo, User.GetUserId()!, User.GetDisplayName(), false, ClientIp());
            if (res.Success) TempData["Success"] = res.Message;
            else TempData["Error"] = res.Message;

            return RedirectToAction("Lookup", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/SubmitReview")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitReview(string maDatCho, string maChuyenBay, int soSao, string? binhLuan, bool fromMyBookings = false)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string? content = binhLuan?.Trim();
            if (soSao is < 1 or > 5 || content?.Length > 500)
            {
                TempData["Error"] = "Chọn từ 1 đến 5 sao và nhập tối đa 500 ký tự.";
            }
            else
            {
                int inserted = await BookingReviewQueries.SubmitAsync(_connStr, User.GetUserId()!, maDatCho, maChuyenBay, soSao, content);

                if (inserted == 1)
                    TempData["Success"] = "Cảm ơn bạn đã gửi đánh giá chuyến bay!";
                else
                    TempData["Error"] = "Vé chưa đủ điều kiện đánh giá hoặc bạn đã đánh giá chuyến này.";
            }
            return fromMyBookings ? RedirectToAction("MyBookings") : RedirectToAction("Lookup", new { maDatCho });
        }

    }
}
