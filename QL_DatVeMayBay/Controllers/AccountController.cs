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
        private readonly IPricingService _pricing;
        private readonly IAuditService _audit;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            IConfiguration config,
            IAuditService audit,
            IPricingService pricing,
            ILogger<AccountController> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _audit = audit;
            _pricing = pricing;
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
                        SELECT MaChuyenBay, MaSanBayDi, ThanhPhoDi, MaSanBayDen, ThanhPhoDen, NgayGioBay, TenHangHangKhong AS TenHang, GiaVeCoBan, LaTuyenQuocTe,
                               dbo.fn_TinhGiaVeThucTe(GiaVeCoBan, @Hang) AS GiaHang
                        FROM vw_DanhSachChuyenBayChiTiet WHERE MaChuyenBay = @CB;", conn))
                    {
                        cmd.Parameters.AddWithValue("@CB", tripParams["MaChuyenBayDi"]);
                        cmd.Parameters.AddWithValue("@Hang", tripParams["HangGheDi"]);
                        using var rd = await cmd.ExecuteReaderAsync();
                        if (await rd.ReadAsync())
                        {
                            summary["TuyenDi"] = $"{rd["ThanhPhoDi"]} ({rd["MaSanBayDi"]}) → {rd["ThanhPhoDen"]} ({rd["MaSanBayDen"]})";
                            summary["GioDi"] = Convert.ToDateTime(rd["NgayGioBay"]).ToString("HH:mm dd/MM/yyyy");
                            summary["HangBayDi"] = rd["TenHang"].ToString() ?? "";
                            decimal giaDi = Convert.ToDecimal(rd["GiaHang"]);
                            int nl = int.TryParse(tripParams["NguoiLon"], out var vNl) ? vNl : 1;
                            int te = int.TryParse(tripParams["TreEm"], out var vTe) ? vTe : 0;
                            int eb = int.TryParse(tripParams["EmBe"], out var vEb) ? vEb : 0;
                            decimal uocTinh = await _pricing.EstimateLegAsync(giaDi, Convert.ToDecimal(rd["GiaVeCoBan"]), (bool)rd["LaTuyenQuocTe"], nl, te, eb);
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
                string defaultStaffLanding = roleId switch
                {
                    1 => "/Admin/Dashboard",
                    2 => "/Admin/ThuNgan",
                    3 => "/Admin/BanVeQuay",
                    4 => "/Admin/YeuCau",
                    5 => "/Admin/ViecCuaToi",
                    6 => "/Admin/CheckInQuay",
                    _ => "/Admin/ViecCuaToi"
                };
                return Redirect(defaultStaffLanding);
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

    }
}
