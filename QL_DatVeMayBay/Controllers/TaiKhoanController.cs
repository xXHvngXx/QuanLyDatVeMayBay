using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;
using System.Text;

namespace QL_DatVeMayBay.Controllers
{
    public class TaiKhoanController : Controller
    {
        private readonly CustomerAccountService _accounts;
        private readonly IAuditService _audit;
        private readonly IBookingService _bookingService;

        public TaiKhoanController(IAuditService audit, IBookingService bookingService, CustomerAccountService accounts)
        {
            _accounts = accounts;
            _audit = audit;
            _bookingService = bookingService;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/TaiKhoan")]
        public IActionResult Index(string tab = "hoso")
        {
            string maKH = User.GetUserId()!;
            ViewBag.Tab = tab;

            var dtKh = _accounts.GetCustomer(maKH);
            if (dtKh.Rows.Count == 0) return NotFound();
            ViewBag.KhachHang = dtKh.Rows[0];

            ViewBag.SavedPassengers = _accounts.GetSavedPassengers(maKH);

            ViewBag.MyRequests = _accounts.GetTicketRequests(maKH);

            ViewBag.MyEditRequests = _accounts.GetInfoEditRequests(maKH);

            ViewBag.MyIncidents = _accounts.GetIncidents(maKH);

            ViewBag.PriceAlerts = _accounts.GetPriceAlerts(maKH);

            ViewBag.PointHistory = _accounts.GetPointHistory(maKH);

            ViewBag.SanBays = _accounts.GetAirports();
            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/TaiKhoan/UpdateProfile")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(string tenKH, string? diaChi, string? cccd, string? hoChieu, DateTime? hanHoChieu, string? quocTich)
        {
            string maKH = User.GetUserId()!;
            _accounts.UpdateProfile(maKH, tenKH, diaChi, cccd, hoChieu, hanHoChieu, quocTich);

            await _audit.LogAsync("KH", maKH, tenKH.Trim(), "UPDATE_PROFILE", "KhachHang", maKH, null, new { tenKH, diaChi }, ClientIp());
            TempData["Success"] = "Đã cập nhật hồ sơ cá nhân thành công!";
            return RedirectToAction("Index", new { tab = "hoso" });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/TaiKhoan/AddSavedPassenger")]
        [ValidateAntiForgeryToken]
        public IActionResult AddSavedPassenger(string gioiTinh, string tenHanhKhach, string loaiHanhKhach, DateTime ngaySinh, string loaiGiayTo, string soGiayTo, DateTime? hanHoChieu, string? quocTich)
        {
            _accounts.AddSavedPassenger(User.GetUserId()!, gioiTinh, tenHanhKhach, loaiHanhKhach, ngaySinh, loaiGiayTo, soGiayTo, hanHoChieu, quocTich);
            TempData["Success"] = "Đã lưu hành khách thường đi!";
            return RedirectToAction("Index", new { tab = "hanhkhach" });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/TaiKhoan/DeleteSavedPassenger")]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteSavedPassenger(int id)
        {
            _accounts.DeleteSavedPassenger(User.GetUserId()!, id);
            TempData["Success"] = "Đã xóa hành khách lưu sẵn.";
            return RedirectToAction("Index", new { tab = "hanhkhach" });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/TaiKhoan/HanhKhachLuuSanJson")]
        public IActionResult SavedPassengersJson()
        {
            var dt = _accounts.GetSavedPassengersByName(User.GetUserId()!);
            var list = dt.AsEnumerable().Select(r => new
            {
                gioiTinh = r["GioiTinh"].ToString(),
                tenHanhKhach = r["TenHanhKhach"].ToString(),
                loaiHanhKhach = r["LoaiHanhKhach"].ToString(),
                ngaySinh = Convert.ToDateTime(r["NgaySinh"]).ToString("yyyy-MM-dd"),
                loaiGiayTo = r["LoaiGiayTo"].ToString(),
                soGiayTo = r["SoGiayTo"].ToString(),
                hanHoChieu = r["HanHoChieu"] == DBNull.Value ? "" : Convert.ToDateTime(r["HanHoChieu"]).ToString("yyyy-MM-dd"),
                quocTich = r["QuocTich"].ToString()
            }).ToList();
            return Json(list);
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/TaiKhoan/AddPriceAlert")]
        [ValidateAntiForgeryToken]
        public IActionResult AddPriceAlert(string maSanBayDi, string maSanBayDen, DateTime ngayBay, decimal giaMucTieu)
        {
            if (maSanBayDi == maSanBayDen)
            {
                TempData["Error"] = "Sân bay đi và đến phải khác nhau.";
                return RedirectToAction("Index", new { tab = "giare" });
            }
            _accounts.AddPriceAlert(User.GetUserId()!, maSanBayDi, maSanBayDen, ngayBay, giaMucTieu);
            TempData["Success"] = $"Đã bật cảnh báo giá tuyến {maSanBayDi} → {maSanBayDen} ngày {ngayBay:dd/MM/yyyy} khi giá ≤ {giaMucTieu:N0}đ!";
            return RedirectToAction("Index", new { tab = "giare" });
        }

        // Xuất file lịch .ics (Thêm vào Google Calendar / Outlook / Apple Calendar)
        [Authorize]
        [HttpGet("/TaiKhoan/ExportIcs")]
        public async Task<IActionResult> ExportIcs(string maDatCho)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            var dt = _accounts.GetCalendarLegs(maDatCho);
            if (dt.Rows.Count == 0) return NotFound();

            var sb = new StringBuilder();
            sb.AppendLine("BEGIN:VCALENDAR");
            sb.AppendLine("VERSION:2.0");
            sb.AppendLine("PRODID:-//SkyVN Air//Flight Itinerary//VI");
            foreach (DataRow r in dt.Rows)
            {
                DateTime startUtc = Convert.ToDateTime(r["NgayGioBay"]).AddHours(-7);
                DateTime endUtc = Convert.ToDateTime(r["NgayGioDenDK"]).AddHours(-7);
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine($"UID:{maDatCho}-{r["MaChuyenBay"]}@skyvn.vn");
                sb.AppendLine($"DTSTAMP:{DateTime.UtcNow:yyyyMMddTHHmmssZ}");
                sb.AppendLine($"DTSTART:{startUtc:yyyyMMddTHHmmssZ}");
                sb.AppendLine($"DTEND:{endUtc:yyyyMMddTHHmmssZ}");
                sb.AppendLine($"SUMMARY:Chuyến bay {r["MaChuyenBay"]}: {r["ThanhPhoDi"]} ({r["MaSanBayDi"]}) -> {r["ThanhPhoDen"]} ({r["MaSanBayDen"]})");
                sb.AppendLine($"DESCRIPTION:Mã đặt chỗ PNR: {maDatCho} - SkyVN Air. Vui lòng có mặt tại sân bay trước giờ bay 90 phút.");
                sb.AppendLine($"LOCATION:{r["MaSanBayDi"]}");
                sb.AppendLine("END:VEVENT");
            }
            sb.AppendLine("END:VCALENDAR");
            return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/calendar", $"SkyVN_{maDatCho}.ics");
        }

        // Trang Điều khoản & Chính sách tĩnh
        [HttpGet("/ChinhSach/{slug?}")]
        public IActionResult ChinhSach(string slug = "DieuKienVanChuyen")
        {
            ViewBag.Slug = slug;
            return View();
        }
    }
}
