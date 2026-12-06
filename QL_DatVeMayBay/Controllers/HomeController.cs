using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;
using System.Diagnostics;

namespace QL_DatVeMayBay.Controllers
{
    public class HomeController : Controller
    {
        private readonly string? _connStr;
        private readonly ILogger<HomeController> _logger;
        private readonly INotificationService _notification;
        private readonly IAuditService _audit;
        private readonly IPricingService _pricing;

        public HomeController(
            IConfiguration config,
            ILogger<HomeController> logger,
            INotificationService notification,
            IAuditService audit,
            IPricingService pricing)
        {
            _connStr = config.GetConnectionString("DefaultConnection");
            _logger = logger;
            _notification = notification;
            _audit = audit;
            _pricing = pricing;
        }

        public async Task<IActionResult> Index(
            string? maSanBayDi,
            string? maSanBayDen,
            DateTime? ngayDi,
            DateTime? ngayVe,
            string loaiHanhTrinh = "MOT_CHIEU",
            string cheDoBay = "ALL",
            string? maHang = null,
            string? khungGio = null,
            string sortBy = "GIO_ASC",
            int nguoiLon = 1,
            int treEm = 0,
            int emBe = 0,
            string? maKM = null, string? hangGhe = null)
        {
            if (loaiHanhTrinh != "KHU_HOI") loaiHanhTrinh = "MOT_CHIEU";

            nguoiLon = Math.Clamp(nguoiLon, 1, 9);
            treEm = Math.Clamp(treEm, 0, Math.Max(0, 9 - nguoiLon));
            emBe = Math.Clamp(emBe, 0, Math.Min(nguoiLon, Math.Max(0, 9 - nguoiLon - treEm)));
            int soGheCanDat = nguoiLon + treEm;
            int tongHanhKhach = nguoiLon + treEm + emBe;

            DateTime defaultDepart = ngayDi?.Date ?? DateTime.Today.AddDays(3);
            DateTime defaultReturn = ngayVe?.Date ?? defaultDepart.AddDays(3);
            if (loaiHanhTrinh == "KHU_HOI" && defaultReturn < defaultDepart)
            {
                ViewBag.SearchWarning = "Ngày về không được trước ngày đi — hệ thống đã tự điều chỉnh về cùng ngày đi.";
                defaultReturn = defaultDepart;
            }

            using var conn = CreateCatalogConnection();
            if (conn is null)
                return CatalogUnavailable();
            await conn.OpenAsync();

            var sanBays = new List<Dictionary<string, object>>();
            using (var cmdSB = new SqlCommand(
                "SELECT MaSanBay, TenSanBay, ThanhPho, QuocGia, KhuVuc, HinhAnhUrl, MoTaDiemDen " +
                "FROM SanBay WHERE TrangThai = 1 AND QuocGia = N'Việt Nam' " +
                "ORDER BY ThanhPho", conn))
            using (var rd = await cmdSB.ExecuteReaderAsync())
            {
                while (await rd.ReadAsync())
                {
                    sanBays.Add(new Dictionary<string, object>
                    {
                        ["MaSanBay"] = rd.GetString(0),
                        ["TenSanBay"] = rd.GetString(1),
                        ["ThanhPho"] = rd.GetString(2),
                        ["QuocGia"] = rd.GetString(3),
                        ["KhuVuc"] = rd.GetString(4),
                        ["HinhAnhUrl"] = rd.IsDBNull(5) ? $"/images/destinations/{rd.GetString(0)}.jpg" : rd.GetString(5),
                        ["MoTaDiemDen"] = rd.IsDBNull(6) ? "" : rd.GetString(6)
                    });
                }
            }

            var hangs = new List<Dictionary<string, object>>();
            using (var cmdH = new SqlCommand("SELECT MaHang, TenHang, Logo FROM HangHangKhong WHERE TrangThai = 1 ORDER BY MaHang", conn))
            using (var rd = await cmdH.ExecuteReaderAsync())
            {
                while (await rd.ReadAsync())
                {
                    hangs.Add(new Dictionary<string, object>
                    {
                        ["MaHang"] = rd.GetString(0),
                        ["TenHang"] = rd.GetString(1),
                        ["Logo"] = rd.IsDBNull(2) ? "" : rd.GetString(2)
                    });
                }
            }

            var hangGhes = new List<Dictionary<string, object>>();
            using (var cmdHG = new SqlCommand("SELECT MaHangGhe, TenHangGhe, HeSoGia, MoTa FROM HangGhe ORDER BY HeSoGia ASC", conn))
            using (var rd = await cmdHG.ExecuteReaderAsync())
            {
                while (await rd.ReadAsync())
                {
                    hangGhes.Add(new Dictionary<string, object>
                    {
                        ["MaHangGhe"] = rd.GetString(0),
                        ["TenHangGhe"] = rd.GetString(1),
                        ["HeSoGia"] = rd.GetDecimal(2),
                        ["MoTa"] = rd.IsDBNull(3) ? "" : rd.GetString(3)
                    });
                }
            }

            string di = string.IsNullOrWhiteSpace(maSanBayDi) ? "SGN" : maSanBayDi.Trim().ToUpperInvariant();
            string den = string.IsNullOrWhiteSpace(maSanBayDen) ? "HAN" : maSanBayDen.Trim().ToUpperInvariant();

            bool trungSanBay = di == den;
            if (trungSanBay)
            {
                ViewBag.SearchWarning = "Sân bay đi và sân bay đến không được trùng nhau.";
            }

            bool coThamSoLoc = !string.IsNullOrEmpty(maSanBayDi) || !string.IsNullOrEmpty(maSanBayDen) || ngayDi.HasValue || cheDoBay != "ALL" || !string.IsNullOrEmpty(maHang) || !string.IsNullOrEmpty(khungGio);
            bool daLoc = coThamSoLoc && !trungSanBay;

            ViewBag.SanBays = sanBays;
            ViewBag.Hangs = hangs;
            ViewBag.HangGhes = hangGhes;
            hangGhe = ValidFareClass(hangGhe);
            ViewBag.FareFilter = hangGhe ?? "";
            ViewBag.DaLoc = daLoc;
            ViewBag.LoaiHanhTrinh = loaiHanhTrinh;
            ViewBag.CheDoBay = cheDoBay;
            ViewBag.MaHang = maHang ?? "";
            ViewBag.KhungGio = khungGio ?? "";
            ViewBag.SortBy = sortBy;
            ViewBag.NguoiLon = nguoiLon;
            ViewBag.TreEm = treEm;
            ViewBag.EmBe = emBe;
            ViewBag.SoGheCanDat = soGheCanDat;
            ViewBag.TongHanhKhach = tongHanhKhach;
            ViewBag.MaSanBayDi = di;
            ViewBag.MaSanBayDen = den;
            ViewBag.MaKM = maKM?.Trim().ToUpperInvariant() ?? "";
            ViewBag.NgayDi = defaultDepart.ToString("yyyy-MM-dd");
            ViewBag.NgayVe = defaultReturn.ToString("yyyy-MM-dd");
            ViewBag.OriginInfo = sanBays.FirstOrDefault(x => x["MaSanBay"].ToString() == di);
            ViewBag.DestinationInfo = sanBays.FirstOrDefault(x => x["MaSanBay"].ToString() == den);

            if (daLoc)
            {
                var directOut = await FlightSearchQueries.QueryDirectFlightsAsync(conn, di, den, defaultDepart, cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                var transitOut = cheDoBay != "THANG"
                    ? await FlightSearchQueries.QueryTransitFlightsAsync(conn, di, den, defaultDepart, soGheCanDat, maHang, khungGio, sortBy, hangGhe)
                    : new List<Dictionary<string, object>>();

                var directFares = directOut.AsEnumerable();
                var connectingFares = transitOut.AsEnumerable();
                ViewBag.LichChuyenBay = directOut;
                ViewBag.ChuyenQuaCanhDi = transitOut;
                if (directOut.Count + transitOut.Count == 0)
                    ViewBag.NearbyDeparture = await FlightSearchQueries.FindNearbyDaysAsync(conn, di, den, defaultDepart, DateTime.Today,
                        cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);

                if (loaiHanhTrinh == "KHU_HOI")
                {
                    var directReturn = await FlightSearchQueries.QueryDirectFlightsAsync(conn, den, di, defaultReturn, cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                    var transitReturn = cheDoBay != "THANG"
                        ? await FlightSearchQueries.QueryTransitFlightsAsync(conn, den, di, defaultReturn, soGheCanDat, maHang, khungGio, sortBy, hangGhe)
                        : new List<Dictionary<string, object>>();
                    directFares = directFares.Concat(directReturn);
                    connectingFares = connectingFares.Concat(transitReturn);
                    ViewBag.LichChuyenBayVe = directReturn;
                    ViewBag.ChuyenQuaCanhVe = transitReturn;
                    if (directReturn.Count + transitReturn.Count == 0)
                        ViewBag.NearbyReturn = await FlightSearchQueries.FindNearbyDaysAsync(conn, den, di, defaultReturn, defaultDepart,
                            cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                }
                await _pricing.PopulateSearchFaresAsync(directFares, connectingFares);
            }
            else
            {
                ViewBag.LichChuyenBay = await FlightSearchQueries.QueryFeaturedFlightsAsync(conn);
                ViewBag.ChuyenQuaCanhDi = new List<Dictionary<string, object>>();
            }

            return View();
        }

        private static string? ValidFareClass(string? value) =>
            value is "ECO" or "BUS" or "FIR" ? value : null;

        [HttpGet]
        public async Task<IActionResult> GiaTheoThang(string di = "SGN", string den = "HAN", int? thang = null,
            int? nam = null, int soNguoi = 1, string? hangGhe = null, string? maHang = null,
            string cheDoBay = "ALL", string? khungGio = null)
        {
            if (!ModelState.IsValid || thang is < 1 or > 12 || nam is < 1753 or > 9998 ||
                di.Length > 10 || den.Length > 10 || di == den)
                return BadRequest();
            var target = new DateTime(nam ?? DateTime.Today.Year, thang ?? DateTime.Today.Month, 1);
            var until = target.AddMonths(1);
            string fare = ValidFareClass(hangGhe) ?? "ECO";
            di = di.Trim().ToUpperInvariant();
            den = den.Trim().ToUpperInvariant();
            using var conn = CreateCatalogConnection();
            if (conn is null)
                return CatalogUnavailable(asJson: true);
            await conn.OpenAsync();

            var options = await FlightSearchQueries.GetCalendarFaresAsync(conn, di, den, target, until, fare, soNguoi, maHang, cheDoBay);

            var byDate = options.Where(f => khungGio switch
            {
                "SANG" => f.Hour < 12, "CHIEU" => f.Hour is >= 12 and < 18, "TOI" => f.Hour >= 18, _ => true
            }).GroupBy(f => f.Date).ToDictionary(g => g.Key, g => (Count: g.Count(), Price: g.Min(f => f.Price)));
            var best = byDate.Count == 0 ? 0 : byDate.Values.Min(f => f.Price);
            var days = Enumerable.Range(1, DateTime.DaysInMonth(target.Year, target.Month)).Select(day =>
            {
                var date = new DateTime(target.Year, target.Month, day);
                var value = byDate.GetValueOrDefault(date);
                return new { ngay = date.ToString("yyyy-MM-dd"), ngayTrongThang = day, soChuyenBay = value.Count,
                    giaThapNhat = value.Count == 0 ? (decimal?)null : value.Price,
                    giaRutGon = value.Count == 0 ? null : VietnameseCurrencyHelper.FormatShortPrice(value.Price),
                    laNgayReNhat = value.Count > 0 && value.Price == best };
            });
            return Json(new { thang = target.Month, nam = target.Year,
                tenThang = $"Tháng {target.Month:00}/{target.Year} · {fare}", di, den, days });
        }

        public override void OnActionExecuted(ActionExecutedContext context)
        {
            base.OnActionExecuted(context);
            if (context.Exception is not SqlException error ||
                context.ActionDescriptor is not ControllerActionDescriptor
                    { ActionName: nameof(Index) or nameof(GiaTheoThang) } action)
                return;

            _logger.LogError(error, "Không tải được danh mục chuyến bay trong {Action} (SQL {Number}).",
                action.ActionName, error.Number);
            var detail = error.Number switch
            {
                4060 or 911 => "Không mở được cơ sở dữ liệu đích. Hãy kiểm tra tên CSDL và quyền truy cập.",
                201 or 207 or 208 or 2812 or 8144 => "Cơ sở dữ liệu thiếu bảng, cột hoặc thủ tục cần thiết. Hãy chạy lại script hợp nhất Database/QL_DatVeMayBay.sql (hoặc áp dụng đủ migration đến V4_010).",
                _ => "Hãy kiểm tra máy chủ SQL Server, tài khoản kết nối và cấu hình DefaultConnection."
            };
            context.Result = CatalogUnavailable(action.ActionName == nameof(GiaTheoThang), detail);
            context.ExceptionHandled = true;
        }

        private SqlConnection? CreateCatalogConnection()
        {
            if (string.IsNullOrWhiteSpace(_connStr))
                return null;

            try
            {
                return new SqlConnection(_connStr);
            }
            catch (ArgumentException)
            {
                _logger.LogError("Chuỗi kết nối DefaultConnection không đúng định dạng.");
                return null;
            }
        }

        private IActionResult CatalogUnavailable(bool asJson = false, string? detail = null)
        {
            const string message = "Tạm thời chưa tải được dữ liệu chuyến bay. Vui lòng thử lại sau.";
            Response.Headers.CacheControl = "no-store";
            if (asJson)
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message });

            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View("CatalogUnavailable", detail ?? "Hãy cấu hình ConnectionStrings:DefaultConnection theo hướng dẫn trong README.");
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            var feature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
            string traceId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            if (feature?.Error != null)
            {
                _logger.LogError(feature.Error, "Lỗi không xử lý tại {Path} (Mã tham chiếu: {TraceId})", feature.Path, traceId);
            }
            return View(new ErrorViewModel { RequestId = traceId });
        }

        public IActionResult AccessDenied(string? returnUrl = null)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            bool isNV = User.IsStaff();
            bool isKH = User.IsCustomer();
            string target = returnUrl ?? "";
            bool isTargetAdmin = target.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase);

