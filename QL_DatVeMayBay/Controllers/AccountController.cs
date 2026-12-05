using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace QL_DatVeMayBay.Controllers
{
    public class AccountController : Controller
    {
        private readonly string _connStr;
        private readonly IAuditService _audit;
        private readonly IEmailQueueService _emailQueue;
        private readonly INotificationService _notification;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            IConfiguration config,
            IAuditService audit,
            IEmailQueueService emailQueue,
            INotificationService notification,
            ILogger<AccountController> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _audit = audit;
            _emailQueue = emailQueue;
            _notification = notification;
            _logger = logger;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        private const string DraftCookieName = "SkyVN.Draft";

        private async Task PopulateLoginContextAsync(string? returnUrl, string? postAction, string? preferType = null)
        {
            string safeReturn = LoginReasonCatalog.SanitizeReturnUrl(returnUrl, Request.Headers["Referer"].ToString(), Request.Host.Value);
            ViewBag.ReturnUrl = safeReturn;
            ViewBag.PostAction = postAction;

            string? reasonSource = !string.IsNullOrWhiteSpace(postAction) ? postAction : safeReturn;
            var reason = LoginReasonCatalog.Resolve(reasonSource);
            ViewBag.LoginReason = reason;
            ViewBag.PreferType = !string.IsNullOrWhiteSpace(preferType)
                ? preferType
                : (reason?.PreferStaff == true ? "NV" : "KH");

            // Khôi phục thông tin chuyến bay đã chọn từ returnUrl hoặc cookie SkyVN.Draft (không chứa CCCD/hộ chiếu)
            string? tripUrl = !string.IsNullOrWhiteSpace(safeReturn) && safeReturn.Contains("/Booking/Passengers", StringComparison.OrdinalIgnoreCase)
                ? safeReturn
                : Request.Cookies[DraftCookieName];

            var tripParams = LoginReasonCatalog.ExtractTripSummaryFromReturnUrl(tripUrl);
            if (tripParams != null)
            {
                try
                {
                    using var conn = new SqlConnection(_connStr);
                    await conn.OpenAsync();
                    var summary = new Dictionary<string, string>(tripParams);
                    using (var cmd = new SqlCommand(@"
                        SELECT c.MaChuyenBay, c.MaSanBayDi, c.ThanhPhoDi, c.MaSanBayDen, c.ThanhPhoDen, c.NgayGioBay, c.TenHang,
                               c.GiaVeCoBan,
                               dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, @Hang) AS GiaHang,
                               CASE WHEN d.QuocGia <> N'Việt Nam' OR a.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS QuocTe
                        FROM vw_DanhSachChuyenBayChiTiet c
                        JOIN dbo.TuyenBay t ON c.MaTuyenBay = t.MaTuyenBay
                        JOIN dbo.SanBay d ON t.MaSanBayDi = d.MaSanBay
                        JOIN dbo.SanBay a ON t.MaSanBayDen = a.MaSanBay
                        WHERE c.MaChuyenBay = @CB;", conn))
                    {
                        cmd.Parameters.AddWithValue("@CB", tripParams["MaChuyenBayDi"]);
                        cmd.Parameters.AddWithValue("@Hang", tripParams["HangGheDi"]);
                        using var rd = await cmd.ExecuteReaderAsync();
                        if (await rd.ReadAsync())
                        {
                            summary["TuyenDi"] = $"{rd["ThanhPhoDi"]} ({rd["MaSanBayDi"]}) → {rd["ThanhPhoDen"]} ({rd["MaSanBayDen"]})";
                            summary["GioDi"] = Convert.ToDateTime(rd["NgayGioBay"]).ToString("HH:mm dd/MM/yyyy");
                            summary["HangBayDi"] = rd["TenHang"].ToString() ?? "";
                            decimal giaCoBan = Convert.ToDecimal(rd["GiaVeCoBan"]);
                            decimal giaDi = Convert.ToDecimal(rd["GiaHang"]);
                            bool isIntl = Convert.ToInt32(rd["QuocTe"]) == 1;
                            int nl = int.TryParse(tripParams["NguoiLon"], out var vNl) ? vNl : 1;
                            int te = int.TryParse(tripParams["TreEm"], out var vTe) ? vTe : 0;
                            int eb = int.TryParse(tripParams["EmBe"], out var vEb) ? vEb : 0;
                            decimal adultTax = Services.FlightPricingHelper.AdultTax(isIntl);
                            decimal childTax = Services.FlightPricingHelper.ChildTax(isIntl);
                            decimal uocTinh = giaDi * nl
                                + Services.FlightPricingHelper.ChildFare(giaDi, isIntl) * te
                                + Services.FlightPricingHelper.InfantFare(giaCoBan) * eb
                                + adultTax * nl + childTax * te;
                            summary["UocTinh"] = $"{uocTinh:N0} đ";
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(tripParams["MaChuyenBayVe"]))
                    {
                        using var cmdVe = new SqlCommand("SELECT MaSanBayDi, MaSanBayDen, NgayGioBay FROM vw_DanhSachChuyenBayChiTiet WHERE MaChuyenBay = @CB;", conn);
                        cmdVe.Parameters.AddWithValue("@CB", tripParams["MaChuyenBayVe"]);
                        using var rdVe = await cmdVe.ExecuteReaderAsync();
                        if (await rdVe.ReadAsync())
                        {
                            summary["TuyenVe"] = $"{rdVe["MaSanBayDi"]} → {rdVe["MaSanBayDen"]} ({Convert.ToDateTime(rdVe["NgayGioBay"]):HH:mm dd/MM/yyyy})";
                        }
                    }
                    ViewBag.DraftSummary = summary;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Không tải được tóm tắt chuyến bay nháp trên trang đăng nhập.");
                }
            }
        }

        [HttpPost]
        public IActionResult SaveBookingDraft([FromForm] string draftUrl)
        {
            if (string.IsNullOrWhiteSpace(draftUrl) || !Url.IsLocalUrl(draftUrl) || !draftUrl.StartsWith("/Booking/Passengers", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { ok = false, message = "Dữ liệu chuyến bay nháp không hợp lệ." });

            Response.Cookies.Append(DraftCookieName, draftUrl, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            return Json(new { ok = true, loginUrl = $"/Account/Login?returnUrl={Uri.EscapeDataString(draftUrl)}" });
        }

        [HttpGet]
        public async Task<IActionResult> LogoutAndSwitch(string? preferType = "KH", string? returnUrl = null)
        {
            await HttpContext.SignOutAsync(AuthSchemes.Cookie);
            HttpContext.Session.Clear();
            string safe = LoginReasonCatalog.SanitizeReturnUrl(returnUrl, null, Request.Host.Value);
            return RedirectToAction("Login", new { preferType, returnUrl = string.IsNullOrEmpty(safe) ? null : safe });
        }

        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null, string? postAction = null, string? preferType = null)
        {
            await PopulateLoginContextAsync(returnUrl, postAction, preferType);
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string loginType, string taiKhoan, string matKhau, string? returnUrl = null, string? postAction = null)
        {
            await PopulateLoginContextAsync(returnUrl, postAction, loginType);
            string safeReturn = ViewBag.ReturnUrl as string ?? "";
            if (string.IsNullOrWhiteSpace(taiKhoan) || string.IsNullOrWhiteSpace(matKhau))
            {
                ViewBag.Error = "Vui lòng nhập đầy đủ tài khoản và mật khẩu!";
                return View();
            }

            string accountKey = taiKhoan.Trim();
            string ip = ClientIp();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            if (loginType == "NV")
            {
                const string qNV = @"
                    SELECT nv.MaNV, nv.TenNV, nv.TaiKhoan, nv.MatKhau, nv.RoleID, vt.TenRole,
                           nv.TrangThai, nv.LaTruongNhom, nv.SoLanSaiMatKhau, nv.KhoaDenLuc, nv.Email, nv.SDT
                    FROM dbo.NhanVien nv
                    JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID
                    WHERE nv.TaiKhoan = @TaiKhoan;";
                using var cmd = new SqlCommand(qNV, conn);
                cmd.Parameters.AddWithValue("@TaiKhoan", accountKey);
                using var rd = await cmd.ExecuteReaderAsync();
                if (!await rd.ReadAsync())
                {
                    await _audit.LogAsync("ANONYMOUS", accountKey, accountKey, "LOGIN_FAILED_NV", "NhanVien", accountKey, null, new { Reason = "NotFound" }, ip);
                    ViewBag.Error = "Tài khoản hoặc mật khẩu không chính xác!";
                    return View();
                }

                string maNV = rd.GetString(0);
                string tenNV = rd.GetString(1);
                string storedHash = rd.GetString(3);
                int roleId = rd.GetInt32(4);
                string tenRole = rd.GetString(5);
                bool active = rd.GetBoolean(6);
                bool isLead = rd.GetBoolean(7);
                int failCount = rd.GetInt32(8);
                DateTime? lockedUntil = rd.IsDBNull(9) ? null : rd.GetDateTime(9);
                string email = rd.IsDBNull(10) ? "" : rd.GetString(10);
                string sdt = rd.IsDBNull(11) ? "" : rd.GetString(11);
                await rd.CloseAsync();

                if (!active)
                {
                    await _audit.LogAsync("NV", maNV, tenNV, "LOGIN_BLOCKED_DISABLED", "NhanVien", maNV, null, null, ip);
                    ViewBag.Error = "Tài khoản nhân viên đã bị vô hiệu hóa. Vui lòng liên hệ Ban Giám Đốc.";
                    return View();
                }

                if (lockedUntil.HasValue && lockedUntil.Value > DateTime.Now)
                {
                    int minsLeft = Math.Max(1, (int)Math.Ceiling((lockedUntil.Value - DateTime.Now).TotalMinutes));
                    await _audit.LogAsync("NV", maNV, tenNV, "LOGIN_BLOCKED_LOCKOUT", "NhanVien", maNV, null, new { LockedUntil = lockedUntil }, ip);
                    ViewBag.Error = $"Tài khoản đang bị tạm khóa do nhập sai mật khẩu quá 5 lần. Vui lòng thử lại sau {minsLeft} phút.";
                    return View();
                }

                if (!PasswordHasherService.VerifyPassword(matKhau, storedHash))
                {
                    int nextFail = failCount + 1;
                    DateTime? lockTime = nextFail >= 5 ? DateTime.Now.AddMinutes(15) : null;
                    using var upFail = new SqlCommand(
                        "UPDATE dbo.NhanVien SET SoLanSaiMatKhau = @F, KhoaDenLuc = @L WHERE MaNV = @Id;", conn);
                    upFail.Parameters.AddWithValue("@F", nextFail >= 5 ? 0 : nextFail);
                    upFail.Parameters.AddWithValue("@L", lockTime.HasValue ? lockTime.Value : DBNull.Value);
                    upFail.Parameters.AddWithValue("@Id", maNV);
                    await upFail.ExecuteNonQueryAsync();

                    await _audit.LogAsync("NV", maNV, tenNV, "LOGIN_FAILED_NV", "NhanVien", maNV, null, new { FailCount = nextFail, Locked = lockTime.HasValue }, ip);
                    ViewBag.Error = lockTime.HasValue
                        ? "Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản bị khóa tạm 15 phút!"
                        : $"Mật khẩu không chính xác! (Còn {5 - nextFail} lần thử trước khi khóa tạm 15 phút)";
                    return View();
                }

                using (var upOk = new SqlCommand("UPDATE dbo.NhanVien SET SoLanSaiMatKhau = 0, KhoaDenLuc = NULL, LanDangNhapCuoi = GETDATE() WHERE MaNV = @Id;", conn))
                {
                    upOk.Parameters.AddWithValue("@Id", maNV);
                    await upOk.ExecuteNonQueryAsync();
                }

                var claims = new List<Claim>
                {
                    new(ClaimTypes.Name, tenNV),
                    new(SkyClaimTypes.UserType, "NV"),
                    new(SkyClaimTypes.UserId, maNV),
                    new(SkyClaimTypes.HoTen, tenNV),
                    new(SkyClaimTypes.RoleId, roleId.ToString()),
                    new(SkyClaimTypes.RoleName, tenRole),
                    new(SkyClaimTypes.LaTruongNhom, isLead ? "1" : "0"),
                    new(SkyClaimTypes.Email, email),
                    new(SkyClaimTypes.SDT, sdt)
                };

                await HttpContext.SignInAsync(AuthSchemes.Cookie, new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Cookie)));

                // Đồng bộ Session để tương thích ngược với các view cũ
                HttpContext.Session.SetString("UserType", "NV");
                HttpContext.Session.SetString("UserId", maNV);
                HttpContext.Session.SetString("UserName", $"{tenNV} ({tenRole})");
                HttpContext.Session.SetInt32("RoleID", roleId);
                HttpContext.Session.SetString("RoleName", tenRole);

                await _audit.LogAsync("NV", maNV, tenNV, "LOGIN_SUCCESS", "NhanVien", maNV, null, new { Role = tenRole }, ip);

                TempData["Success"] = $"Xin chào {tenNV} ({tenRole})! Chào mừng bạn quay lại bàn làm việc.";
                if (!string.IsNullOrWhiteSpace(safeReturn) && Url.IsLocalUrl(safeReturn) && safeReturn.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase))
                    return Redirect(safeReturn);
                return Redirect("/Admin/ViecCuaToi");
            }
            else
            {
                using var cmd = new SqlCommand("sp_DangNhapKhachHang", conn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@TaiKhoan", accountKey);
                using var rd = await cmd.ExecuteReaderAsync();
                if (!await rd.ReadAsync())
                {
                    await _audit.LogAsync("ANONYMOUS", accountKey, accountKey, "LOGIN_FAILED_KH", "KhachHang", accountKey, null, new { Reason = "NotFound" }, ip);
                    ViewBag.Error = "Email/SĐT hoặc mật khẩu không chính xác!";
                    return View();
                }

                string maKH = rd["MaKH"].ToString()!;
                string tenKH = rd["TenKH"].ToString()!;
                string storedHash = rd["MatKhau"].ToString()!;
                string email = rd["Email"]?.ToString() ?? "";
                string sdt = rd["SDT"]?.ToString() ?? "";
                string cccd = rd["CCCD"]?.ToString() ?? rd["HoChieu"]?.ToString() ?? "";
                bool isLockedPermanent = Convert.ToBoolean(rd["TrangThaiKhoa"]);
                int failCount = rd["SoLanSaiMatKhau"] != DBNull.Value ? Convert.ToInt32(rd["SoLanSaiMatKhau"]) : 0;
                DateTime? lockedUntil = rd["KhoaDenLuc"] == DBNull.Value ? null : Convert.ToDateTime(rd["KhoaDenLuc"]);
                await rd.CloseAsync();

                if (isLockedPermanent)
                {
                    await _audit.LogAsync("KH", maKH, tenKH, "LOGIN_BLOCKED_ADMIN", "KhachHang", maKH, null, null, ip);
                    ViewBag.Error = "Tài khoản của bạn hiện đang bị khóa. Vui lòng liên hệ tổng đài 1900 1008.";
                    return View();
                }

                if (lockedUntil.HasValue && lockedUntil.Value > DateTime.Now)
                {
                    int minsLeft = Math.Max(1, (int)Math.Ceiling((lockedUntil.Value - DateTime.Now).TotalMinutes));
                    await _audit.LogAsync("KH", maKH, tenKH, "LOGIN_BLOCKED_LOCKOUT", "KhachHang", maKH, null, new { LockedUntil = lockedUntil }, ip);
                    ViewBag.Error = $"Tài khoản tạm khóa do nhập sai mật khẩu 5 lần. Vui lòng thử lại sau {minsLeft} phút.";
                    return View();
                }

                if (!PasswordHasherService.VerifyPassword(matKhau, storedHash))
                {
                    int nextFail = failCount + 1;
                    DateTime? lockTime = nextFail >= 5 ? DateTime.Now.AddMinutes(15) : null;
                    using var upFail = new SqlCommand(
                        "UPDATE dbo.KhachHang SET SoLanSaiMatKhau = @F, KhoaDenLuc = @L WHERE MaKH = @Id;", conn);
                    upFail.Parameters.AddWithValue("@F", nextFail >= 5 ? 0 : nextFail);
                    upFail.Parameters.AddWithValue("@L", lockTime.HasValue ? lockTime.Value : DBNull.Value);
                    upFail.Parameters.AddWithValue("@Id", maKH);
                    await upFail.ExecuteNonQueryAsync();

                    await _audit.LogAsync("KH", maKH, tenKH, "LOGIN_FAILED_KH", "KhachHang", maKH, null, new { FailCount = nextFail, Locked = lockTime.HasValue }, ip);
                    ViewBag.Error = lockTime.HasValue
                        ? "Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản bị khóa tạm 15 phút!"
                        : $"Mật khẩu không chính xác! (Còn {5 - nextFail} lần thử trước khi khóa tạm 15 phút)";
                    return View();
                }

                using (var upOk = new SqlCommand("UPDATE dbo.KhachHang SET SoLanSaiMatKhau = 0, KhoaDenLuc = NULL, LanDangNhapCuoi = GETDATE() WHERE MaKH = @Id;", conn))
                {
                    upOk.Parameters.AddWithValue("@Id", maKH);
                    await upOk.ExecuteNonQueryAsync();
                }

                var claims = new List<Claim>
                {
                    new(ClaimTypes.Name, tenKH),
                    new(SkyClaimTypes.UserType, "KH"),
                    new(SkyClaimTypes.UserId, maKH),
                    new(SkyClaimTypes.HoTen, tenKH),
                    new(SkyClaimTypes.Email, email),
                    new(SkyClaimTypes.SDT, sdt)
                };

                await HttpContext.SignInAsync(AuthSchemes.Cookie, new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Cookie)));

                HttpContext.Session.SetString("UserType", "KH");
                HttpContext.Session.SetString("UserId", maKH);
                HttpContext.Session.SetString("MaKH", maKH);
                HttpContext.Session.SetString("UserName", tenKH);
                HttpContext.Session.SetString("UserEmail", email);
                HttpContext.Session.SetString("UserSDT", sdt);
                HttpContext.Session.SetString("UserCCCD", cccd);

                await _audit.LogAsync("KH", maKH, tenKH, "LOGIN_SUCCESS", "KhachHang", maKH, null, null, ip);

                string? draftUrl = Request.Cookies[DraftCookieName];
                if (!string.IsNullOrWhiteSpace(draftUrl))
                    Response.Cookies.Delete(DraftCookieName);

                if (!string.IsNullOrWhiteSpace(safeReturn) && Url.IsLocalUrl(safeReturn) && !safeReturn.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Success"] = "Đăng nhập thành công! Bạn có thể tiếp tục thao tác vừa chọn.";
                    return Redirect(safeReturn);
                }
                if (!string.IsNullOrWhiteSpace(draftUrl) && Url.IsLocalUrl(draftUrl))
                {
                    TempData["Success"] = "Đăng nhập thành công! Chuyến bay bạn vừa chọn đã được khôi phục.";
                    return Redirect(draftUrl);
                }
                TempData["Success"] = $"Xin chào {tenKH}! Chúc bạn có chuyến bay thuận lợi cùng SkyVN Air.";
                return RedirectToAction("Index", "Home");
            }
        }

        [HttpGet]
        public IActionResult Register() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(
            string tenKH,
            string gioiTinh,
            DateTime ngaySinh,
            string sdt,
            string email,
            string matKhau,
            string? diaChi,
            string loaiKhachHang,
            string? loaiGiayTo = null,
            string? soGiayTo = null,
            string? cccd = null,
            string? hoChieu = null,
            DateTime? hanHoChieu = null,
            string? quocTich = null)
        {
            if (string.IsNullOrWhiteSpace(tenKH) || string.IsNullOrWhiteSpace(sdt) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(matKhau) || matKhau.Length < 6)
            {
                ViewBag.Error = "Vui lòng nhập đầy đủ thông tin (mật khẩu tối thiểu 6 ký tự).";
                return View();
            }

            string docNumber = !string.IsNullOrWhiteSpace(soGiayTo)
                ? soGiayTo.Trim()
                : (!string.IsNullOrWhiteSpace(cccd) ? cccd.Trim() : (hoChieu?.Trim() ?? ""));
            string docType = !string.IsNullOrWhiteSpace(loaiGiayTo)
                ? loaiGiayTo.Trim()
                : (string.IsNullOrWhiteSpace(cccd) && !string.IsNullOrWhiteSpace(hoChieu)
                    ? "Hộ chiếu"
                    : (loaiKhachHang == "Nước ngoài" ? "Hộ chiếu" : "CCCD"));

            if (string.IsNullOrWhiteSpace(docNumber))
            {
                ViewBag.Error = "Vui lòng nhập Số CCCD, Hộ chiếu hoặc Giấy khai sinh để đăng ký tài khoản.";
                return View();
            }

            string? finalCccd = null;
            string? finalHoChieu = null;
            if (docType == "Hộ chiếu")
            {
                string pp = docNumber.ToUpperInvariant();
                if (!Regex.IsMatch(pp, @"^[A-Z0-9]{6,12}$"))
                {
                    ViewBag.Error = "Số Hộ chiếu phải gồm 6-12 ký tự chữ/số hợp lệ.";
                    return View();
                }
                finalHoChieu = pp;
            }
            else if (docType == "Giấy khai sinh")
            {
                string ks = docNumber.ToUpperInvariant();
                if (!Regex.IsMatch(ks, @"^[A-Z0-9\-/]{4,20}$"))
                {
                    ViewBag.Error = "Số Giấy khai sinh phải từ 4-20 ký tự chữ/số.";
                    return View();
                }
                finalCccd = ks;
            }
            else
            {
                if (!Regex.IsMatch(docNumber, @"^\d{12}$"))
                {
                    ViewBag.Error = "Số CCCD phải gồm đúng 12 chữ số (hoặc đổi Loại giấy tờ sang Hộ chiếu / Giấy khai sinh).";
                    return View();
                }
                finalCccd = docNumber;
            }

            try
            {
                string hashedPwd = PasswordHasherService.HashPassword(matKhau);
                DataTable dt = DatabaseHelper.ExecuteQuery(
                    "sp_DangKyKhachHang",
                    CommandType.StoredProcedure,
                    new SqlParameter("@TenKH", tenKH.Trim()),
                    new SqlParameter("@GioiTinh", gioiTinh),
                    new SqlParameter("@NgaySinh", ngaySinh.Date),
                    new SqlParameter("@SDT", sdt.Trim()),
                    new SqlParameter("@Email", email.Trim().ToLowerInvariant()),
                    new SqlParameter("@MatKhau", hashedPwd),
                    new SqlParameter("@DiaChi", string.IsNullOrWhiteSpace(diaChi) ? DBNull.Value : diaChi.Trim()),
                    new SqlParameter("@LoaiKhachHang", loaiKhachHang),
                    new SqlParameter("@CCCD", (object?)finalCccd ?? DBNull.Value),
                    new SqlParameter("@HoChieu", (object?)finalHoChieu ?? DBNull.Value),
                    new SqlParameter("@HanHoChieu", hanHoChieu.HasValue ? hanHoChieu.Value.Date : DBNull.Value),
                    new SqlParameter("@QuocTich", string.IsNullOrWhiteSpace(quocTich) ? "Việt Nam" : quocTich.Trim())
                );

                string maKH = dt.Rows[0]["MaKH"].ToString()!;
                await _audit.LogAsync("KH", maKH, tenKH.Trim(), "REGISTER", "KhachHang", maKH, null, new { Email = email.Trim().ToLowerInvariant() }, ClientIp());
                await _notification.GuiAsync("KH", maKH, "CHAO_MUNG",
                    "Chào mừng đến với SkyVN Air!",
                    "Tài khoản thành viên SkyMiles của bạn đã sẵn sàng. Tặng mã NEWFLYER giảm 5% cho chuyến bay đầu tiên!",
                    "/UuDai",
                    maKH,
                    "Thông tin",
                    guiEmail: true,
                    emailOverride: email.Trim().ToLowerInvariant());

                TempData["Success"] = $"Đăng ký thành công! Mã khách hàng của bạn là {maKH}. Vui lòng đăng nhập.";
                return RedirectToAction("Login");
            }
            catch (SqlException ex)
            {
                ViewBag.Error = ex.Message;
                return View();
            }
        }

        [HttpGet]
        public IActionResult ForgotPassword() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                ViewBag.Error = "Vui lòng nhập địa chỉ email đã đăng ký.";
                return View();
            }

            string cleanEmail = email.Trim().ToLowerInvariant();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            string? maKH = null;
            string? tenKH = null;
            using (var cmd = new SqlCommand("SELECT MaKH, TenKH FROM dbo.KhachHang WHERE LOWER(Email) = @E;", conn))
            {
                cmd.Parameters.AddWithValue("@E", cleanEmail);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    maKH = rd.GetString(0);
                    tenKH = rd.GetString(1);
                }
            }

            if (!string.IsNullOrEmpty(maKH))
            {
                string rawToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
                string tokenHash = ComputeSha256(rawToken);
                DateTime expires = DateTime.Now.AddMinutes(30);

                using (var cmdIns = new SqlCommand(@"
                    INSERT INTO dbo.TokenBaoMat (LoaiNguoiDung, MaNguoiDung, LoaiToken, TokenHash, HetHanLuc, DaSuDung)
                    VALUES ('KH', @Ma, 'RESET_PASSWORD', @Hash, @Exp, 0);", conn))
                {
                    cmdIns.Parameters.AddWithValue("@Ma", maKH);
                    cmdIns.Parameters.AddWithValue("@Hash", tokenHash);
                    cmdIns.Parameters.AddWithValue("@Exp", expires);
                    await cmdIns.ExecuteNonQueryAsync();
                }

                string resetLink = Url.Action("ResetPassword", "Account", new { token = rawToken }, Request.Scheme) ?? $"/Account/ResetPassword?token={rawToken}";
                string html = $@"
                    <p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(tenKH)}</strong>,</p>
                    <p>Bạn vừa yêu cầu đặt lại mật khẩu tài khoản SkyVN Air. Liên kết dưới đây có hiệu lực trong <strong>30 phút</strong> (chỉ dùng 1 lần):</p>
                    <p><a href='{resetLink}' style='background:#d71920;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none;font-weight:bold'>Đặt lại mật khẩu</a></p>
                    <p>Hoặc dán mã token: <code>{rawToken}</code></p>";
                await _emailQueue.EnqueueAsync(cleanEmail, "[SkyVN Air] Yêu cầu đặt lại mật khẩu (hạn 30 phút)", html);
                await _audit.LogAsync("KH", maKH, tenKH, "FORGOT_PASSWORD_REQUEST", "TokenBaoMat", maKH, null, new { Expires = expires }, ClientIp());
            }

            TempData["Success"] = "Nếu email tồn tại trong hệ thống, hướng dẫn đặt lại mật khẩu (có hiệu lực 30 phút) đã được gửi qua hàng đợi email.";
            return RedirectToAction("ForgotPassword");
        }

        [HttpGet]
        public IActionResult ResetPassword(string? token)
        {
            ViewBag.Token = token ?? "";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string token, string matKhauMoi, string xacNhanMatKhau)
        {
            ViewBag.Token = token ?? "";
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(matKhauMoi) || matKhauMoi.Length < 6)
            {
                ViewBag.Error = "Mã token không hợp lệ hoặc mật khẩu mới phải tối thiểu 6 ký tự.";
                return View();
            }
            if (matKhauMoi != xacNhanMatKhau)
            {
                ViewBag.Error = "Xác nhận mật khẩu không khớp.";
                return View();
            }

            string tokenHash = ComputeSha256(token.Trim());
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                int maToken = 0;
                string? loaiND = null;
                string? maND = null;
                using (var q = new SqlCommand(@"
                    SELECT MaToken, LoaiNguoiDung, MaNguoiDung
                    FROM dbo.TokenBaoMat WITH (UPDLOCK, HOLDLOCK)
                    WHERE TokenHash = @H AND LoaiToken = 'RESET_PASSWORD' AND DaSuDung = 0 AND HetHanLuc > GETDATE();", conn, tx))
                {
                    q.Parameters.AddWithValue("@H", tokenHash);
                    using var rd = await q.ExecuteReaderAsync();
                    if (await rd.ReadAsync())
                    {
                        maToken = rd.GetInt32(0);
                        loaiND = rd.GetString(1);
                        maND = rd.GetString(2);
                    }
                }

                if (maToken == 0 || string.IsNullOrEmpty(maND))
                {
                    tx.Rollback();
                    ViewBag.Error = "Liên kết đặt lại mật khẩu không hợp lệ, đã sử dụng hoặc đã hết hạn 30 phút.";
                    return View();
                }

                string hashed = PasswordHasherService.HashPassword(matKhauMoi);
                string upSql = loaiND == "NV"
                    ? "UPDATE dbo.NhanVien SET MatKhau = @Pwd, SoLanSaiMatKhau = 0, KhoaDenLuc = NULL WHERE MaNV = @Id;"
                    : "UPDATE dbo.KhachHang SET MatKhau = @Pwd, SoLanSaiMatKhau = 0, KhoaDenLuc = NULL WHERE MaKH = @Id;";
                using (var upUser = new SqlCommand(upSql, conn, tx))
                {
                    upUser.Parameters.AddWithValue("@Pwd", hashed);
                    upUser.Parameters.AddWithValue("@Id", maND);
                    await upUser.ExecuteNonQueryAsync();
                }

                using (var upTok = new SqlCommand("UPDATE dbo.TokenBaoMat SET DaSuDung = 1 WHERE MaToken = @Id;", conn, tx))
                {
                    upTok.Parameters.AddWithValue("@Id", maToken);
                    await upTok.ExecuteNonQueryAsync();
                }

                tx.Commit();
                await _audit.LogAsync(loaiND!, maND, maND, "PASSWORD_RESET_SUCCESS", loaiND == "NV" ? "NhanVien" : "KhachHang", maND, null, null, ClientIp());
                TempData["Success"] = "Đặt lại mật khẩu thành công! Vui lòng đăng nhập bằng mật khẩu mới.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                tx.Rollback();
                _logger.LogError(ex, "Lỗi đặt lại mật khẩu");
                ViewBag.Error = "Đã xảy ra lỗi khi đặt lại mật khẩu. Vui lòng thử lại.";
                return View();
            }
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string matKhauCu, string matKhauMoi, string xacNhanMatKhau, string? returnUrl = null)
        {
            string fallbackRedirect = User.IsStaff() ? "/Admin/Dashboard" : "/TaiKhoan";
            string target = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : fallbackRedirect;

            if (string.IsNullOrWhiteSpace(matKhauCu) || string.IsNullOrWhiteSpace(matKhauMoi) || matKhauMoi.Length < 6)
            {
                TempData["Error"] = "Mật khẩu mới phải có tối thiểu 6 ký tự.";
                return Redirect(target);
            }
            if (matKhauMoi != xacNhanMatKhau)
            {
                TempData["Error"] = "Xác nhận mật khẩu mới không khớp.";
                return Redirect(target);
            }

            string loai = User.GetUserType() ?? "KH";
            string id = User.GetUserId() ?? "";

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string qHash = loai == "NV"
                ? "SELECT MatKhau FROM dbo.NhanVien WHERE MaNV = @Id;"
                : "SELECT MatKhau FROM dbo.KhachHang WHERE MaKH = @Id;";
            using var cmdQ = new SqlCommand(qHash, conn);
            cmdQ.Parameters.AddWithValue("@Id", id);
            string? stored = (await cmdQ.ExecuteScalarAsync())?.ToString();
            if (string.IsNullOrEmpty(stored) || !PasswordHasherService.VerifyPassword(matKhauCu, stored))
            {
                TempData["Error"] = "Mật khẩu hiện tại không chính xác!";
                return Redirect(target);
            }

            string newHash = PasswordHasherService.HashPassword(matKhauMoi);
            string upSql = loai == "NV"
                ? "UPDATE dbo.NhanVien SET MatKhau = @P WHERE MaNV = @Id;"
                : "UPDATE dbo.KhachHang SET MatKhau = @P WHERE MaKH = @Id;";
            using var cmdUp = new SqlCommand(upSql, conn);
            cmdUp.Parameters.AddWithValue("@P", newHash);
            cmdUp.Parameters.AddWithValue("@Id", id);
            await cmdUp.ExecuteNonQueryAsync();

            await _audit.LogAsync(loai, id, User.GetDisplayName(), "CHANGE_PASSWORD", loai == "NV" ? "NhanVien" : "KhachHang", id, null, null, ClientIp());
            TempData["Success"] = "Đổi mật khẩu thành công!";
            return Redirect(target);
        }

        public async Task<IActionResult> Logout()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                await _audit.LogAsync(User.GetUserType() ?? "KH", User.GetUserId(), User.GetDisplayName(), "LOGOUT", "Auth", User.GetUserId(), null, null, ClientIp());
            }
            await HttpContext.SignOutAsync(AuthSchemes.Cookie);
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }

        private static string ComputeSha256(string input)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
