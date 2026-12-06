using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers
{
    public class FlightOpsController : Controller
    {
        private readonly string _connStr;
        private readonly IAuditService _audit;
        private readonly INotificationService _notif;
        private readonly ISeatService _seats;
        private readonly ITimelineService _timeline;

        public FlightOpsController(IConfiguration config, IAuditService audit, INotificationService notif, ISeatService seats, ITimelineService timeline)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _audit = audit;
            _notif = notif;
            _seats = seats;
            _timeline = timeline;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [HttpGet("/TrangThaiChuyenBay")]
        public IActionResult TrangThaiChuyenBay(string? maChuyenBay = null, DateTime? ngay = null, string? sanBayDi = null, string? sanBayDen = null)
        {
            DateTime filterDate = ngay?.Date ?? DateTime.Today;
            var dt = FlightOperationsQueries.GetFlightStatus(maChuyenBay, filterDate, sanBayDi, sanBayDen);

            ViewBag.ChuyenBays = dt;
            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.Ngay = filterDate.ToString("yyyy-MM-dd");
            ViewBag.SanBayDi = sanBayDi ?? "";
            ViewBag.SanBayDen = sanBayDen ?? "";
            ViewBag.SanBays = FlightOperationsQueries.GetAirports();
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpGet("/Admin/VanHanh")]
        public IActionResult VanHanh(DateTime? ngay = null, string? tuyen = null, string? trangThai = null, string tab = "chuyenbay", string sort = "default", int page = 1, int pageSize = 15)
        {
            page = Math.Max(1, page);
            pageSize = pageSize is 10 or 15 or 20 or 50 ? pageSize : 15;
            sort = sort is "newest" or "oldest" ? sort : "default";
            var (rows, total) = FlightOperationsQueries.GetAdminFlightsPaged(ngay, tuyen, trangThai, sort, page, pageSize);

            ViewBag.Flights = rows;
            ViewBag.Total = total;
            ViewBag.TotalRows = total;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            ViewBag.Ngay = ngay?.ToString("yyyy-MM-dd") ?? "";
            ViewBag.Tuyen = tuyen ?? "";
            ViewBag.TrangThai = trangThai ?? "";
            ViewBag.Tab = tab == "danhmuc" ? "danhmuc" : "chuyenbay";
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;

            ViewBag.TuyenBays = FlightOperationsQueries.GetRoutes();
            ViewBag.HangBays = FlightOperationsQueries.GetAirlines();
            ViewBag.MayBays = FlightOperationsQueries.GetAircraft();
            ViewBag.SanBaysFull = FlightOperationsQueries.GetAirportsFull();
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/CreateFlight")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateFlight(
            string maChuyenBay, string maTuyenBay, string maMayBay,
            DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan)
        {
            var (ok, msg) = await FlightOperationsQueries.CreateFlightAsync(
                _connStr, _audit, maChuyenBay, maTuyenBay, maMayBay, ngayGioBay, ngayGioDenDK, giaVeCoBan,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay = ngayGioBay.ToString("yyyy-MM-dd") });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/EditFlight")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditFlight(
            string maChuyenBay, DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan,
            string? returnNgay = null, string? returnTuyen = null, string? returnTrangThai = null)
        {
            var (ok, msg) = await FlightOperationsQueries.EditFlightAsync(
                _connStr, _audit, maChuyenBay, ngayGioBay, ngayGioDenDK, giaVeCoBan,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay = returnNgay, tuyen = returnTuyen, trangThai = returnTrangThai });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/UpdateStatus")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            string maChuyenBay, string trangThaiMoi, string? lyDo = null,
            string? returnNgay = null, string? returnTuyen = null, string? returnTrangThai = null)
        {
            var (ok, msg, createdCount) = await FlightOperationsQueries.UpdateFlightStatusAsync(
                _connStr, _audit, _notif, _seats, _timeline, maChuyenBay, trangThaiMoi, lyDo,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            if (ok && trangThaiMoi == "Đã hủy" && createdCount > 0)
            {
                TempData["CancelFlightCode"] = maChuyenBay.Trim().ToUpperInvariant();
                TempData["CancelRefundCount"] = createdCount;
            }
            return RedirectToAction(nameof(VanHanh), new { ngay = returnNgay, tuyen = returnTuyen, trangThai = returnTrangThai });
        }
    }
}
