using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers
{
    public class BookingController : Controller
    {
        private readonly string _connStr;
        private readonly IBookingService _bookingService;
        private readonly IPricingService _pricingService;
        private readonly ISeatService _seatService;
        private readonly IPromotionLoyaltyService _promotions;

        public BookingController(
            IConfiguration config,
            IBookingService bookingService,
            IPricingService pricingService,
            ISeatService seatService,
            IPromotionLoyaltyService promotions)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
            _pricingService = pricingService;
            _seatService = seatService;
            _promotions = promotions;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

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
        public async Task<IActionResult> PreviewVoucher(string? maKM, long tienVe)
        {
            if (string.IsNullOrWhiteSpace(maKM) || maKM.Length > 20 || tienVe < 0)
                return BadRequest();
            Response.Headers.CacheControl = "no-store";

            var choices = await _promotions.EvaluateVouchersForOrderAsync(User.GetUserId(), tienVe, null, null);
            var voucher = choices.FirstOrDefault(v => string.Equals(v.MaKM, maKM.Trim(), StringComparison.OrdinalIgnoreCase));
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
                selectedServiceIds, appliedVoucher, hangDi: draft.HangGheDi, hangVe: draft.HangGheVe,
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

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Payment(string maDatCho, [FromServices] BookingPaymentPageService pageService, string? maGD = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return RedirectToAction("Index", "Home");
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            var don = await _bookingService.GetBookingHeaderDictAsync(pnr);
            if (don == null) return NotFound();

            var (page, reason) = await pageService.LoadAsync(pnr, maGD, don);
            if (page == null)
            {
                TempData["Info"] = reason;
                return RedirectToAction("Lookup", "BookingLookup", new { maDatCho = pnr });
            }

            ViewBag.DonDi = don;
            ViewBag.Txn = page.Transaction;
            ViewBag.RemainingSeconds = page.RemainingSeconds;
            ViewBag.TongThanhToan = page.Transaction.SoTien;
            ViewBag.DanhSachVe = page.Tickets;
            ViewBag.TransactionStatus = page.Status;
            ViewBag.ProofUrl = page.ProofUrl;
            ViewBag.ProofTime = page.ProofTime;
            ViewBag.RejectReason = page.RejectReason;
            return View();
        }

    }
}
