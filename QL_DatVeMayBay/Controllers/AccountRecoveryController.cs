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
    public class AccountRecoveryController : Controller
    {
        private readonly string _connStr;
        private readonly IAuditService _audit;
        private readonly PasswordResetMailer _resetMailer;
        private readonly INotificationService _notification;
        private readonly ILogger<AccountController> _logger;

        public AccountRecoveryController(
            IConfiguration config,
            IAuditService audit,
            PasswordResetMailer resetMailer,
            INotificationService notification,
            ILogger<AccountController> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _audit = audit;
            _resetMailer = resetMailer;
            _notification = notification;
            _logger = logger;
        }


        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [HttpGet("/Account/Register")]
        public IActionResult Register() => View("~/Views/Account/Register.cshtml");

        [HttpPost("/Account/Register")]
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
                return View("~/Views/Account/Register.cshtml");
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
                return View("~/Views/Account/Register.cshtml");
            }

            string? finalCccd = null;
            string? finalHoChieu = null;
            if (docType == "Hộ chiếu")
            {
                string pp = docNumber.ToUpperInvariant();
                if (!Regex.IsMatch(pp, @"^[A-Z0-9]{6,12}$"))
                {
                    ViewBag.Error = "Số Hộ chiếu phải gồm 6-12 ký tự chữ/số hợp lệ.";
                    return View("~/Views/Account/Register.cshtml");
                }
                finalHoChieu = pp;
            }
            else if (docType == "Giấy khai sinh")
            {
                string ks = docNumber.ToUpperInvariant();
                if (!Regex.IsMatch(ks, @"^[A-Z0-9\-/]{4,20}$"))
                {
                    ViewBag.Error = "Số Giấy khai sinh phải từ 4-20 ký tự chữ/số.";
                    return View("~/Views/Account/Register.cshtml");
                }
                finalCccd = ks;
            }
            else
            {
                if (!Regex.IsMatch(docNumber, @"^\d{12}$"))
                {
                    ViewBag.Error = "Số CCCD phải gồm đúng 12 chữ số (hoặc đổi Loại giấy tờ sang Hộ chiếu / Giấy khai sinh).";
                    return View("~/Views/Account/Register.cshtml");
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
                return RedirectToAction("Login", "Account");
            }
            catch (SqlException ex)
            {
                ViewBag.Error = DatabaseHelper.ExtractUserSqlMessage(ex);
                return View("~/Views/Account/Register.cshtml");
            }
        }

        [HttpGet("/Account/ForgotPassword")]
        public IActionResult ForgotPassword() => View("~/Views/Account/ForgotPassword.cshtml");

        [HttpPost("/Account/ForgotPassword")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                ViewBag.Error = "Vui lòng nhập địa chỉ email đã đăng ký.";
                return View("~/Views/Account/ForgotPassword.cshtml");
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

                string resetLink = Url.Action("ResetPassword", "AccountRecovery", new { token = rawToken }, Request.Scheme) ?? $"/Account/ResetPassword?token={rawToken}";
                string html = $@"
                    <p>Xin chào <strong>{System.Net.WebUtility.HtmlEncode(tenKH)}</strong>,</p>
                    <p>Bạn vừa yêu cầu đặt lại mật khẩu tài khoản SkyVN Air. Liên kết dưới đây có hiệu lực trong <strong>30 phút</strong> (chỉ dùng 1 lần):</p>
                    <p><a href='{resetLink}' style='background:#d71920;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none;font-weight:bold'>Đặt lại mật khẩu</a></p>
                    <p>Hoặc dán mã token: <code>{rawToken}</code></p>";
                await _resetMailer.SendAsync(cleanEmail, "[SkyVN Air] Yêu cầu đặt lại mật khẩu (hạn 30 phút)", html);
                await _audit.LogAsync("KH", maKH, tenKH, "FORGOT_PASSWORD_REQUEST", "TokenBaoMat", maKH, null, new { Expires = expires }, ClientIp());
            }

            TempData["Success"] = "Nếu email tồn tại trong hệ thống, hướng dẫn đặt lại mật khẩu (có hiệu lực 30 phút) đã được gửi qua hàng đợi email.";
            return RedirectToAction("ForgotPassword");
        }

        [HttpGet("/Account/ResetPassword")]
        public IActionResult ResetPassword(string? token)
        {
            ViewBag.Token = token ?? "";
            return View("~/Views/Account/ResetPassword.cshtml");
        }

        [HttpPost("/Account/ResetPassword")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string token, string matKhauMoi, string xacNhanMatKhau)
        {
            ViewBag.Token = token ?? "";
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(matKhauMoi) || matKhauMoi.Length < 6)
            {
                ViewBag.Error = "Mã token không hợp lệ hoặc mật khẩu mới phải tối thiểu 6 ký tự.";
                return View("~/Views/Account/ResetPassword.cshtml");
            }
            if (matKhauMoi != xacNhanMatKhau)
            {
                ViewBag.Error = "Xác nhận mật khẩu không khớp.";
                return View("~/Views/Account/ResetPassword.cshtml");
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
                    DatabaseHelper.SafeRollback(tx);
                    ViewBag.Error = "Liên kết đặt lại mật khẩu không hợp lệ, đã sử dụng hoặc đã hết hạn 30 phút.";
                    return View("~/Views/Account/ResetPassword.cshtml");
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
                return RedirectToAction("Login", "Account");
            }
            catch (Exception ex)
            {
                DatabaseHelper.SafeRollback(tx);
                _logger.LogError(ex, "Lỗi đặt lại mật khẩu");
                ViewBag.Error = "Đã xảy ra lỗi khi đặt lại mật khẩu. Vui lòng thử lại.";
                return View("~/Views/Account/ResetPassword.cshtml");
            }
        }

        [Authorize]
        [HttpPost("/Account/ChangePassword")]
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

        private static string ComputeSha256(string input)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