            string variant;
            if (isNV && !isTargetAdmin)
                variant = "STAFF_IN_CUSTOMER_AREA";
            else if (isKH && isTargetAdmin)
                variant = "CUSTOMER_IN_STAFF_AREA";
            else if (isNV && isTargetAdmin)
                variant = "STAFF_WRONG_ROLE";
            else
                variant = "CUSTOMER_OWNERSHIP";

            ViewBag.Variant = variant;
            ViewBag.TargetUrl = target;
            ViewBag.CurrentRoleName = isNV ? User.GetRoleName() : "Hành khách";
            ViewBag.RequiredRoles = LoginReasonCatalog.ResolveRequiredRolesForPath(target);
            ViewBag.CanSellAtCounter = User.HasStaffRole(3);
            return View();
        }

        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestRoleAccess(string targetUrl, string? note)
        {
            string maNV = User.GetUserId()!;
            string tenNV = User.GetDisplayName();
            string roleName = User.GetRoleName();
            string safeTarget = string.IsNullOrWhiteSpace(targetUrl) ? "(không rõ trang)" : targetUrl;
            string reason = string.IsNullOrWhiteSpace(note) ? "Cần bổ sung quyền để hỗ trợ xử lý công việc." : note.Trim();

            await _notification.GuiChoVaiTroAsync(
                1,
                "YEU_CAU_CAP_QUYEN",
                $"Yêu cầu cấp quyền từ {tenNV} ({roleName})",
                $"Nhân viên {tenNV} ({maNV} – {roleName}) đề nghị cấp quyền truy cập mục {safeTarget}. Lý do: {reason}",
                "/Admin/NhanSu",
                maNV,
                "Cảnh báo");

            await _audit.LogAsync("NV", maNV, tenNV, "REQUEST_ROLE_ACCESS", "NhanVien", maNV, null,
                new { CurrentRole = roleName, TargetUrl = safeTarget, Note = reason },
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            TempData["Success"] = "Đã gửi đề nghị cấp quyền tới Ban Giám Đốc. Bạn sẽ nhận được thông báo ngay khi Quản trị xem xét.";
            return Redirect("/Admin/ViecCuaToi");
        }

        public IActionResult StatusCodeError(int code)
        {
            if (code == 403) return View("AccessDenied");
            ViewBag.StatusCode = code;
            return View("NotFoundPage");
        }

        public IActionResult Privacy() => View();

    }
}
