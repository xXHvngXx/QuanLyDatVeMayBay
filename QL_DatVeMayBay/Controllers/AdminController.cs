using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Hubs;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    [Authorize(Policy = AuthPolicies.NhanVien)]
    public class AdminController : Controller
    {
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly string _connStr;
        private readonly IAuditService _audit;
        private readonly INotificationService _notification;
        private readonly IAssignmentService _assignment;
        private readonly ISeatService _seatService;
        private readonly ITimelineService _timeline;
        private readonly IFlightOperationService _flightOps;
        private readonly SeatHoldCleanupService _cleanup;

        public AdminController(
            IHubContext<SeatHub> hubContext,
            IConfiguration config,
            IAuditService audit,
            INotificationService notification,
            IAssignmentService assignment,
            ISeatService seatService,
            ITimelineService timeline, IFlightOperationService flightOps, SeatHoldCleanupService cleanup)
        {
            _hubContext = hubContext;
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _audit = audit;
            _notification = notification;
            _assignment = assignment;
            _seatService = seatService;
            _timeline = timeline;
            _flightOps = flightOps;
            _cleanup = cleanup;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize(Policy = AuthPolicies.QuanTri)]
        public IActionResult Dashboard(string? tab)
        {
            ViewBag.ActiveTab = tab is "orders" or "refunds" or "flights" or "promos" or "reviews" or "staff"
                ? tab : "report";
            ViewBag.TongDoanhThu = Convert.ToDecimal(DatabaseHelper.ExecuteScalar(
                "SELECT ISNULL(SUM(TongTien), 0) FROM HoaDon WHERE TrangThai = N'Đã thanh toán'"));
            ViewBag.TongVeDaBan = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM VeMayBay WHERE TrangThai IN (N'Đã xuất vé', N'Đã Check-in')"));
            ViewBag.SoChuyenMoBan = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM ChuyenBay WHERE TrangThai = N'Đang mở bán' AND NgayGioBay > GETDATE()"));
            ViewBag.TongKhachHang = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM KhachHang"));
            ViewBag.PendingPaymentsCount = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM GiaoDichThanhToan WHERE TrangThai = N'Chờ duyệt'"));
            ViewBag.OverdueSlaCount = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE TrangThai = N'Quá hạn'"));
            ViewBag.MyOpenTasksCount = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE MaNVDuocGiao = @NV AND TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Quá hạn')",
                CommandType.Text, new SqlParameter("@NV", User.GetUserId() ?? "")));

            ViewBag.DoanhThuTheoHang = DatabaseHelper.ExecuteQuery("SELECT * FROM vw_BaoCaoDoanhThuTheoHang ORDER BY TongDoanhThuVe DESC");
            ViewBag.TopTuyenBay = DatabaseHelper.ExecuteQuery("SELECT * FROM vw_TopTuyenBayDatNhieuNhat");
            ViewBag.DanhSachChuyenBay = DatabaseHelper.ExecuteQuery("SELECT TOP 100 * FROM vw_DanhSachChuyenBayChiTiet WHERE NgayGioBay >= DATEADD(DAY, -1, GETDATE()) ORDER BY NgayGioBay ASC");
            ViewBag.DanhSachDonHang = DatabaseHelper.ExecuteQuery("SELECT TOP 40 * FROM vw_LichSuDatVeKhachHang ORDER BY NgayDat DESC");
            ViewBag.DanhSachGiaoDichCK = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 40 g.MaGiaoDich, g.MaDatCho, g.LoaiGiaoDich, g.SoTien, g.NoiDungCK, g.TrangThai,
                       g.AnhChuyenKhoanUrl, g.NgayGuiMinhChung, g.NgayDuyet, g.LyDoTuChoi, g.GhiChu, g.NgayTao,
                       pdc.NguoiLienHe, kh.TenKH, kh.SDT, ISNULL(nv.TenNV, N'') AS TenNVDuyet
                FROM GiaoDichThanhToan g
                JOIN PhieuDatCho pdc ON g.MaDatCho = pdc.MaDatCho
                JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
                LEFT JOIN NhanVien nv ON g.MaNV_Duyet = nv.MaNV
                WHERE g.AnhChuyenKhoanUrl IS NOT NULL OR g.TrangThai IN (N'Chờ duyệt', N'Chờ thanh toán')
                ORDER BY CASE WHEN g.TrangThai = N'Chờ duyệt' THEN 0 WHEN g.TrangThai = N'Chờ thanh toán' THEN 1 ELSE 2 END,
                         ISNULL(g.NgayGuiMinhChung, g.NgayTao) DESC;");
            ViewBag.DanhSachHuyDoi = DatabaseHelper.ExecuteQuery("SELECT TOP 30 * FROM YeuCauHuyDoiVe ORDER BY NgayYeuCau DESC");
            ViewBag.DanhSachKhuyenMai = DatabaseHelper.ExecuteQuery("SELECT * FROM KhuyenMai ORDER BY NgayKetThuc DESC");
            ViewBag.DanhSachNhanVien = DatabaseHelper.ExecuteQuery("SELECT nv.*, vt.TenRole FROM NhanVien nv JOIN VaiTro vt ON nv.RoleID = vt.RoleID");
            ViewBag.DanhSachDanhGia = DatabaseHelper.ExecuteQuery("SELECT dg.*, kh.TenKH FROM DanhGiaChuyenBay dg JOIN KhachHang kh ON dg.MaKH = kh.MaKH ORDER BY dg.NgayDanhGia DESC");

            ViewBag.TuyenBays = DatabaseHelper.ExecuteQuery("SELECT MaTuyenBay FROM TuyenBay ORDER BY MaTuyenBay");
            ViewBag.MayBays = DatabaseHelper.ExecuteQuery("SELECT MaMayBay, TenMayBay, MaHang FROM MayBay WHERE TrangThai = N'Sẵn sàng' ORDER BY MaHang, MaMayBay");

            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet]
        public IActionResult AuditLog(string? hanhDong = null, string? bang = null, string? tuKhoa = null)
        {
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 200 *
                FROM dbo.NhatKyHeThong
                WHERE (@HD IS NULL OR @HD = '' OR HanhDong LIKE '%' + @HD + '%')
                  AND (@Bang IS NULL OR @Bang = '' OR BangTacDong = @Bang)
                  AND (@TK IS NULL OR @TK = '' OR MaNguoiThucHien LIKE '%' + @TK + '%' OR KhoaBanGhi LIKE '%' + @TK + '%' OR TenNguoiThucHien LIKE N'%' + @TK + N'%')
                ORDER BY NgayTao DESC;",
                CommandType.Text,
                new SqlParameter("@HD", string.IsNullOrWhiteSpace(hanhDong) ? DBNull.Value : hanhDong.Trim()),
                new SqlParameter("@Bang", string.IsNullOrWhiteSpace(bang) ? DBNull.Value : bang.Trim()),
                new SqlParameter("@TK", string.IsNullOrWhiteSpace(tuKhoa) ? DBNull.Value : tuKhoa.Trim()));
            ViewBag.Logs = dt;
            ViewBag.HanhDong = hanhDong ?? "";
            ViewBag.Bang = bang ?? "";
            ViewBag.TuKhoa = tuKhoa ?? "";
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet]
        public IActionResult EmailQueue()
        {
            var dt = DatabaseHelper.ExecuteQuery("SELECT TOP 100 * FROM dbo.HangDoiEmail ORDER BY NgayTao DESC;");
            ViewBag.Emails = dt;
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddFlight(string maChuyenBay, string maTuyenBay, string maMayBay, DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan, string? diemDung)
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(maChuyenBay) || !FlightOpsController.TryParseStops(diemDung, out var stops))
            {
                TempData["Error"] = "Vui lòng nhập đầy đủ lịch bay và giá.";
                return RedirectToAction(nameof(Dashboard), new { tab = "flights" });
            }
            var (ok, message) = await _flightOps.CreateFlightAsync(maChuyenBay, maTuyenBay, maMayBay,
                ngayGioBay, ngayGioDenDK, giaVeCoBan, "T1", "T1", null, null,
                User.GetUserId()!, User.GetDisplayName(), ClientIp(), stops);
            TempData[ok ? "Success" : "Error"] = message;
            return RedirectToAction(nameof(Dashboard), new { tab = "flights" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFlightStatus(string maChuyenBay, string trangThai, decimal? giaMoi)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "Dữ liệu cập nhật chuyến bay không hợp lệ.";
                return RedirectToAction(nameof(Dashboard), new { tab = "flights" });
            }
            var (ok, message) = await _flightOps.UpdateOperationalStatusAsync(maChuyenBay, trangThai,
                null, null, null, null, User.GetUserId()!, User.GetDisplayName(), ClientIp(), giaMoi);
            TempData[ok ? "Success" : "Error"] = message;
            return RedirectToAction(nameof(Dashboard), new { tab = "flights" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStaff(string maNV, bool returnToStaff = false)
        {
            if (maNV == "NV001" || string.Equals(maNV, User.GetUserId(), StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Không thể khóa tài khoản quản trị gốc hoặc tự khóa chính mình!";
                return returnToStaff ? Redirect("/Admin/NhanSu") : RedirectToAction("Dashboard", new { tab = "staff" });
            }

            DatabaseHelper.ExecuteNonQuery("UPDATE NhanVien SET TrangThai = CASE WHEN TrangThai = 1 THEN 0 ELSE 1 END WHERE MaNV = @MaNV",
                CommandType.Text, new SqlParameter("@MaNV", maNV));
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_STAFF", "NhanVien", maNV, null, null, ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái tài khoản nhân viên {maNV}!";
            return returnToStaff ? Redirect("/Admin/NhanSu") : RedirectToAction("Dashboard", new { tab = "staff" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunCleanupCursor()
        {
            try
            {
                int released = await _cleanup.ReleaseExpiredBookingsAsync(HttpContext.RequestAborted);
                await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "RUN_CLEANUP_CURSOR", "PhieuDatCho", "BATCH",
                    null, new { ReleasedCount = released }, ClientIp());
                TempData["Success"] = $"Đã quét đơn hết hạn và giải phóng {released} ghế.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }
            return RedirectToAction("Dashboard", new { tab = "orders" });
        }
    }
}
