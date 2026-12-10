using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class StaffWorkflowController : Controller
    {
        private readonly StaffQueueService queues;
        private readonly IRefundService _refund;
        private readonly IStaffWorkflowService _wf;
        private readonly IAssignmentService _assignment;
        private readonly IAuditService _audit;
        private readonly string _connStr;

        public StaffWorkflowController(
            IRefundService refund,
            StaffQueueService queues,
            IStaffWorkflowService wf,
            IAssignmentService assignment,
            IAuditService audit,
            IConfiguration config)
        {
            _refund = refund;
            this.queues = queues;
            _wf = wf;
            _assignment = assignment;
            _audit = audit;
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/NhanSu/Toggle")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStaff(string maNV, string? returnUrl)
        {
            if (maNV == "NV001" || string.Equals(maNV, User.GetUserId(), StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Không thể khóa tài khoản quản trị gốc hoặc tự khóa chính mình!";
                return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(NhanSu));
            }

            StaffReportingQueries.ToggleStaff(maNV);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_STAFF", "NhanVien", maNV, null, null, ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái tài khoản nhân viên {maNV}!";
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(NhanSu));
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 4.10. VIỆC CỦA TÔI & VIỆC CỦA NHÓM (/Admin/ViecCuaToi)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpGet("/Admin/ViecCuaToi")]
        public IActionResult ViecCuaToi(string tab = "mine", string sort = "default")
        {
            string maNV = User.GetUserId()!;
            int roleId = User.GetRoleId();
            bool isLead = User.IsTeamLead();
            sort = StaffQueueService.NormalizeSort(sort);

            ViewBag.Tab = tab;
            ViewBag.Sort = sort;
            ViewBag.IsTeamLead = isLead;
            var dashboard = StaffReportingQueries.LoadDashboard(maNV, roleId, isLead, sort);
            ViewBag.RoleId = roleId;
            ViewBag.MyTasks = dashboard.MyTasks;
            ViewBag.DoneToday = dashboard.DoneToday;
            ViewBag.OverdueMine = dashboard.OverdueMine;
            ViewBag.AvgRating = dashboard.AvgRating;
            ViewBag.RoleMetrics = dashboard.RoleMetrics;
            ViewBag.TeamTasks = dashboard.TeamTasks;
            ViewBag.TeamMembers = dashboard.TeamMembers;
            return View();
        }

        [Authorize(Policy = AuthPolicies.TruongNhom)]
        [HttpPost("/Admin/ViecCuaToi/Reassign")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReassignTask(string loaiDoiTuong, string maDoiTuong, string maNVMoi, string? lyDo)
        {
            string link = loaiDoiTuong switch
            {
                "HUY_DOI_VE" => $"/Admin/YeuCau/ChiTiet/{maDoiTuong}",
                "HOAN_TIEN" or "DUYET_CHUYEN_KHOAN" => "/Admin/ThuNgan",
                "CHAT_HO_TRO" => $"/Admin/HoTro?maPhong={maDoiTuong}",
                "SU_CO_CHUYEN_BAY" => "/Admin/ViecCuaToi",
                _ => "/Admin/ViecCuaToi"
            };
            await _assignment.GiaoLaiThuCongAsync(loaiDoiTuong, maDoiTuong, maNVMoi, User.GetUserId()!, User.GetDisplayName(), lyDo, link, ClientIp());
            TempData["Success"] = $"Đã giao lại công việc {loaiDoiTuong} #{maDoiTuong} cho {maNVMoi} và gửi thông báo realtime!";
            return RedirectToAction("ViecCuaToi", new { tab = "team" });
        }

        // =========================================================================
        // 4.1, 4.2, 4.4. HÀNG ĐỢI YÊU CẦU CSKH: HỦY/ĐỔI VÉ & SỬA THÔNG TIN (/Admin/YeuCau)
        // =========================================================================

        // PDF Phiếu Hủy / Hoàn tiền (có đủ tên NV tiếp nhận, Người duyệt, Thu ngân chi!)

        // Khách tự hủy yêu cầu, đánh giá xử lý, hoặc gửi yêu cầu sửa thông tin

        // =========================================================================
        // 4.3 & 4.1(6). BÀN LÀM VIỆC THU NGÂN: DUYỆT CK + CHI HOÀN TIỀN (/Admin/ThuNgan)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/ThuNgan")]
        public IActionResult ThuNgan(string tab = "hoantien", string? q = null, string? trangThai = null,
            DateTime? tuNgay = null, DateTime? denNgay = null, string sort = "default", int? trang = null, int? page = null, int pageSize = 20)
        {
            tab = "hoantien";
            sort = StaffQueueService.NormalizeSort(sort);

            var rows = this.ShowPage(queues.GetRefundQueue(q, trangThai, tuNgay, denNgay, page ?? trang ?? 1, pageSize, sort));

            ViewBag.Tab = tab;
            ViewBag.Q = q;
            ViewBag.FilterState = trangThai;
            ViewBag.FromDate = tuNgay?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = denNgay?.ToString("yyyy-MM-dd");
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;
            ViewBag.PendingRefundCount = queues.CountPendingRefunds();
            ViewBag.RefundQueue = rows;
            return View();
        }

        private IActionResult CashierQueueReturn(string? returnUrl, string tab) =>
            !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? Redirect(returnUrl)
                : RedirectToAction("ThuNgan", new { tab });


        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/ThuNgan/DisburseRefund")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DisburseRefund(int maHoanTien, string phuongThuc, string maGiaoDichChi, string? ghiChu, string? returnUrl)
        {
            var res = await _refund.CashierDisburseRefundAsync(maHoanTien, User.GetUserId()!, User.GetDisplayName(), phuongThuc, maGiaoDichChi, ghiChu, ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return CashierQueueReturn(returnUrl, "hoantien");
        }

        // =========================================================================
        // 4.7. QUẢN LÝ HÓA ĐƠN VAT (/Admin/HoaDonVAT)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/NhanSu")]
        public IActionResult NhanSu(string? q, string sort = "default", int page = 1, int pageSize = 20)
        {
            sort = StaffQueueService.NormalizeSort(sort);
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;
            ViewBag.Staff = this.ShowPage(queues.GetStaff(q, page, pageSize, sort));
            ViewBag.Roles = StaffReportingQueries.GetRoles();
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/NhanSu/Save")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStaff(string? maNV, string? tenNV, string? taiKhoan, string? email,
            string? sdt, string? chucVu, int roleID, bool laTruongNhom, string? caLamViec, string? matKhauMoi)
        {
            string admin = User.GetUserId()!;
            maNV = string.IsNullOrWhiteSpace(maNV) ? null : maNV.Trim().ToUpperInvariant();
            tenNV = tenNV?.Trim();
            taiKhoan = taiKhoan?.Trim();
            email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
            sdt = string.IsNullOrWhiteSpace(sdt) ? null : sdt.Trim();
            bool create = string.IsNullOrWhiteSpace(maNV);
            if (!ModelState.IsValid || (!create && !System.Text.RegularExpressions.Regex.IsMatch(maNV!, "^NV[0-9]{3,8}$"))
                || string.IsNullOrEmpty(tenNV) || tenNV.Length > 60 ||
                string.IsNullOrEmpty(taiKhoan) || taiKhoan.Length > 50 || email?.Length > 100 ||
                (email != null && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)) ||
                (sdt != null && (sdt.Length is < 8 or > 15 || !sdt.All(char.IsAsciiDigit))) ||
                chucVu?.Length > 50 || caLamViec?.Length > 30 ||
                (create && string.IsNullOrWhiteSpace(matKhauMoi)) || (matKhauMoi != null && matKhauMoi.Length is < 6 or > 100))
            {
                TempData["Error"] = "Vui lòng kiểm tra hồ sơ, vai trò và mật khẩu (6–100 ký tự nếu đặt mới).";
                return RedirectToAction(nameof(NhanSu));
            }
            if (roleID != 1 && (string.Equals(maNV, admin, StringComparison.OrdinalIgnoreCase) || maNV == "NV001"))
            {
                TempData["Error"] = "Không thể hạ quyền của quản trị đang đăng nhập hoặc tài khoản gốc.";
                return RedirectToAction(nameof(NhanSu));
            }

            try
            {
                string id = await StaffReportingQueries.SaveStaffAsync(_connStr, create, maNV, tenNV, taiKhoan, email, sdt,
                    chucVu, roleID, laTruongNhom, caLamViec, matKhauMoi, string.Equals(maNV, admin, StringComparison.OrdinalIgnoreCase));
                await _audit.LogAsync("NV", admin, User.GetDisplayName(), create ? "CREATE_STAFF" : "UPDATE_STAFF",
                    "NhanVien", id, null, new { tenNV, taiKhoan, roleID, laTruongNhom }, ClientIp());
                TempData["Success"] = $"Đã lưu hồ sơ {id}.";
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205 or >= 51150 and <= 51155)
            {
                TempData["Error"] = ex.Number is 2601 or 2627 ? "Tài khoản, email hoặc số điện thoại vừa được sử dụng."
                    : ex.Number == 1205 ? "Hồ sơ đang được cập nhật ở phiên khác. Vui lòng thử lại." : DatabaseHelper.ExtractUserSqlMessage(ex);
            }
            return RedirectToAction(nameof(NhanSu));
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/KhachHang")]
        public IActionResult KhachHang(string? q = null, string sort = "default", int page = 1, int pageSize = 10)
        {
            sort = StaffQueueService.NormalizeSort(sort);
            ViewBag.Q = q ?? "";
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;
            ViewBag.Customers = this.ShowPage(queues.GetCustomers(q, page, pageSize, sort));
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhachHang/ToggleLock")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleCustomerLock(string maKH, string? lyDoKhoa)
        {
            StaffReportingQueries.ToggleCustomerLock(maKH, lyDoKhoa);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_CUSTOMER_LOCK", "KhachHang", maKH, null, new { lyDoKhoa }, ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái khóa của khách hàng {maKH}.";
            return RedirectToAction("KhachHang");
        }
    }
}
