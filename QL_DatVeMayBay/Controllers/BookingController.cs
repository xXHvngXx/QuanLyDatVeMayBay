using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class BookingController : Controller
    {
        private readonly string _connStr;
        private readonly IBookingService _bookingService;
        private readonly IPricingService _pricingService;
        private readonly ISeatService _seatService;
        private readonly IPaymentGateway _paymentGateway;
        private readonly ITicketService _ticketService;
        private readonly IRefundService _refundService;
        private readonly IPdfDocumentService _pdfService;
        private readonly ITimelineService _timelineService;
        private readonly IAuditService _audit;
        private readonly IPromotionLoyaltyService _promotions;

        public BookingController(
            IConfiguration config,
            IBookingService bookingService,
            IPricingService pricingService,
            ISeatService seatService,
            IPaymentGateway paymentGateway,
            ITicketService ticketService,
            IRefundService refundService,
            IPdfDocumentService pdfService,
            ITimelineService timelineService,
            IAuditService audit, IPromotionLoyaltyService promotions)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
            _pricingService = pricingService;
            _seatService = seatService;
            _paymentGateway = paymentGateway;
            _ticketService = ticketService;
            _refundService = refundService;
            _pdfService = pdfService;
            _timelineService = timelineService;
            _audit = audit;
            _promotions = promotions;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 1A. QUY TRÌNH BƯỚC 2: ĐIỀN THÔNG TIN HÀNH KHÁCH (YÊU CẦU ĐĂNG NHẬP)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet]
        public async Task<IActionResult> Passengers(
            string maChuyenBayDi,
            string hangGheDi = "ECO",
            string? maChuyenBayDi2 = null,
            string? maChuyenBayVe = null,
            string hangGheVe = "ECO",
            string? maChuyenBayVe2 = null,
            int nguoiLon = 1,
            int treEm = 0,
            int emBe = 0,
            string? maKM = null)
        {
            if (string.IsNullOrWhiteSpace(maChuyenBayDi))
                return RedirectToAction("Index", "Home");

            nguoiLon = Math.Clamp(nguoiLon, 1, 9);
            treEm = Math.Clamp(treEm, 0, Math.Max(0, 9 - nguoiLon));
            emBe = Math.Clamp(emBe, 0, Math.Min(nguoiLon, Math.Max(0, 9 - nguoiLon - treEm)));

            var loaded = await _bookingService.LoadItineraryLegsAsync(maChuyenBayDi, hangGheDi, maChuyenBayDi2, maChuyenBayVe, hangGheVe, maChuyenBayVe2);
            if (loaded.Legs.Count == 0)
            {
                TempData["Error"] = "Không tìm thấy chuyến bay đã chọn.";
                return RedirectToAction("Index", "Home");
            }

            ViewBag.Legs = loaded.Legs;
            ViewBag.IsInternational = loaded.IsIntl;
            ViewBag.TaxPerSeatedPax = loaded.TaxPerAdult;
            ViewBag.EstimatedFareTotal = _pricingService.CalculateEstimatedFareTotal(loaded.Legs, nguoiLon, treEm, emBe);
            ViewBag.EstimatedTaxTotal = loaded.TaxPerAdult * nguoiLon + loaded.TaxPerChild * treEm;
            ViewBag.MaChuyenBayDi = maChuyenBayDi;
            ViewBag.HangGheDi = hangGheDi;
            ViewBag.MaChuyenBayDi2 = maChuyenBayDi2;
            ViewBag.MaChuyenBayVe = maChuyenBayVe;
            ViewBag.HangGheVe = hangGheVe;
            ViewBag.MaChuyenBayVe2 = maChuyenBayVe2;
            ViewBag.NguoiLon = nguoiLon;
            ViewBag.TreEm = treEm;
            ViewBag.EmBe = emBe;
            ViewBag.MaKM = maKM ?? "";
            ViewBag.DefaultContactName = User.GetDisplayName();
            ViewBag.DefaultContactEmail = User.FindFirst(SkyClaimTypes.Email)?.Value ?? "";
            ViewBag.DefaultContactPhone = User.FindFirst(SkyClaimTypes.SDT)?.Value ?? "";

            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Passengers(
            string maChuyenBayDi,
            string hangGheDi,
            string? maChuyenBayDi2,
            string? maChuyenBayVe,
            string hangGheVe,
            string? maChuyenBayVe2,
            string? maKM,
            string nguoiLienHe,
            string sdtLienHe,
            string emailLienHe,
            List<PassengerInputModel> passengers)
        {
            int nl = passengers?.Count(p => p.LoaiHanhKhach == "Người lớn") ?? 0;
            int te = passengers?.Count(p => p.LoaiHanhKhach == "Trẻ em") ?? 0;
            int eb = passengers?.Count(p => p.LoaiHanhKhach == "Em bé") ?? 0;

            var loaded = await _bookingService.LoadItineraryLegsAsync(maChuyenBayDi, hangGheDi, maChuyenBayDi2, maChuyenBayVe, hangGheVe, maChuyenBayVe2);
            if (loaded.Legs.Count == 0)
            {
                TempData["Error"] = "Chuyến bay không hợp lệ.";
                return RedirectToAction("Index", "Home");
            }

            string? err = passengers == null
                ? "Vui lòng nhập thông tin hành khách."
                : PassengerDocumentValidator.ValidatePassengers(passengers, loaded.MinFlightDate, loaded.MaxFlightDate, loaded.IsIntl);

            if (err != null)
            {
                TempData["Error"] = err;
                return RedirectToAction("Passengers", new { maChuyenBayDi, hangGheDi, maChuyenBayDi2, maChuyenBayVe, hangGheVe, maChuyenBayVe2, nguoiLon = Math.Max(1, nl), treEm = te, emBe = eb, maKM });
            }

            string? dupErr = await _bookingService.CheckDuplicatePassengerDocAsync(
                new[] { maChuyenBayDi, maChuyenBayDi2 ?? "", maChuyenBayVe ?? "", maChuyenBayVe2 ?? "" }, passengers!);
            if (dupErr != null)
            {
                TempData["Error"] = dupErr;
                return RedirectToAction("Passengers", new { maChuyenBayDi, hangGheDi, maChuyenBayDi2, maChuyenBayVe, hangGheVe, maChuyenBayVe2, nguoiLon = Math.Max(1, nl), treEm = te, emBe = eb, maKM });
            }

            var draft = new BookingDraftModel
            {
                MaChuyenBayDi = maChuyenBayDi.Trim().ToUpperInvariant(),
                HangGheDi = string.IsNullOrWhiteSpace(hangGheDi) ? "ECO" : hangGheDi,
                MaChuyenBayDi2 = string.IsNullOrWhiteSpace(maChuyenBayDi2) ? null : maChuyenBayDi2.Trim().ToUpperInvariant(),
                MaChuyenBayVe = string.IsNullOrWhiteSpace(maChuyenBayVe) ? null : maChuyenBayVe.Trim().ToUpperInvariant(),
                HangGheVe = string.IsNullOrWhiteSpace(hangGheVe) ? "ECO" : hangGheVe,
                MaChuyenBayVe2 = string.IsNullOrWhiteSpace(maChuyenBayVe2) ? null : maChuyenBayVe2.Trim().ToUpperInvariant(),
                NguoiLon = nl,
                TreEm = te,
                EmBe = eb,
                MaKM = string.IsNullOrWhiteSpace(maKM) ? null : maKM.Trim().ToUpperInvariant(),
                NguoiLienHe = string.IsNullOrWhiteSpace(nguoiLienHe) ? passengers![0].TenHanhKhach.Trim() : nguoiLienHe.Trim(),
                SdtLienHe = string.IsNullOrWhiteSpace(sdtLienHe) ? (User.FindFirst(SkyClaimTypes.SDT)?.Value ?? "0900000000") : sdtLienHe.Trim(),
                EmailLienHe = string.IsNullOrWhiteSpace(emailLienHe) ? (User.FindFirst(SkyClaimTypes.Email)?.Value ?? "guest@skyvn.vn") : emailLienHe.Trim(),
                Passengers = passengers!
            };

            HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(draft));
            return RedirectToAction("SelectServices");
        }

        // =========================================================================
        // 1B. BƯỚC 3: CHỌN CHỖ NGỒI, HÀNH LÝ/NỐI CHUYẾN, SUẤT ĂN
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet]
        public async Task<IActionResult> SelectServices()
        {
            string? json = HttpContext.Session.GetString("BookingDraft");
            if (string.IsNullOrWhiteSpace(json))
            {
                TempData["Error"] = "Phiên đặt vé đã hết hoặc chưa nhập thông tin hành khách.";
                return RedirectToAction("Index", "Home");
            }

            var draft = System.Text.Json.JsonSerializer.Deserialize<BookingDraftModel>(json)!;
            var loaded = await _bookingService.LoadItineraryLegsAsync(draft.MaChuyenBayDi, draft.HangGheDi, draft.MaChuyenBayDi2, draft.MaChuyenBayVe, draft.HangGheVe, draft.MaChuyenBayVe2);
            if (loaded.Legs.Count == 0)
            {
                TempData["Error"] = "Không còn tìm thấy hành trình đã chọn.";
                return RedirectToAction("Index", "Home");
            }
            foreach (var leg in loaded.Legs)
            {
                leg["Seats"] = await _seatService.GetSeatsForFlightAsync(leg["MaChuyenBay"].ToString()!);
            }

            var allServices = await _bookingService.GetAddonServicesAsync();
            var baggageAndTransit = allServices.Where(s => s["LoaiDV"].ToString() is "Hành lý" or "Ưu tiên" or "Phòng chờ" or "Bảo hiểm").ToList();
            var meals = allServices.Where(s => s["LoaiDV"].ToString() == "Suất ăn").ToList();

            ViewBag.Draft = draft;
            ViewBag.Legs = loaded.Legs;
            ViewBag.EstimatedFareTotal = _pricingService.CalculateEstimatedFareTotal(loaded.Legs, draft.NguoiLon, draft.TreEm, draft.EmBe);
            ViewBag.EstimatedTaxTotal = loaded.TaxPerAdult * draft.NguoiLon + loaded.TaxPerChild * draft.TreEm;
            ViewBag.BaggageAndTransitServices = baggageAndTransit;
            ViewBag.MealServices = meals;
            ViewBag.SoGheCanChon = draft.NguoiLon + draft.TreEm;

            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet]
        public async Task<IActionResult> PreviewVoucher(string? maKM, decimal tienVe, decimal tienDichVu = 0m, decimal? giaCoBan = null)
        {
            if (string.IsNullOrWhiteSpace(maKM) || maKM.Length > 20 || tienVe < 0)
                return BadRequest();
            Response.Headers.CacheControl = "no-store";

            string code = maKM.Trim().ToUpperInvariant();
            string? maKH = User.GetUserId();
            string? json = HttpContext.Session.GetString("BookingDraft");
            if (!string.IsNullOrWhiteSpace(json))
            {
                var draft = System.Text.Json.JsonSerializer.Deserialize<BookingDraftModel>(json);
                if (draft != null && !string.IsNullOrWhiteSpace(draft.MaChuyenBayDi))
                {
                    var loaded = await _bookingService.LoadItineraryLegsAsync(
                        draft.MaChuyenBayDi, draft.HangGheDi, draft.MaChuyenBayDi2,
                        draft.MaChuyenBayVe, draft.HangGheVe, draft.MaChuyenBayVe2);
                    if (loaded.Legs.Count > 0)
                    {
                        // Tính tổng giá cơ bản của các chặng ĐỦ ĐIỀU KIỆN trực tiếp từ dữ liệu server (khớp sp_TinhVoucherSkyVN_V5)
                        decimal serverBaseTotal = _pricingService.CalculateEstimatedFareTotal(loaded.Legs, draft.NguoiLon, draft.TreEm, draft.EmBe);
                        decimal extraUpgrade = giaCoBan.HasValue ? Math.Max(0m, Math.Min(tienVe, giaCoBan.Value) - serverBaseTotal) : 0m;
                        decimal eligibleBaseSum = 0m;
                        string? firstReason = null;
                        VoucherEligibility? matchedSample = null;

                        for (int i = 0; i < loaded.Legs.Count; i++)
                        {
                            var leg = loaded.Legs[i];
                            string? legRoute = leg.TryGetValue("MaTuyenBay", out var tb) ? tb?.ToString() : null;
                            string? legAirline = leg.TryGetValue("MaHang", out var mh) ? mh?.ToString() : null;
                            string? legClass = leg.TryGetValue("SelectedHangGhe", out var hg) ? hg?.ToString() : draft.HangGheDi;
                            DateTime? legDate = leg.TryGetValue("NgayGioBay", out var ngb) && ngb is DateTime dt ? dt : null;
                            decimal legBase = _pricingService.CalculateEstimatedFareTotal(new List<Dictionary<string, object>> { leg }, draft.NguoiLon, draft.TreEm, draft.EmBe);
                            if (i == 0) legBase += extraUpgrade;

                            var legChoices = await _promotions.EvaluateVouchersForOrderAsync(
                                maKH, tienVe, legRoute, legAirline, draft.MaGoiGia, legClass, legDate, tienDichVu, legBase);
                            var vLeg = legChoices.FirstOrDefault(v => string.Equals(v.MaKM, code, StringComparison.OrdinalIgnoreCase));
                            if (vLeg == null)
                                return Json(new { eligible = false, message = "Mã voucher không hợp lệ hoặc đã hết hạn." });
                            if (vLeg.HopLe)
                            {
                                eligibleBaseSum += legBase;
                                matchedSample ??= vLeg;
                            }
                            else
                            {
                                firstReason ??= vLeg.LyDo;
                            }
                        }

                        if (matchedSample == null)
                            return Json(new { eligible = false, message = firstReason ?? "Không có chặng bay nào trong đơn thỏa mãn điều kiện mã khuyến mãi." });

                        // Tính tổng giảm giá cuối cùng trên tổng giá cơ bản của các chặng đủ điều kiện
                        decimal finalDiscount;
                        if (matchedSample.LoaiKM == "MIEN_PHI_DICH_VU")
                        {
                            finalDiscount = matchedSample.UocTinhGiam;
                        }
                        else
                        {
                            finalDiscount = (matchedSample.LoaiKM == "SO_TIEN_CO_DINH" || (matchedSample.LoaiKM == "FLASH_SALE" && matchedSample.GiaTriGiam > 0 && matchedSample.PhanTramGiam == 0m))
                                ? matchedSample.GiaTriGiam
                                : Math.Round(eligibleBaseSum * (matchedSample.PhanTramGiam / 100m) / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
                            if (matchedSample.GiamToiDa > 0 && finalDiscount > matchedSample.GiamToiDa) finalDiscount = matchedSample.GiamToiDa;
                            if (finalDiscount > eligibleBaseSum) finalDiscount = eligibleBaseSum;
                        }
                        return Json(new { eligible = true, message = "Đủ điều kiện áp dụng", discount = finalDiscount });
                    }
                }
            }

            var choices = await _promotions.EvaluateVouchersForOrderAsync(
                maKH, tienVe, null, null, null, null, null, tienDichVu, null);
            var voucher = choices.FirstOrDefault(v => string.Equals(v.MaKM, code, StringComparison.OrdinalIgnoreCase));
            return voucher == null
                ? Json(new { eligible = false, message = "Mã voucher không hợp lệ hoặc đã hết hạn." })
                : Json(new { eligible = voucher.HopLe, message = voucher.LyDo, discount = voucher.UocTinhGiam });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmServicesAndHold(
            List<int>? gheDiIds,
            List<int>? gheDi2Ids,
            List<int>? gheVeIds,
            List<int>? gheVe2Ids,
            List<string>? selectedServiceIds,
            string? confirmedTotal, string? appliedVoucher, List<string>? selectedTicketServices)
        {
            string? json = HttpContext.Session.GetString("BookingDraft");
            if (string.IsNullOrWhiteSpace(json))
            {
                TempData["Error"] = "Phiên đặt vé đã hết. Vui lòng thực hiện lại từ đầu.";
                return RedirectToAction("Index", "Home");
            }

            var draft = System.Text.Json.JsonSerializer.Deserialize<BookingDraftModel>(json)!;
            int seatedCount = draft.NguoiLon + draft.TreEm;
            var selectedDi = new HashSet<int>(gheDiIds ?? []);
            var selectedDi2 = new HashSet<int>(gheDi2Ids ?? []);
            var selectedVe = new HashSet<int>(gheVeIds ?? []);
            var selectedVe2 = new HashSet<int>(gheVe2Ids ?? []);
            if (!decimal.TryParse(confirmedTotal, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out decimal expectedAmount))
            {
                TempData["Error"] = "Vui lòng kiểm tra và xác nhận lại tổng tiền.";
                return RedirectToAction("SelectServices");
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            gheDiIds = await _seatService.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayDi, draft.HangGheDi, gheDiIds, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayDi2))
                gheDi2Ids = await _seatService.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayDi2, draft.HangGheDi, gheDi2Ids, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe))
                gheVeIds = await _seatService.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayVe, draft.HangGheVe, gheVeIds, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe2))
                gheVe2Ids = await _seatService.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayVe2, draft.HangGheVe, gheVe2Ids, seatedCount);

            if (gheDiIds.Count != seatedCount ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayDi2) && gheDi2Ids!.Count != seatedCount) ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe) && gheVeIds!.Count != seatedCount) ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe2) && gheVe2Ids!.Count != seatedCount))
            {
                TempData["Error"] = "Một số chặng bay không còn đủ ghế trống cho hạng vé đã chọn. Vui lòng chọn lại!";
                return RedirectToAction("SelectServices");
            }

            var ticketServices = new List<TicketServiceSelection>();
            foreach (string token in selectedTicketServices ?? [])
            {
                var parts = token.Split(':', 3);
                if (parts.Length != 3 || !int.TryParse(parts[0], out int index) ||
                    parts[1].Length is < 1 or > 20 || parts[2].Length is < 1 or > 15 || ticketServices.Count >= 300)
                {
                    TempData["Error"] = "Danh sách dịch vụ đã chọn không hợp lệ.";
                    return RedirectToAction(nameof(SelectServices));
                }
                ticketServices.Add(new TicketServiceSelection(index, parts[1], parts[2]));
            }

            draft.MaKM = string.IsNullOrWhiteSpace(appliedVoucher) ? null : appliedVoucher.Trim().ToUpperInvariant();
            if (draft.MaKM?.Length > 20)
            {
                TempData["Error"] = "Mã voucher không hợp lệ.";
                return RedirectToAction("SelectServices");
            }
            HttpContext.Session.SetString("BookingDraft", System.Text.Json.JsonSerializer.Serialize(draft));
            var res = await _bookingService.ExecuteUnifiedHoldAsync(
                User.GetUserId()!,
                draft.MaChuyenBayDi, draft.MaChuyenBayDi2, draft.MaChuyenBayVe, draft.MaChuyenBayVe2,
                gheDiIds, gheDi2Ids, gheVeIds, gheVe2Ids,
                draft.Passengers, draft.NguoiLienHe, draft.SdtLienHe, draft.EmailLienHe,
                selectedServiceIds, appliedVoucher, maGoiGia: draft.MaGoiGia, hangDi: draft.HangGheDi, hangVe: draft.HangGheVe,
                confirmedTotal: expectedAmount, selectedSeatsDi: selectedDi, selectedSeatsDi2: selectedDi2,
                selectedSeatsVe: selectedVe, selectedSeatsVe2: selectedVe2, ticketServices: ticketServices);

            if (!res.Success)
            {
                TempData["Error"] = res.ErrorMessage;
                return RedirectToAction("SelectServices");
            }

            HttpContext.Session.Remove("BookingDraft");
            return RedirectToAction("Payment", new { maDatCho = res.MaDatCho, maGD = res.MaGiaoDich });
        }

        // =========================================================================
        // 1C. CHỌN GHẾ TRỰC TIẾP (TƯƠNG THÍCH NGƯỢC, BẮT BUỘC ĐĂNG NHẬP)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet]
        public async Task<IActionResult> SelectSeats(
            string maChuyenBayDi,
            string? maChuyenBayDi2 = null,
            string? maChuyenBayVe = null,
            string? maChuyenBayVe2 = null,
            int nguoiLon = 1,
            int treEm = 0,
            int emBe = 0,
            int? soHanhKhach = null)
        {
            if (string.IsNullOrWhiteSpace(maChuyenBayDi))
                return RedirectToAction("Index", "Home");

            if (soHanhKhach.HasValue && nguoiLon == 1 && treEm == 0 && emBe == 0)
                nguoiLon = Math.Clamp(soHanhKhach.Value, 1, 9);

            nguoiLon = Math.Clamp(nguoiLon, 1, 9);
            treEm = Math.Clamp(treEm, 0, Math.Max(0, 9 - nguoiLon));
            emBe = Math.Clamp(emBe, 0, Math.Min(nguoiLon, Math.Max(0, 9 - nguoiLon - treEm)));

            var loaded = await _bookingService.LoadItineraryLegsAsync(maChuyenBayDi, "ECO", maChuyenBayDi2, maChuyenBayVe, "ECO", maChuyenBayVe2);
            if (loaded.Legs.Count == 0)
            {
                TempData["Error"] = $"Không tìm thấy chuyến bay {maChuyenBayDi}.";
                return RedirectToAction("Index", "Home");
            }

            foreach (var leg in loaded.Legs)
                leg["Seats"] = await _seatService.GetSeatsForFlightAsync(leg["MaChuyenBay"].ToString()!);

            ViewBag.Legs = loaded.Legs;
            ViewBag.IsInternational = loaded.IsIntl;
            ViewBag.TaxPerSeatedPax = loaded.TaxPerAdult;
            ViewBag.TaxPerChildPax = loaded.TaxPerChild;
            ViewBag.ChuyenDi = loaded.Legs[0];
            ViewBag.GheChuyenDi = loaded.Legs[0]["Seats"];
            ViewBag.MaChuyenBayDi = maChuyenBayDi;
            ViewBag.MaChuyenBayDi2 = maChuyenBayDi2;
            ViewBag.MaChuyenBayVe = maChuyenBayVe;
            ViewBag.MaChuyenBayVe2 = maChuyenBayVe2;
            ViewBag.DichVuBoSung = await _bookingService.GetAddonServicesAsync();
            ViewBag.NguoiLon = nguoiLon;
            ViewBag.TreEm = treEm;
            ViewBag.EmBe = emBe;
            ViewBag.SoGheCanChon = nguoiLon + treEm;
            ViewBag.TongHanhKhach = nguoiLon + treEm + emBe;
            ViewBag.SoHanhKhach = nguoiLon + treEm;
            ViewBag.DefaultContactName = User.GetDisplayName();
            ViewBag.DefaultContactEmail = User.FindFirst(SkyClaimTypes.Email)?.Value ?? "";
            ViewBag.DefaultContactPhone = User.FindFirst(SkyClaimTypes.SDT)?.Value ?? "";

            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HoldSeatsAndProceed(
            string maChuyenBayDi,
            string? maChuyenBayDi2,
            string? maChuyenBayVe,
            string? maChuyenBayVe2,
            List<int> gheDiIds,
            List<int>? gheDi2Ids,
            List<int>? gheVeIds,
            List<int>? gheVe2Ids,
            List<PassengerInputModel> passengers,
            string nguoiLienHe,
            string sdtLienHe,
            string emailLienHe,
            List<string>? selectedServiceIds,
            string? maKM)
        {
            int nl = passengers?.Count(p => p.LoaiHanhKhach == "Người lớn") ?? 0;
            int te = passengers?.Count(p => p.LoaiHanhKhach == "Trẻ em") ?? 0;
            int eb = passengers?.Count(p => p.LoaiHanhKhach == "Em bé") ?? 0;
            int seatedCount = nl + te;

            object routeBack = new { maChuyenBayDi, maChuyenBayDi2, maChuyenBayVe, maChuyenBayVe2, nguoiLon = Math.Max(1, nl), treEm = te, emBe = eb };

            if (passengers == null || passengers.Count == 0 || seatedCount < 1)
            {
                TempData["Error"] = "Thông tin hành khách không hợp lệ (cần tối thiểu 1 Người lớn).";
                return RedirectToAction("SelectSeats", routeBack);
            }
            if (gheDiIds == null || gheDiIds.Count != seatedCount)
            {
                TempData["Error"] = $"Vui lòng chọn đúng {seatedCount} ghế cho chặng lượt đi ({maChuyenBayDi}).";
                return RedirectToAction("SelectSeats", routeBack);
            }
            if (!string.IsNullOrWhiteSpace(maChuyenBayDi2) && (gheDi2Ids == null || gheDi2Ids.Count != seatedCount))
            {
                TempData["Error"] = $"Vui lòng chọn đúng {seatedCount} ghế cho chặng nối chuyến lượt đi ({maChuyenBayDi2}).";
                return RedirectToAction("SelectSeats", routeBack);
            }
            if (!string.IsNullOrWhiteSpace(maChuyenBayVe) && (gheVeIds == null || gheVeIds.Count != seatedCount))
            {
                TempData["Error"] = $"Vui lòng chọn đúng {seatedCount} ghế cho chặng lượt về ({maChuyenBayVe}).";
                return RedirectToAction("SelectSeats", routeBack);
            }
            if (!string.IsNullOrWhiteSpace(maChuyenBayVe2) && (gheVe2Ids == null || gheVe2Ids.Count != seatedCount))
            {
                TempData["Error"] = $"Vui lòng chọn đúng {seatedCount} ghế cho chặng nối chuyến lượt về ({maChuyenBayVe2}).";
                return RedirectToAction("SelectSeats", routeBack);
            }

            var res = await _bookingService.ExecuteUnifiedHoldAsync(
                User.GetUserId()!,
                maChuyenBayDi, maChuyenBayDi2, maChuyenBayVe, maChuyenBayVe2,
                gheDiIds, gheDi2Ids, gheVeIds, gheVe2Ids,
                passengers, nguoiLienHe, sdtLienHe, emailLienHe,
                selectedServiceIds, maKM);

            if (!res.Success)
            {
                TempData["Error"] = res.ErrorMessage;
                return RedirectToAction("SelectSeats", routeBack);
            }
            return RedirectToAction("Payment", new { maDatCho = res.MaDatCho, maGD = res.MaGiaoDich });
        }

        // =========================================================================
        // 2. THANH TOÁN VIETQR SANDBOX (ANTI-IDOR)
        // =========================================================================
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Payment(string maDatCho, string? maGD = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return RedirectToAction("Index", "Home");
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            var don = await _bookingService.GetBookingHeaderDictAsync(pnr);
            if (don == null) return NotFound();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            PaymentInitiationResult? txn = null;
            if (!string.IsNullOrWhiteSpace(maGD))
            {
                const string qTxn = @"
                    SELECT MaGiaoDich, MaDatCho, LoaiGiaoDich, SoTien, NoiDungCK, QrImageUrl, Signature, HanThanhToan, TrangThai,
                           AnhChuyenKhoanUrl, NgayGuiMinhChung, LyDoTuChoi
                    FROM GiaoDichThanhToan WHERE MaGiaoDich = @GD AND MaDatCho = @PNR;";
                using var cmd = new SqlCommand(qTxn, conn);
                cmd.Parameters.AddWithValue("@GD", maGD);
                cmd.Parameters.AddWithValue("@PNR", pnr);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    ViewBag.TransactionStatus = rd.GetString(8);
                    ViewBag.ProofUrl = rd.IsDBNull(9) ? null : rd.GetString(9);
                    ViewBag.ProofTime = rd.IsDBNull(10) ? (DateTime?)null : rd.GetDateTime(10);
                    ViewBag.RejectReason = rd.IsDBNull(11) ? null : rd.GetString(11);
                    txn = new PaymentInitiationResult(
                        rd.GetString(0), rd.GetString(1), rd.GetString(2), rd.GetDecimal(3),
                        rd.IsDBNull(4) ? pnr : rd.GetString(4),
                        rd.IsDBNull(5) ? "" : rd.GetString(5),
                        rd.IsDBNull(6) ? "" : rd.GetString(6),
                        rd.GetDateTime(7));
                }
            }

            if (txn == null)
            {
                string trangThaiDon = don["TrangThaiDonHang"].ToString() ?? "";
                if (trangThaiDon != "Chờ thanh toán" && trangThaiDon != "Chờ duyệt thanh toán")
                {
                    TempData["Info"] = $"Đơn đặt chỗ {pnr} hiện ở trạng thái: {trangThaiDon}.";
                    return RedirectToAction("Lookup", new { maDatCho = pnr });
                }

                decimal tienVe = Convert.ToDecimal(don["TongTienSauGiam"]);
                decimal tienDvCho;
                using (var cmdDv = new SqlCommand("SELECT ISNULL(SUM(ThanhTien), 0) FROM ChiTietDichVuDatVe WHERE MaDatCho = @Ma AND TrangThaiThanhToan = N'Chờ thanh toán'", conn))
                {
                    cmdDv.Parameters.AddWithValue("@Ma", pnr);
                    tienDvCho = Convert.ToDecimal(await cmdDv.ExecuteScalarAsync());
                }

                txn = await _paymentGateway.CreateOrGetTransactionAsync(
                    conn, pnr, "VE_MAY_BAY", "Chuyển khoản ngân hàng (VietQR)",
                    tienVe + tienDvCho, Convert.ToDateTime(don["HanThanhToan"]));

                using var qMeta = new SqlCommand("SELECT TrangThai, AnhChuyenKhoanUrl, NgayGuiMinhChung, LyDoTuChoi FROM GiaoDichThanhToan WHERE MaGiaoDich = @GD;", conn);
                qMeta.Parameters.AddWithValue("@GD", txn.MaGiaoDich);
                using var rdMeta = await qMeta.ExecuteReaderAsync();
                if (await rdMeta.ReadAsync())
                {
                    ViewBag.TransactionStatus = rdMeta.GetString(0);
                    ViewBag.ProofUrl = rdMeta.IsDBNull(1) ? null : rdMeta.GetString(1);
                    ViewBag.ProofTime = rdMeta.IsDBNull(2) ? (DateTime?)null : rdMeta.GetDateTime(2);
                    ViewBag.RejectReason = rdMeta.IsDBNull(3) ? null : rdMeta.GetString(3);
                }
            }

            var dtVe = new DataTable();
            using (var da = new SqlDataAdapter("SELECT * FROM vw_ChiTietVeVaHanhKhach WHERE MaDatCho = @Ma ORDER BY HuongBay, ThuTuChang", conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                da.Fill(dtVe);
            }

            string curTxnStatus = ViewBag.TransactionStatus?.ToString() ?? "Chờ thanh toán";
            bool isUnderReview = curTxnStatus is "Chờ duyệt" or "Chờ xác nhận ngân hàng";
            int remainingSec = isUnderReview
                ? Math.Max(600, (int)(txn.HanThanhToan - DateTime.Now).TotalSeconds)
                : Math.Max(0, (int)(txn.HanThanhToan - DateTime.Now).TotalSeconds);

            if (curTxnStatus is not ("Chờ thanh toán" or "Chờ duyệt" or "Chờ xác nhận ngân hàng") || (!isUnderReview && remainingSec == 0))
            {
                TempData["Info"] = curTxnStatus == "Chờ thanh toán" ? "Giao dịch đã hết thời gian thanh toán." : $"Giao dịch hiện {curTxnStatus.ToLowerInvariant()}.";
                return RedirectToAction(nameof(Lookup), new { maDatCho = pnr });
            }
            ViewBag.DonDi = don;
            ViewBag.Txn = txn;
            ViewBag.RemainingSeconds = remainingSec;
            ViewBag.TongThanhToan = txn.SoTien;
            ViewBag.DanhSachVe = dtVe;
            ViewBag.TransactionStatus = curTxnStatus;
            return View();
        }

        // =========================================================================
        // 3. CHUYẾN BAY CỦA TÔI & DỊCH VỤ BỔ SUNG / ĐỔI GHẾ (ANTI-IDOR)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet]
        public async Task<IActionResult> MyBookings()
        {
            string maKH = User.GetUserId()!;
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var list = new List<Dictionary<string, object>>();
            using (var cmd = new SqlCommand("SELECT v.* FROM vw_LichSuDatVeKhachHang v WHERE v.MaKH = @MaKH ORDER BY v.NgayDat DESC;", conn))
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

            ViewBag.Bookings = list;
            ViewBag.ReviewOptions = await LoadReviewOptionsAsync(conn, maKH, null);
            ViewBag.DichVuBoSung = await _bookingService.GetAddonServicesAsync();
            return View();
        }

        [Authorize]
        [HttpPost]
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
            return RedirectToAction("Payment", new { maDatCho, maGD });
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeSeatAfterBooking(string maDatCho, string maVe, int maGheMoi)
        {
            if (User.IsStaff() && !User.HasStaffRole(3, 4)) return Forbid();
            if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();
            var (ok, msg) = await _ticketService.ChangeSeatAsync(maVe, maGheMoi, User.GetUserType() ?? "KH", User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg;
            else TempData["Error"] = msg;
            return RedirectToAction("Lookup", new { maDatCho });
        }

        // =========================================================================
        // 4. HÓA ĐƠN VAT 72H & CHỨNG TỪ PDF (ANTI-IDOR)
        // =========================================================================
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Invoice(string maDatCho, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            if (pdf) return await LoadInvoiceViewDataAsync(conn, maDatCho, pdf: true);
            bool alreadyIssued = false;
            string savedLoai = "Cá nhân";
            string? savedTen = null, savedMst = null, savedDiaChi = null, savedEmail = null;
            using (var q = new SqlCommand("SELECT DaXuatHoaDon, LoaiHoaDonVAT, TenCongTyVAT, MaSoThueVAT, DiaChiCongTyVAT, EmailNhanHoaDon FROM HoaDon WHERE MaDatCho = @Ma", conn))
            {
                q.Parameters.AddWithValue("@Ma", maDatCho);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return NotFound();
                alreadyIssued = !rd.IsDBNull(0) && Convert.ToBoolean(rd.GetValue(0));
                if (!rd.IsDBNull(1)) savedLoai = rd.GetString(1);
                if (!rd.IsDBNull(2)) savedTen = rd.GetString(2);
                if (!rd.IsDBNull(3)) savedMst = rd.GetString(3);
                if (!rd.IsDBNull(4)) savedDiaChi = rd.GetString(4);
                if (!rd.IsDBNull(5)) savedEmail = rd.GetString(5);
            }

            if (alreadyIssued) return await LoadInvoiceViewDataAsync(conn, maDatCho);
            return await BuildInvoiceViewAsync(maDatCho, savedLoai, savedTen, savedMst, savedDiaChi, savedEmail);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestVatInvoice(string maDatCho, string loaiHoaDonVAT, string? tenCongTyVAT, string? maSoThueVAT, string? diaChiCongTyVAT, string? emailNhanHoaDon)
        {
            if (User.IsStaff() && !User.HasStaffRole(2, 3, 4)) return Forbid();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            if (loaiHoaDonVAT == "Doanh nghiệp")
            {
                if (string.IsNullOrWhiteSpace(tenCongTyVAT) || !VietnameseCurrencyHelper.IsValidTaxCode(maSoThueVAT))
                {
                    TempData["Error"] = "Xuất hóa đơn doanh nghiệp bắt buộc nhập Tên công ty và Mã số thuế hợp lệ (10 hoặc 13 chữ số).";
                    return RedirectToAction("Lookup", new { maDatCho });
                }
            }
            return await BuildInvoiceViewAsync(maDatCho, loaiHoaDonVAT, tenCongTyVAT, maSoThueVAT, diaChiCongTyVAT, emailNhanHoaDon);
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> ExportETicketPdf(string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            var don = await _bookingService.GetBookingHeaderDictAsync(pnr);
            if (don == null) return NotFound();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            var rows = new List<List<string>>();
            using (var cmd = new SqlCommand("SELECT MaVe, TenHanhKhach, LoaiHanhKhach, MaChuyenBay, MaSanBayDi, MaSanBayDen, NgayGioBay, SoGhe, TenHangGhe, TrangThaiVe FROM vw_ChiTietVeVaHanhKhach WHERE MaDatCho = @Ma ORDER BY HuongBay, ThuTuChang;", conn))
            {
                cmd.Parameters.AddWithValue("@Ma", pnr);
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    rows.Add(new List<string>
                    {
                        rd.GetString(0),
                        $"{rd.GetString(1)} ({rd.GetString(2)})",
                        $"{rd.GetString(3)}: {rd.GetString(4)}→{rd.GetString(5)}",
                        rd.GetDateTime(6).ToString("HH:mm dd/MM/yyyy"),
                        $"{rd.GetString(7)} / {rd.GetString(8)}",
                        rd.GetString(9)
                    });
                }
            }

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "E_TICKET",
                MaThamChieu = pnr,
                TieuDe = "VÉ ĐIỆN TỬ & XÁC NHẬN HÀNH TRÌNH (E-TICKET)",
                PhuDe = $"Mã đặt chỗ PNR: {pnr}",
                NguoiLap = User.IsStaff() ? $"{User.GetDisplayName()} ({User.GetUserId()})" : "Phòng Vé Điện Tử SkyVN Air",
                NguoiDuyet = don["TrangThaiDonHang"].ToString() == "Đã thanh toán" ? "Bộ phận Kế toán / Đối soát SkyVN" : "Chưa thanh toán",
                NguoiNhan = don["TenKH"].ToString(),
                TongTien = Convert.ToDecimal(don["TongTienSauGiam"]) + Convert.ToDecimal(don["TienDichVuThem"]),
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã đặt chỗ (PNR)", pnr),
                    ("Khách hàng", $"{don["TenKH"]} ({don["SDT"]})"),
                    ("Loại hành trình", don["LoaiHanhTrinh"].ToString()!),
                    ("Trạng thái đơn", don["TrangThaiDonHang"].ToString()!),
                    ("Ngày đặt", Convert.ToDateTime(don["NgayDat"]).ToString("HH:mm dd/MM/yyyy")),
                    ("Mã hóa đơn", string.IsNullOrEmpty(don["MaHD"].ToString()) ? "Chưa xuất" : don["MaHD"].ToString()!)
                },
                TableHeaders = new() { "Mã vé", "Hành khách", "Chuyến bay", "Khởi hành", "Ghế / Hạng", "Trạng thái" },
                TableRows = rows,
                GhiChuChanTrang = new()
                {
                    "Hành khách vui lòng mang giấy tờ tùy thân bản gốc (CCCD/Hộ chiếu) khi làm thủ tục tại sân bay.",
                    "Quầy thủ tục đóng trước giờ bay 40 phút đối với chuyến bay nội địa."
                }
            };

            var (bytes, _) = await _pdfService.GenerateAsync(model);
            return File(bytes, "application/pdf", $"ETicket_{pnr}.pdf");
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> ItineraryForm(string maDatCho, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var dtDon = new DataTable();
            using (var da = new SqlDataAdapter(@"
                SELECT v.*, pdc.MaKM, pdc.GhiChu, kh.CCCD, kh.LoaiKhachHang, kh.DiaChi
                FROM vw_LichSuDatVeKhachHang v
                JOIN PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                JOIN KhachHang kh ON v.MaKH = kh.MaKH
                WHERE v.MaDatCho = @Ma;", conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                da.Fill(dtDon);
            }
            if (dtDon.Rows.Count == 0) return NotFound();
            ViewBag.DonDatCho = dtDon.Rows[0];

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter(@"
                SELECT v.*, mb.MaMayBay, mb.TenMayBay
                FROM vw_ChiTietVeVaHanhKhach v
                JOIN ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                JOIN MayBay mb ON cb.MaMayBay = mb.MaMayBay
                WHERE v.MaDatCho = @Ma ORDER BY v.HuongBay, v.ThuTuChang, v.MaVe;", conn))
            {
                daVe.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daVe.Fill(dtVe);
            }
            ViewBag.DanhSachVe = dtVe;

            var dtDV = new DataTable();
            using (var daDV = new SqlDataAdapter(@"
                SELECT dv.TenDV, dv.LoaiDV, ct.SoLuong, ct.ThanhTien, ct.TrangThaiThanhToan, v.TenHanhKhach, v.MaChuyenBay
                FROM ChiTietDichVuDatVe ct JOIN DichVuBoSung dv ON ct.MaDV = dv.MaDV
                LEFT JOIN dbo.VeMayBay v ON v.MaVe = ct.MaVe WHERE ct.MaDatCho = @Ma;", conn))
            {
                daDV.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daDV.Fill(dtDV);
            }
            ViewBag.DanhSachDichVu = dtDV;
            if (pdf)
            {
                var row = dtDon.Rows[0];
                var model = Document("PNR_ITINERARY", pnr, "BM1 · Phiếu xác nhận đặt chỗ và lịch trình bay");
                model.NguoiNhan = row["NguoiLienHe"].ToString();
                model.ThongTinChung = [("Mã đặt chỗ", pnr), ("Trạng thái", Text(row, "TrangThaiDonHang")),
                    ("Vé sau giảm", Money(row, "TongTienSauGiam"))];
                model.TableHeaders = ["Mã vé", "Hành khách", "Chuyến / tuyến", "Giờ bay", "Ghế", "Trạng thái"];
                model.TableRows = dtVe.AsEnumerable().Select(v => new List<string> {
                    Text(v,"MaVe"), Text(v,"TenHanhKhach"), $"{v["MaChuyenBay"]} · {v["MaSanBayDi"]} → {v["MaSanBayDen"]}",
                    Date(v,"NgayGioBay"), Text(v,"SoGhe"), Text(v,"TrangThaiVe") }).ToList();
                foreach (DataRow d in dtDV.Rows)
                    model.GhiChuChanTrang.Add($"{d["TenDV"]} · {(d.IsNull("TenHanhKhach") ? "Cả đơn" : d["TenHanhKhach"])} · {d["MaChuyenBay"]} · {Money(d,"ThanhTien")} · {d["TrangThaiThanhToan"]}");
                return await DownloadDocumentAsync(model, "BM1");
            }
            return View("ItineraryForm");
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> CancellationForm(string? maVe, int? maYeuCau, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maVe) && !maYeuCau.HasValue) return NotFound();
            if (!string.IsNullOrWhiteSpace(maVe) && !await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();
            if (maYeuCau.HasValue && !await _bookingService.CanAccessRequestAsync(User, maYeuCau.Value, ClientIp())) return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT TOP 1
                       yc.MaYeuCau, yc.MaVe, yc.LoaiYeuCau, yc.NgayYeuCau, yc.LyDo,
                       yc.PhanTramHoan, yc.SoTienGoc, yc.PhiPhat, yc.SoTienHoan,
                       yc.TrangThai AS TrangThaiYeuCau, yc.NgayXuLy, yc.GhiChu,
                       yc.MaGiaoDichThuThem, yc.MaNVXuLy, ISNULL(nv.TenNV + N' (' + yc.MaNVXuLy + N')', N'Đang chờ CSKH tiếp nhận') AS TenNVXuLy,
                       v.MaDatCho, v.TenHanhKhach, v.SoGiayTo, v.LoaiGiayTo,
                       v.MaChuyenBay, v.NgayGioBay, v.MaSanBayDi, v.MaSanBayDen, v.ThanhPhoDi, v.ThanhPhoDen,
                       ISNULL(v.SoGhe, '---') AS SoGhe, v.TenHangGhe,
                       DATEDIFF(SECOND, yc.NgayYeuCau, v.NgayGioBay) / 3600.0 AS GioTruocBay,
                       ISNULL(h.PhuongThucHoan, N'Chưa ghi nhận') AS PhuongThucHoan, h.TrangThai AS TrangThaiChi, h.NgayChi
                FROM YeuCauHuyDoiVe yc
                JOIN vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN NhanVien nv ON yc.MaNVXuLy = nv.MaNV
                 OUTER APPLY (SELECT TOP (1) ht.PhuongThucHoan, ht.TrangThai, ht.NgayChi FROM dbo.HoanTien ht
                     WHERE ht.MaYeuCau=yc.MaYeuCau ORDER BY ht.MaHoanTien DESC) h
                WHERE yc.LoaiYeuCau = N'Hủy vé'
                  AND ((@MaYC IS NOT NULL AND yc.MaYeuCau = @MaYC)
                       OR (@MaVe IS NOT NULL AND yc.MaVe = @MaVe))
                ORDER BY yc.MaYeuCau DESC;";

            var dt = new DataTable();
            using (var da = new SqlDataAdapter(sql, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@MaYC", maYeuCau.HasValue ? maYeuCau.Value : DBNull.Value);
                da.SelectCommand.Parameters.AddWithValue("@MaVe", string.IsNullOrWhiteSpace(maVe) ? DBNull.Value : maVe.Trim());
                da.Fill(dt);
            }
            if (dt.Rows.Count == 0)
            {
                TempData["Error"] = "Không tìm thấy phiếu yêu cầu hủy vé cho vé này.";
                return RedirectToAction("Lookup");
            }

            var refund = dt.Rows[0];
            if (pdf)
            {
                var model = Document("PHIEU_HUY_VE", Text(refund,"MaYeuCau"), "BM4 · Phiếu yêu cầu hủy vé và hoàn tiền");
                model.NguoiNhan = Text(refund,"TenHanhKhach");
                model.ThongTinChung = [("Mã đặt chỗ / vé", $"{refund["MaDatCho"]} / {refund["MaVe"]}"),
                    ("Chuyến và giờ bay", $"{refund["MaChuyenBay"]} · {Date(refund,"NgayGioBay")}"),
                    ("Trạng thái yêu cầu", Text(refund,"TrangThaiYeuCau")), ("Giá gốc", Money(refund,"SoTienGoc")),
                    ("Phí hủy", Money(refund,"PhiPhat")), ("Tỷ lệ hoàn", $"{refund["PhanTramHoan"]}%"),
                    ("Số tiền hoàn", Money(refund,"SoTienHoan")), ("Trạng thái chi", Text(refund,"TrangThaiChi")),
                    ("Ngày chi", Date(refund,"NgayChi")), ("Nhân viên", Text(refund,"TenNVXuLy")), ("Lý do", Text(refund,"LyDo"))];
                return await DownloadDocumentAsync(model, "BM4");
            }
            ViewBag.PhieuHuy = refund;
            ViewBag.Timeline = await _timelineService.GetAsync("HUY_DOI_VE", dt.Rows[0]["MaYeuCau"].ToString()!, chiCongKhai: !User.IsStaff());
            return View("CancellationForm");
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> ExchangeForm(string? maVeCu, int? maYeuCau, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maVeCu) && !maYeuCau.HasValue) return NotFound();
            if (!string.IsNullOrWhiteSpace(maVeCu) && !await _bookingService.CanAccessTicketAsync(User, maVeCu, ClientIp())) return Forbid();
            if (maYeuCau.HasValue && !await _bookingService.CanAccessRequestAsync(User, maYeuCau.Value, ClientIp())) return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT TOP 1
                       yc.MaYeuCau, yc.MaVe AS MaVeCu, yc.LoaiYeuCau, yc.NgayYeuCau, yc.NgayXuLy, yc.LyDo,
                       COALESCE(NULLIF(yc.SoTienGoc, 0), vOld.GiaVe) AS GiaVeCu, yc.PhiPhat AS TongThuThem, yc.PhiChenhLech, yc.TrangThai AS TrangThaiYeuCau,
                       yc.MaGiaoDichThuThem, yc.MaNVXuLy, ISNULL(nv.TenNV + N' (' + yc.MaNVXuLy + N')', N'Đang chờ CSKH tiếp nhận') AS TenNVXuLy,
                       vOld.MaDatCho, vOld.TenHanhKhach, vOld.MaChuyenBay AS MaCBCu, vOld.NgayGioBay AS GioBayCu,
                       vOld.MaSanBayDi AS SanBayDiCu, vOld.MaSanBayDen AS SanBayDenCu,
                       ISNULL(vOld.SoGhe, '---') AS SoGheCu,
                       ISNULL(yc.MaChuyenBayMoi, '') AS MaCBMoi,
                       cbNew.NgayGioBay AS GioBayMoi,
                       tbNew.MaSanBayDi AS SanBayDiMoi, tbNew.MaSanBayDen AS SanBayDenMoi,
                       ISNULL(gNew.SoGhe, '---') AS SoGheMoi,
                       COALESCE(yc.MaVeMoi, vNew.MaVe) AS MaVeMoi,
                       COALESCE(vNew.GiaVe, yc.GiaVeMoi, COALESCE(NULLIF(yc.SoTienGoc, 0), vOld.GiaVe) + yc.PhiChenhLech) AS GiaVeMoi,
                       kh.Email AS EmailKhach
                FROM YeuCauHuyDoiVe yc
                JOIN vw_ChiTietVeVaHanhKhach vOld ON yc.MaVe = vOld.MaVe
                JOIN PhieuDatCho pdc ON vOld.MaDatCho = pdc.MaDatCho
                JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
                LEFT JOIN NhanVien nv ON yc.MaNVXuLy = nv.MaNV
                LEFT JOIN ChuyenBay cbNew ON yc.MaChuyenBayMoi = cbNew.MaChuyenBay
                LEFT JOIN TuyenBay tbNew ON cbNew.MaTuyenBay = tbNew.MaTuyenBay
                LEFT JOIN GheNgoi gNew ON yc.MaGheMoi = gNew.MaGhe
                OUTER APPLY (
                    SELECT TOP 1 vn.MaVe, vn.GiaVe
                    FROM VeMayBay vn
                    WHERE yc.TrangThai = N'Đã hoàn tất' AND (
                        vn.MaVe = yc.MaVeMoi OR (yc.MaVeMoi IS NULL AND vn.MaDatCho = vOld.MaDatCho
                        AND vn.MaChuyenBay = yc.MaChuyenBayMoi AND vn.MaGhe = yc.MaGheMoi AND vn.MaVe <> yc.MaVe))
                    ORDER BY vn.MaVe DESC
                ) vNew
                WHERE yc.LoaiYeuCau = N'Đổi vé'
                  AND ((@MaYC IS NOT NULL AND yc.MaYeuCau = @MaYC)
                       OR (@MaVe IS NOT NULL AND yc.MaVe = @MaVe))
                ORDER BY yc.MaYeuCau DESC;";

            var dt = new DataTable();
            using (var da = new SqlDataAdapter(sql, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@MaYC", maYeuCau.HasValue ? maYeuCau.Value : DBNull.Value);
                da.SelectCommand.Parameters.AddWithValue("@MaVe", string.IsNullOrWhiteSpace(maVeCu) ? DBNull.Value : maVeCu.Trim());
                da.Fill(dt);
            }
            if (dt.Rows.Count == 0)
            {
                TempData["Error"] = "Không tìm thấy phiếu xác nhận đổi vé cho vé này.";
                return RedirectToAction("Lookup");
            }

            var change = dt.Rows[0];
            if (pdf)
            {
                bool issued = Text(change,"TrangThaiYeuCau") == "Đã hoàn tất";
                var model = Document("PHIEU_DOI_VE", Text(change,"MaYeuCau"), "BM5 · Phiếu yêu cầu đổi vé");
                model.NguoiNhan = Text(change,"TenHanhKhach");
                model.ThongTinChung = [("Mã đặt chỗ", Text(change,"MaDatCho")), ("Trạng thái", Text(change,"TrangThaiYeuCau")),
                    ("Chênh lệch giá", Money(change,"PhiChenhLech")), ("Phí đổi", Money(change,"TongThuThem")),
                    ("Tổng thu thêm", $"{Convert.ToDecimal(change["PhiChenhLech"]) + Convert.ToDecimal(change["TongThuThem"]):N0} VNĐ"),
                    ("Mã vé cũ", Text(change,"MaVeCu")), ("Mã vé mới", Text(change,"MaVeMoi"))];
                model.TableHeaders = ["Vé", "Mã vé", "Chuyến", "Giờ bay", "Ghế", "Giá"];
                model.TableRows = [
                    ["Cũ",Text(change,"MaVeCu"),Text(change,"MaCBCu"),Date(change,"GioBayCu"),Text(change,"SoGheCu"),Money(change,"GiaVeCu")],
                    [issued ? "Mới" : "Dự kiến",Text(change,"MaVeMoi"),Text(change,"MaCBMoi"),Date(change,"GioBayMoi"),
                        Text(change,"SoGheMoi"),Money(change,"GiaVeMoi")]
                ];
                return await DownloadDocumentAsync(model, "BM5");
            }
            ViewBag.PhieuDoi = change;
            ViewBag.Timeline = await _timelineService.GetAsync("HUY_DOI_VE", dt.Rows[0]["MaYeuCau"].ToString()!, chiCongKhai: !User.IsStaff());
            return View("ExchangeForm");
        }

        // =========================================================================
        // 5. TRA CỨU PNR (BẮT BUỘC XÁC MINH CHO KHÁCH VÃNG LAI + RATE LIMIT 5/15P)
        // =========================================================================
        [HttpGet]
        public async Task<IActionResult> Lookup(string? maDatCho, string? hoTenHoacSdt = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return View();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            string ip = ClientIp();
            bool isOwnerOrStaff = await _bookingService.CanAccessBookingAsync(User, pnr, ip);

            if (!isOwnerOrStaff)
            {
                if (_bookingService.IsLookupRateLimited(ip))
                {
                    ViewBag.NotFound = "Bạn đã tra cứu sai quá 5 lần trong 15 phút. Vui lòng thử lại sau hoặc đăng nhập tài khoản!";
                    return View();
                }

                if (string.IsNullOrWhiteSpace(hoTenHoacSdt))
                {
                    ViewBag.NotFound = "Để bảo mật thông tin hồ sơ đặt chỗ, khách chưa đăng nhập bắt buộc nhập chính xác Họ tên hành khách/người đặt hoặc Số điện thoại liên hệ kèm Mã PNR.";
                    return View();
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
                return View();
            }

            if (!isOwnerOrStaff) _bookingService.ResetLookupFailure(ip);

            ViewBag.DonDatCho = dtDon.Rows[0];
            ViewBag.CanMutate = isOwnerOrStaff;

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter("SELECT v.*, cb.MaTuyenBay AS TuyenCuaVe, cb.TrangThai AS TinhTrangChuyen FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaDatCho = @Ma ORDER BY v.HuongBay, v.ThuTuChang", conn))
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
            using (var daCB = new SqlDataAdapter(@"
                WITH Available AS (
                    SELECT cb.MaChuyenBay, cb.MaTuyenBay, cb.MaSanBayDi, cb.MaSanBayDen, cb.NgayGioBay,
                           ROW_NUMBER() OVER (PARTITION BY cb.MaTuyenBay ORDER BY cb.NgayGioBay) AS Position
                    FROM dbo.vw_DanhSachChuyenBayChiTiet cb
                    WHERE cb.TrangThaiChuyenBay = N'Đang mở bán' AND cb.SoGheTrong > 0
                      AND cb.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                      AND EXISTS (
                        SELECT 1 FROM dbo.VeMayBay v JOIN dbo.ChuyenBay oldFlight ON oldFlight.MaChuyenBay = v.MaChuyenBay
                        WHERE v.MaDatCho = @Ma AND v.TrangThai = N'Đã xuất vé' AND oldFlight.MaTuyenBay = cb.MaTuyenBay
                          AND oldFlight.NgayGioBay >= DATEADD(HOUR, 24, GETDATE())
                      )
                )
                SELECT * FROM Available WHERE Position <= 80 ORDER BY NgayGioBay;", conn))
            {
                daCB.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daCB.Fill(dtCB);
            }
            ViewBag.ChuyenBayKhac = dtCB;
            if (User.IsCustomer() && isOwnerOrStaff)
                ViewBag.ReviewOptions = await LoadReviewOptionsAsync(conn, User.GetUserId()!, pnr);
            ViewBag.DichVuBoSung = await _bookingService.GetAddonServicesAsync();

            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetAvailableSeats(string maChuyenBay)
        {
            var list = await _seatService.GetAvailableSeatsAsync(maChuyenBay);
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetSeatMapStatus(string maChuyenBay)
        {
            var seats = await _seatService.GetSeatsForFlightAsync(maChuyenBay);
            return Json(seats);
        }

        // =========================================================================
        // 6. GỬI YÊU CẦU HỦY VÉ / ĐỔI VÉ (KHÔNG TỰ HOÀN TẤT — CHUYỂN QUA CSKH & THU NGÂN)
        // =========================================================================
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelTicket(string maDatCho, string maVe, string lyDo, string? taiKhoanNhanHoan = null)
        {
            if (User.IsStaff() && !User.HasStaffRole(3, 4)) return Forbid();
            if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();

            var res = await _refundService.SubmitCancelRequestAsync(
                maVe, lyDo, taiKhoanNhanHoan, User.GetUserId()!, User.GetDisplayName(), false, ClientIp());
            if (res.Success) TempData["Success"] = res.Message;
            else TempData["Error"] = res.Message;

            return RedirectToAction("Lookup", new { maDatCho });
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RescheduleTicket(string maDatCho, string maVeCu, string maChuyenBayMoi, int maGheMoi, string maHangGheMoi, string? lyDo = null)
        {
            if (User.IsStaff() && !User.HasStaffRole(3, 4)) return Forbid();
            if (!await _bookingService.CanAccessTicketAsync(User, maVeCu, ClientIp())) return Forbid();

            var res = await _refundService.SubmitRescheduleRequestAsync(
                maVeCu, maChuyenBayMoi, maGheMoi, maHangGheMoi, lyDo, User.GetUserId()!, User.GetDisplayName(), false, ClientIp());
            if (res.Success) TempData["Success"] = res.Message;
            else TempData["Error"] = res.Message;

            return RedirectToAction("Lookup", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost]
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
                using var conn = new SqlConnection(_connStr);
                await conn.OpenAsync();
                using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
                using var cmd = new SqlCommand(@"
                    INSERT INTO dbo.DanhGiaChuyenBay (MaKH, MaChuyenBay, MaVe, SoSao, NoiDung)
                    SELECT TOP (1) @MaKH, cb.MaChuyenBay, v.MaVe, @Sao, @ND
                    FROM dbo.PhieuDatCho p
                    JOIN dbo.VeMayBay v ON v.MaDatCho = p.MaDatCho
                    JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                    WHERE p.MaKH = @MaKH AND p.MaDatCho = @PNR AND cb.MaChuyenBay = @MaCB
                      AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                      AND cb.TrangThai = N'Đã hạ cánh'
                      AND NOT EXISTS (
                        SELECT 1 FROM dbo.DanhGiaChuyenBay WITH (UPDLOCK, HOLDLOCK)
                        WHERE MaKH = @MaKH AND MaChuyenBay = @MaCB
                      )
                    ORDER BY v.MaVe;", conn, tx);
                cmd.Parameters.AddWithValue("@MaKH", User.GetUserId()!);
                cmd.Parameters.AddWithValue("@PNR", maDatCho);
                cmd.Parameters.AddWithValue("@MaCB", maChuyenBay);
                cmd.Parameters.AddWithValue("@Sao", soSao);
                cmd.Parameters.AddWithValue("@ND", (object?)content ?? DBNull.Value);
                int inserted = await cmd.ExecuteNonQueryAsync();
                tx.Commit();

                if (inserted == 1)
                    TempData["Success"] = "Cảm ơn bạn đã gửi đánh giá chuyến bay!";
                else
                    TempData["Error"] = "Vé chưa đủ điều kiện đánh giá hoặc bạn đã đánh giá chuyến này.";
            }
            return fromMyBookings ? RedirectToAction("MyBookings") : RedirectToAction("Lookup", new { maDatCho });
        }

        private static async Task<List<FlightReviewOption>> LoadReviewOptionsAsync(SqlConnection conn, string maKH, string? pnr)
        {
            using var cmd = new SqlCommand(@"
                SELECT cb.MaChuyenBay, MIN(p.MaDatCho), tb.MaSanBayDi, tb.MaSanBayDen
                FROM dbo.PhieuDatCho p
                JOIN dbo.VeMayBay v ON v.MaDatCho = p.MaDatCho
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                JOIN dbo.TuyenBay tb ON tb.MaTuyenBay = cb.MaTuyenBay
                WHERE p.MaKH = @KH AND (@PNR IS NULL OR p.MaDatCho = @PNR)
                  AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in') AND cb.TrangThai = N'Đã hạ cánh'
                  AND NOT EXISTS (SELECT 1 FROM dbo.DanhGiaChuyenBay d WHERE d.MaKH = @KH AND d.MaChuyenBay = cb.MaChuyenBay)
                GROUP BY cb.MaChuyenBay, tb.MaSanBayDi, tb.MaSanBayDen;", conn);
            cmd.Parameters.AddWithValue("@KH", maKH);
            cmd.Parameters.AddWithValue("@PNR", (object?)pnr ?? DBNull.Value);

            var options = new List<FlightReviewOption>();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                options.Add(new FlightReviewOption(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            return options;
        }

        private async Task<IActionResult> BuildInvoiceViewAsync(
            string maDatCho, string loaiHoaDonVAT, string? tenCongTyVAT, string? maSoThueVAT, string? diaChiCongTyVAT, string? emailNhanHoaDon)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                using (var cmdCheck = new SqlCommand("sp_XuatHoaDonTrong72Gio", conn))
                {
                    cmdCheck.CommandType = CommandType.StoredProcedure;
                    cmdCheck.Parameters.AddWithValue("@MaDatCho", maDatCho);
                    cmdCheck.Parameters.AddWithValue("@LoaiHoaDonVAT", loaiHoaDonVAT);
                    cmdCheck.Parameters.AddWithValue("@TenCongTyVAT", string.IsNullOrWhiteSpace(tenCongTyVAT) ? DBNull.Value : tenCongTyVAT.Trim());
                    cmdCheck.Parameters.AddWithValue("@MaSoThueVAT", string.IsNullOrWhiteSpace(maSoThueVAT) ? DBNull.Value : maSoThueVAT.Trim());
                    cmdCheck.Parameters.AddWithValue("@DiaChiCongTyVAT", string.IsNullOrWhiteSpace(diaChiCongTyVAT) ? DBNull.Value : diaChiCongTyVAT.Trim());
                    cmdCheck.Parameters.AddWithValue("@EmailNhanHoaDon", string.IsNullOrWhiteSpace(emailNhanHoaDon) ? DBNull.Value : emailNhanHoaDon.Trim());
                    await cmdCheck.ExecuteNonQueryAsync();
                }

                await _audit.LogAsync(User.GetUserType() ?? "KH", User.GetUserId(), User.GetDisplayName(),
                    "REQUEST_VAT_INVOICE", "HoaDon", maDatCho, null, new { loaiHoaDonVAT, maSoThueVAT }, ClientIp());

                return await LoadInvoiceViewDataAsync(conn, maDatCho);
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction("Lookup", new { maDatCho });
            }
        }

        private async Task<IActionResult> LoadInvoiceViewDataAsync(SqlConnection conn, string maDatCho, bool pdf = false)
        {
            const string sqlHD = @"
                SELECT hd.*, ISNULL(hd.MaGiaoDichNganHang, 'TXN_ONLINE') AS MaGiaoDich,
                       pdc.TongTienGoc, pdc.MaKM, pdc.TienGiam, pdc.TongTienSauGiam,
                       km.PhanTramGiam,
                       CASE WHEN DATEDIFF(HOUR, hd.NgayThanhToan, GETDATE()) <= 72 THEN 1 ELSE 0 END AS Within72h,
                       kh.TenKH, kh.CCCD, kh.SDT, kh.Email, kh.DiaChi
                FROM HoaDon hd
                JOIN PhieuDatCho pdc ON hd.MaDatCho = pdc.MaDatCho
                LEFT JOIN KhuyenMai km ON pdc.MaKM = km.MaKM
                JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
                WHERE hd.MaDatCho = @Ma;";
            var dtHD = new DataTable();
            using (var da = new SqlDataAdapter(sqlHD, conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                da.Fill(dtHD);
            }
            if (dtHD.Rows.Count == 0) return NotFound();
            ViewBag.HoaDon = dtHD.Rows[0];

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter("SELECT v.* FROM vw_ChiTietVeVaHanhKhach v WHERE v.MaDatCho = @Ma                 AND NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaVeMoi = v.MaVe)                 ORDER BY v.HuongBay,v.ThuTuChang", conn))
            {
                daVe.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                daVe.Fill(dtVe);
            }
            ViewBag.DanhSachVe = dtVe;

            var dtDV = new DataTable();
            using (var daDV = new SqlDataAdapter(@"
                SELECT dv.TenDV, dv.LoaiDV, ct.SoLuong, ct.ThanhTien, ct.MaGiaoDich
                FROM ChiTietDichVuDatVe ct
                JOIN DichVuBoSung dv ON ct.MaDV = dv.MaDV
                WHERE ct.MaDatCho = @Ma AND ct.TrangThaiThanhToan = N'Đã thanh toán';", conn))
            {
                daDV.SelectCommand.Parameters.AddWithValue("@Ma", maDatCho);
                daDV.Fill(dtDV);
            }
            ViewBag.DanhSachDichVu = dtDV;

            if (pdf)
            {
                var hd = dtHD.Rows[0];
                var model = Document("HOA_DON_VAT", Text(hd,"MaHD"), "Hóa đơn Giá trị Gia tăng Điện tử");
                model.NguoiNhan = hd.IsNull("TenCongTyVAT") ? Text(hd,"TenKH") : Text(hd,"TenCongTyVAT");
                model.TongTien = Convert.ToDecimal(hd["TongTien"]);
                decimal? tax = InvoiceTax.VatIncluded(model.TongTien.Value, hd["ThueSuatGTGT"]);
                model.ThongTinChung = [("Ký hiệu", "SKY/26E"), ("Mã hóa đơn", Text(hd,"MaHD")), ("PNR", maDatCho),
                    ("Ngày thanh toán", Date(hd,"NgayThanhToan")), ("Phương thức", Text(hd,"PhuongThuc")),
                    ("Trạng thái", Text(hd,"TrangThai")), ("Tiền vé sau giảm", Money(hd,"TienVe")),
                    ("Dịch vụ đã thanh toán", Money(hd,"TienDichVu")), ("Tổng thanh toán", Money(hd,"TongTien"))];
                if (!hd.IsNull("MaSoThueVAT")) model.ThongTinChung.Add(("Mã số thuế", Text(hd,"MaSoThueVAT")));
                if (tax.HasValue)
                {
                    model.ThongTinChung.Add(("Trước GTGT", $"{model.TongTien.Value - tax.Value:N0} VNĐ"));
                    model.ThongTinChung.Add(($"GTGT mô phỏng {hd["ThueSuatGTGT"]:0.##}%", $"{tax.Value:N0} VNĐ"));
                }
                else
                    model.GhiChuChanTrang.Add("Hóa đơn cũ chưa ghi thuế suất GTGT mô phỏng.");
                model.GhiChuChanTrang.Add("Chứng từ điện tử SkyVN Air.");
                return await DownloadDocumentAsync(model, "HoaDonVAT");
            }
            return View("Invoice");
        }
        private PdfDocumentModel Document(string type, string reference, string title) => new()
        {
            LoaiChungTu = type, MaThamChieu = reference, TieuDe = title,
            BaseVerifyUrl = _paymentGateway.ResolvePublicBaseUrl(Request), NguoiLap = "SkyVN Air"
        };

        private async Task<IActionResult> DownloadDocumentAsync(PdfDocumentModel model, string form)
        {
            var (bytes, _) = await _pdfService.GenerateAsync(model);
            return File(bytes, "application/pdf", $"{form}_{model.MaThamChieu}.pdf");
        }

        private static string Text(DataRow r, string column) => r.IsNull(column) ? "—" : r[column].ToString()!;
        private static string Date(DataRow r, string column) => r.IsNull(column) ? "—" : Convert.ToDateTime(r[column]).ToString("dd/MM/yyyy HH:mm");
        private static string Money(DataRow r, string column) => r.IsNull(column) ? "—" : $"{Convert.ToDecimal(r[column]):N0} VNĐ";

    }
}
