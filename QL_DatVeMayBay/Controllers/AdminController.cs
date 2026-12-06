using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Services;
using QL_DatVeMayBay.Security;

namespace QL_DatVeMayBay.Controllers
{
    [Authorize(Policy = AuthPolicies.NhanVien)]
    public class AdminController(AdminReportingService reports) : Controller
    {
        [Authorize(Policy = AuthPolicies.QuanTri)]
        public IActionResult Dashboard(string? tab)
        {
            var dashboard = reports.GetDashboard();
            ViewBag.TongDoanhThu = dashboard.TongDoanhThu;
            ViewBag.TongVeDaBan = dashboard.TongVeDaBan;
            ViewBag.SoChuyenMoBan = dashboard.SoChuyenMoBan;
            ViewBag.TongKhachHang = dashboard.TongKhachHang;
            ViewBag.PendingPaymentsCount = dashboard.PendingPaymentsCount;
            ViewBag.OverdueSlaCount = dashboard.OverdueSlaCount;
            ViewBag.DoanhThuTheoHang = dashboard.DoanhThuTheoHang;
            ViewBag.TopTuyenBay = dashboard.TopTuyenBay;

            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet]
        public IActionResult AuditLog(string? hanhDong = null, string? bang = null, string? tuKhoa = null, int page = 1, int pageSize = 20)
        {
            var dt = this.ShowPage(reports.GetAuditLog(hanhDong, bang, tuKhoa, page, pageSize));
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
            var dt = reports.GetEmailQueue();
            ViewBag.Emails = dt;
            return View();
        }

    }
}
