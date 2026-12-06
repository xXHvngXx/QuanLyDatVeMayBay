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

            ViewBag.DomesticTax = await _pricing.GetTaxFeeAsync(false, "Người lớn");
            ViewBag.InternationalTax = await _pricing.GetTaxFeeAsync(true, "Người lớn");
            ViewBag.DomesticChildTax = await _pricing.GetTaxFeeAsync(false, "Trẻ em");
            ViewBag.InternationalChildTax = await _pricing.GetTaxFeeAsync(true, "Trẻ em");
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
                var directOut = await QueryDirectFlightsAsync(conn, di, den, defaultDepart, cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                var transitOut = cheDoBay != "THANG"
                    ? await QueryTransitFlightsAsync(conn, di, den, defaultDepart, soGheCanDat, maHang, khungGio, sortBy, hangGhe)
                    : new List<Dictionary<string, object>>();

                ViewBag.LichChuyenBay = directOut;
                ViewBag.ChuyenQuaCanhDi = transitOut;
                if (directOut.Count + transitOut.Count == 0)
                    ViewBag.NearbyDeparture = await FindNearbyDaysAsync(conn, di, den, defaultDepart, DateTime.Today,
                        cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);

                if (loaiHanhTrinh == "KHU_HOI")
                {
                    var directReturn = await QueryDirectFlightsAsync(conn, den, di, defaultReturn, cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                    var transitReturn = cheDoBay != "THANG"
                        ? await QueryTransitFlightsAsync(conn, den, di, defaultReturn, soGheCanDat, maHang, khungGio, sortBy, hangGhe)
                        : new List<Dictionary<string, object>>();
                    ViewBag.LichChuyenBayVe = directReturn;
                    ViewBag.ChuyenQuaCanhVe = transitReturn;
                    if (directReturn.Count + transitReturn.Count == 0)
                        ViewBag.NearbyReturn = await FindNearbyDaysAsync(conn, den, di, defaultReturn, defaultDepart,
                            cheDoBay, maHang, khungGio, sortBy, soGheCanDat, hangGhe);
                }
            }
            else
            {
                ViewBag.LichChuyenBay = await QueryFeaturedFlightsAsync(conn);
                ViewBag.ChuyenQuaCanhDi = new List<Dictionary<string, object>>();
            }

            return View();
        }

        private static string? ValidFareClass(string? value) =>
            value is "ECO" or "BUS" or "FIR" ? value : null;

        private async Task<List<string>> FindNearbyDaysAsync(SqlConnection conn, string di, string den, DateTime date,
            DateTime earliest, string mode, string? airline, string? time, string sort, int seats, string? fare)
        {
            var days = new List<string>();
            foreach (int offset in new[] { -1, 1, -2, 2, -3, 3 })
            {
                var near = date.AddDays(offset);
                if (near < earliest || near < DateTime.Today) continue;
                var direct = await QueryDirectFlightsAsync(conn, di, den, near, mode, airline, time, sort, seats, fare);
                if (direct.Count != 0 || (mode != "THANG" &&
                    (await QueryTransitFlightsAsync(conn, di, den, near, seats, airline, time, sort, fare)).Count != 0))
                    days.Add(near.ToString("yyyy-MM-dd"));
            }
            return days;
        }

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

            using var direct = new SqlCommand("""
                SELECT CAST(v.NgayGioBay AS date) AS NgayLich, dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, @Fare) AS GiaLich,
                       DATEPART(HOUR, v.NgayGioBay) AS Gio
                FROM dbo.vw_DanhSachChuyenBayChiTiet v
                WHERE v.MaSanBayDi = @Di AND v.MaSanBayDen = @Den
                  AND v.NgayGioBay >= @From AND v.NgayGioBay < @Until
                  AND v.NgayGioBay > DATEADD(MINUTE, ISNULL(v.DongBanTruocPhut,60), GETDATE())
                  AND v.TrangThaiChuyenBay = N'Đang mở bán'
                  AND dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, @Fare) >= @Seats
                  AND (@Airline IS NULL OR v.MaHang = @Airline)
                  AND (@Mode = 'ALL' OR (@Mode = 'THANG' AND v.LaChuyenQuaCanh=0)
                       OR (@Mode = 'QUA_CANH' AND v.LaChuyenQuaCanh=1));
                """, conn);
            direct.Parameters.AddWithValue("@Di", di);
            direct.Parameters.AddWithValue("@Den", den);
            direct.Parameters.AddWithValue("@From", target);
            direct.Parameters.AddWithValue("@Until", until);
            direct.Parameters.AddWithValue("@Fare", fare);
            direct.Parameters.AddWithValue("@Seats", Math.Clamp(soNguoi, 1, 9));
            direct.Parameters.Add("@Airline", SqlDbType.VarChar, 10).Value = string.IsNullOrEmpty(maHang) ? DBNull.Value : maHang;
            direct.Parameters.AddWithValue("@Mode", cheDoBay);

            var options = (await ReadDictListAsync(direct)).Select(r => (Date: Convert.ToDateTime(r["NgayLich"]),
                Price: Convert.ToDecimal(r["GiaLich"]), Hour: Convert.ToInt32(r["Gio"]))).ToList();

            if (cheDoBay != "THANG")
            {
                using var transit = new SqlCommand("sp_TimChuyenQuaCanh", conn) { CommandType = CommandType.StoredProcedure };
                transit.Parameters.AddWithValue("@MaSanBayDi", di);
                transit.Parameters.AddWithValue("@MaSanBayDen", den);
                transit.Parameters.AddWithValue("@NgayBay", target);
                transit.Parameters.AddWithValue("@NgayDen", until.AddDays(-1));
                transit.Parameters.AddWithValue("@SoHanhKhach", Math.Clamp(soNguoi, 1, 9));
                transit.Parameters.AddWithValue("@MaHangGhe", fare);
                transit.Parameters.Add("@MaHang", SqlDbType.VarChar, 10).Value = string.IsNullOrEmpty(maHang) ? DBNull.Value : maHang;
                options.AddRange((await ReadDictListAsync(transit)).Select(r => (Date: Convert.ToDateTime(r["NgayLich"]).Date,
                    Price: Convert.ToDecimal(r["GiaLich"]), Hour: Convert.ToDateTime(r["NgayLich"]).Hour)));
            }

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

        private async Task<List<Dictionary<string, object>>> QueryFeaturedFlightsAsync(SqlConnection conn)
        {
            const string sql = @"
                SELECT TOP 12 v.MaChuyenBay, v.TenHangHangKhong, v.SoGheTrong,
                       v.MaSanBayDi, v.ThanhPhoDi, v.MaSanBayDen, v.ThanhPhoDen,
                       v.HinhAnhDiemDen, v.MoTaDiemDen, v.NgayGioBay,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'ECO') AS GiaECO
                FROM vw_DanhSachChuyenBayChiTiet v
                WHERE v.TrangThaiChuyenBay = N'Đang mở bán'
                  AND v.SoGheTrong > 0
                  AND v.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                ORDER BY CASE WHEN v.MaSanBayDen IN ('DLI', 'PQC', 'DAD', 'HAN', 'CXR') THEN 0 ELSE 1 END,
                         CASE WHEN v.NgayGioBay >= DATEADD(DAY, 1, GETDATE()) THEN 0 ELSE 1 END,
                         v.GiaVeCoBan ASC, v.NgayGioBay ASC;";
            using var cmd = new SqlCommand(sql, conn);
            return await ReadDictListAsync(cmd);
        }

        private async Task<List<Dictionary<string, object>>> QueryDirectFlightsAsync(
            SqlConnection conn, string di, string den, DateTime ngay, string cheDoBay, string? maHang, string? khungGio, string sortBy, int soGheCan, string? hangGhe)
        {
            string orderClause = sortBy switch
            {
                "GIA_ASC" => "v.GiaVeCoBan ASC, v.NgayGioBay ASC",
                "THOI_GIAN_ASC" => "v.ThoiGianBay ASC, v.GiaVeCoBan ASC",
                _ => "v.NgayGioBay ASC, v.GiaVeCoBan ASC"
            };

            string sql = $@"
                SELECT v.*,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'ECO') AS GiaECO,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'BUS') AS GiaBUS,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'FIR') AS GiaFIR,
                       dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, 'ECO') AS GheECO,
                       dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, 'BUS') AS GheBUS
                FROM vw_DanhSachChuyenBayChiTiet v
                WHERE v.TrangThaiChuyenBay = N'Đang mở bán'
                  AND v.SoGheTrong >= @SoGheCan
                  AND (@MaHangGhe IS NULL OR dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, @MaHangGhe) >= @SoGheCan)
                  AND v.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                  AND v.MaSanBayDi = @Di
                  AND v.MaSanBayDen = @Den
                  AND CAST(v.NgayGioBay AS date) = @Ngay
                  AND (@MaHang IS NULL OR @MaHang = '' OR v.MaHang = @MaHang)
                  AND (@CheDo = 'ALL' OR (@CheDo = 'THANG' AND v.LaChuyenQuaCanh = 0) OR (@CheDo = 'QUA_CANH' AND v.LaChuyenQuaCanh = 1))
                  AND (
                      @KhungGio IS NULL OR @KhungGio = ''
                      OR (@KhungGio = 'SANG'  AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 0 AND 11)
                      OR (@KhungGio = 'CHIEU' AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 12 AND 17)
                      OR (@KhungGio = 'TOI'   AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 18 AND 23)
                  )
                ORDER BY {orderClause};";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Di", di);
            cmd.Parameters.AddWithValue("@Den", den);
            cmd.Parameters.AddWithValue("@Ngay", ngay.Date);
            cmd.Parameters.AddWithValue("@SoGheCan", Math.Max(1, soGheCan));
            cmd.Parameters.Add("@MaHangGhe", SqlDbType.VarChar, 10).Value = (object?)hangGhe ?? DBNull.Value;
            cmd.Parameters.AddWithValue("@MaHang", string.IsNullOrWhiteSpace(maHang) ? DBNull.Value : maHang.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@CheDo", cheDoBay);
            cmd.Parameters.AddWithValue("@KhungGio", string.IsNullOrWhiteSpace(khungGio) ? DBNull.Value : khungGio.Trim().ToUpperInvariant());
            return await ReadDictListAsync(cmd);
        }

        private async Task<List<Dictionary<string, object>>> QueryTransitFlightsAsync(
            SqlConnection conn, string di, string den, DateTime ngay, int soGheCan, string? maHang, string? khungGio, string sortBy, string? hangGhe)
        {
            using var cmd = new SqlCommand("sp_TimChuyenQuaCanh", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@MaSanBayDi", di);
            cmd.Parameters.AddWithValue("@MaSanBayDen", den);
            cmd.Parameters.AddWithValue("@NgayBay", ngay.Date);
            cmd.Parameters.AddWithValue("@SoHanhKhach", Math.Max(1, soGheCan));
            cmd.Parameters.Add("@MaHangGhe", SqlDbType.VarChar, 10).Value = (object?)hangGhe ?? DBNull.Value;
            cmd.Parameters.AddWithValue("@MaHang", string.IsNullOrWhiteSpace(maHang) ? DBNull.Value : maHang.Trim().ToUpperInvariant());

            var rows = await ReadDictListAsync(cmd);
            if (rows.Count > 0)
            {
                var flightCodes = rows.SelectMany(r => new[] { r["Chuyen1_Ma"].ToString(), r["Chuyen2_Ma"].ToString() }).Distinct();
                using var fareCommand = new SqlCommand("""
                    SELECT c.MaChuyenBay, c.GiaVeCoBan,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'ECO') GiaECO,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'BUS') GiaBUS,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'FIR') GiaFIR,
                        dbo.fn_DemSoGheTrongTheoHang(c.MaChuyenBay, 'ECO') GheECO,
                        dbo.fn_DemSoGheTrongTheoHang(c.MaChuyenBay, 'BUS') GheBUS,
                        CASE WHEN d.QuocGia <> N'Việt Nam' OR a.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS QuocTe
                    FROM OPENJSON(@Flights) ids JOIN dbo.ChuyenBay c ON c.MaChuyenBay = ids.value
                    JOIN dbo.TuyenBay t ON t.MaTuyenBay = c.MaTuyenBay
                    JOIN dbo.SanBay d ON d.MaSanBay = t.MaSanBayDi
                    JOIN dbo.SanBay a ON a.MaSanBay = t.MaSanBayDen;
                    """, conn);
                fareCommand.Parameters.Add("@Flights", SqlDbType.NVarChar, -1).Value = System.Text.Json.JsonSerializer.Serialize(flightCodes);
                var fares = (await ReadDictListAsync(fareCommand)).ToDictionary(r => r["MaChuyenBay"].ToString()!);
                rows = rows.Where(r => fares.ContainsKey(r["Chuyen1_Ma"].ToString()!) && fares.ContainsKey(r["Chuyen2_Ma"].ToString()!)).ToList();
                foreach (var row in rows)
                {
                    var first = fares[row["Chuyen1_Ma"].ToString()!];
                    var second = fares[row["Chuyen2_Ma"].ToString()!];
                    foreach (string tier in new[] { "ECO", "BUS", "FIR" })
                    {
                        string c = "Gia" + tier;
                        decimal one = Convert.ToDecimal(first[c]), two = Convert.ToDecimal(second[c]);
                        row[c] = one + two;
                        row["Child" + tier] = FlightPricingHelper.ChildFare(one) + FlightPricingHelper.ChildFare(two);
                    }
                    row["Infant"] = FlightPricingHelper.InfantFare(Convert.ToDecimal(first["GiaVeCoBan"]))
                        + FlightPricingHelper.InfantFare(Convert.ToDecimal(second["GiaVeCoBan"]));
                    row["IntlLegs"] = Convert.ToInt32(first["QuocTe"]) + Convert.ToInt32(second["QuocTe"]);
                    row["GheECO"] = Math.Min(Convert.ToInt32(first["GheECO"]), Convert.ToInt32(second["GheECO"]));
                    row["GheBUS"] = Math.Min(Convert.ToInt32(first["GheBUS"]), Convert.ToInt32(second["GheBUS"]));
                }
            }

            if (!string.IsNullOrWhiteSpace(khungGio))
            {
                rows = rows.Where(r =>
                {
                    int hr = Convert.ToDateTime(r["Chuyen1_GioDi"]).Hour;
                    return khungGio switch
                    {
                        "SANG" => hr <= 11,
                        "CHIEU" => hr >= 12 && hr <= 17,
                        "TOI" => hr >= 18,
                        _ => true
                    };
                }).ToList();
            }

            return sortBy switch
            {
                "GIA_ASC" => rows.OrderBy(r => Convert.ToDecimal(r["TongGiaVeCoBan"])).ToList(),
                "THOI_GIAN_ASC" => rows.OrderBy(r => Convert.ToInt32(r["TongThoiGianHanhTrinhPhut"])).ToList(),
                _ => rows.OrderBy(r => Convert.ToDateTime(r["Chuyen1_GioDi"])).ToList()
            };
        }

        private static async Task<List<Dictionary<string, object>>> ReadDictListAsync(SqlCommand cmd)
        {
            var list = new List<Dictionary<string, object>>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                var row = new Dictionary<string, object>();
                for (int i = 0; i < rd.FieldCount; i++)
                    row[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
                list.Add(row);
            }
            return list;
        }
    }
}
