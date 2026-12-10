using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class StaffRequestsController : Controller
    {
        private readonly StaffQueueService queues;
        private readonly IRefundService _refund;
        private readonly IStaffWorkflowService _wf;
        private readonly ITimelineService _timeline;
        private readonly IPdfDocumentService _pdf;
        private readonly IBookingService _bookingService;
        private readonly IAuditService _audit;
        private readonly INotificationService _notif;
        private readonly string _connStr;

        public StaffRequestsController(
            IRefundService refund,
            StaffQueueService queues,
            IStaffWorkflowService wf,
            ITimelineService timeline,
            IPdfDocumentService pdf,
            IBookingService bookingService,
            IAuditService audit,
            INotificationService notif,
            IConfiguration config)
        {
            _refund = refund;
            this.queues = queues;
            _wf = wf;
            _timeline = timeline;
            _pdf = pdf;
            _bookingService = bookingService;
            _audit = audit;
            _notif = notif;
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }


        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpGet("/Admin/YeuCau")]
        public IActionResult YeuCau(string tab = "huydoi", string? trangThai = null, string? chuyenBay = null, string sort = "default", int page = 1, int pageSize = 20)
        {
            tab = tab == "suathongtin" ? tab : "huydoi";
            sort = StaffQueueService.NormalizeSort(sort);
            ViewBag.Tab = tab;
            ViewBag.TrangThai = trangThai ?? "";
            ViewBag.ChuyenBay = chuyenBay?.Trim().ToUpperInvariant() ?? "";
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;
            ViewBag.PendingRequestCount = queues.CountPendingTicketRequests();
            ViewBag.PendingAirlineCancelFlights = FlightOperationsQueries.GetPendingAirlineCancelFlights();

            if (tab == "huydoi")
                ViewBag.HuyDoiList = this.ShowPage(queues.GetTicketRequests(trangThai, page, pageSize, chuyenBay, sort));
            else
                ViewBag.SuaThongTinList = this.ShowPage(queues.GetInfoRequests(trangThai, page, pageSize, sort));
            return View("~/Views/StaffWorkflow/YeuCau.cshtml");
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/BatchApproveFlightCancel")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BatchApproveFlightCancel(string maChuyenBay)
        {
            var (ok, msg) = await FlightOperationsQueries.BatchApproveAirlineCancelAsync(
                _connStr, _audit, _notif, _timeline, maChuyenBay,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("YeuCau", new { tab = "huydoi", chuyenBay = maChuyenBay });
        }

        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpGet("/Admin/YeuCau/ChiTiet/{id:int}")]
        public async Task<IActionResult> ChiTietYeuCau(int id)
        {
            var dt = StaffReportingQueries.GetRequestDetails(id);
            if (dt.Rows.Count == 0) return NotFound();

            ViewBag.YeuCau = dt.Rows[0];
            ViewBag.Timeline = await _timeline.GetAsync("HUY_DOI_VE", id.ToString(), chiCongKhai: false);
            ViewBag.HoanTien = StaffReportingQueries.GetRefund(id);
            ViewBag.CskhList = StaffReportingQueries.GetSupportStaff();
            return View("~/Views/StaffWorkflow/ChiTietYeuCau.cshtml");
        }


        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/RequestMoreInfo")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestMoreInfo(int maYeuCau, string noiDungYeuCau)
        {
            var res = await _refund.StaffRequestMoreInfoAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), noiDungYeuCau, ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("ChiTietYeuCau", new { id = maYeuCau });
        }

        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpPost("/Admin/YeuCau/Approve")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(int maYeuCau, decimal? phiPhatDieuChinh, string? lyDoNgoaiLe, string? ghiChu)
        {
            if (!User.HasStaffRole(4, 5)) return Forbid();
            try
            {
                var res = await _refund.StaffApproveOrEscalateAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), User.IsTeamLead(), phiPhatDieuChinh, lyDoNgoaiLe, ghiChu, ClientIp());
                TempData[res.Ok ? "Success" : "Error"] = res.Message;
            }
            catch (SqlException ex) when (ex.Number is 1205 or >= 51000)
            {
                TempData["Error"] = ex.Number == 1205 ? "Yêu cầu đang được xử lý đồng thời. Vui lòng thử lại." : DatabaseHelper.ExtractUserSqlMessage(ex);
            }
            return RedirectToAction("ChiTietYeuCau", new { id = maYeuCau });
        }

        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpPost("/Admin/YeuCau/Reject")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(int maYeuCau, string lyDoTuChoi)
        {
            if (!User.HasStaffRole(4, 5)) return Forbid();
            var res = await _refund.StaffRejectRequestAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), lyDoTuChoi, ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("ChiTietYeuCau", new { id = maYeuCau });
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/ProcessInfoEdit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessInfoEdit(int maYeuCauSua, bool chapNhan, string? ghiChu)
        {
            var (ok, msg) = await _wf.ProcessInfoEditRequestAsync(maYeuCauSua, chapNhan, ghiChu, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("YeuCau", new { tab = "suathongtin" });
        }

        [Authorize]
        [HttpGet("/Admin/YeuCau/PhieuPdf/{id:int}")]
        public async Task<IActionResult> PhieuYeuCauPdf(int id)
        {
            if (!await _bookingService.CanAccessRequestAsync(User, id, ClientIp())) return Forbid();

            var dt = StaffReportingQueries.GetRequestDocument(id);
            if (dt.Rows.Count == 0) return NotFound();
            DataRow r = dt.Rows[0];

            var model = new PdfDocumentModel
            {
                LoaiChungTu = r["LoaiYeuCau"].ToString() == "Hủy vé" ? "PHIEU_HOAN_HUY_VE" : "PHIEU_DOI_VE",
                MaThamChieu = $"YC-{id}",
                TieuDe = r["LoaiYeuCau"].ToString() == "Hủy vé" ? "PHIẾU XÁC NHẬN HỦY VÉ & HOÀN TIỀN" : "PHIẾU XÁC NHẬN ĐỔI VÉ / ĐỔI CHUYẾN",
                PhuDe = $"Mã yêu cầu #{id} • Vé {r["MaVe"]} • PNR {r["MaDatCho"]}",
                NguoiLap = r["NguoiTiepNhan"].ToString(),
                NguoiDuyet = $"{r["NguoiDuyet"]} | Chi hoàn: {r["ThuNganChi"]}",
                NguoiNhan = r["TenHanhKhach"].ToString(),
                TongTien = r["LoaiYeuCau"].ToString() == "Hủy vé" ? Convert.ToDecimal(r["SoTienHoan"]) : Convert.ToDecimal(r["PhiPhat"]) + Convert.ToDecimal(r["PhiChenhLech"]),
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã yêu cầu / Trạng thái", $"#{id} — {r["TrangThai"]}"),
                    ("Hành khách / PNR", $"{r["TenHanhKhach"]} — {r["MaDatCho"]}"),
                    ("Chuyến bay / Ghế", $"{r["MaChuyenBay"]} ({r["MaSanBayDi"]} → {r["MaSanBayDen"]}) • Ghế {r["SoGhe"]}"),
                    ("Lý do", r["LyDo"].ToString()!),
                    ("NV CSKH tiếp nhận", r["NguoiTiepNhan"].ToString()!),
                    ("Người phê duyệt", r["NguoiDuyet"].ToString()!),
                    ("Thu ngân chi hoàn", $"{r["ThuNganChi"]} {(r["MaGiaoDichChi"] != DBNull.Value ? $"(Mã GD: {r["MaGiaoDichChi"]})" : "")}"),
                    ("Chi tiết tài chính", $"Giá gốc: {Convert.ToDecimal(r["SoTienGoc"]):N0}đ | Phí: {Convert.ToDecimal(r["PhiPhat"]):N0}đ | Hoàn: {Convert.ToDecimal(r["SoTienHoan"]):N0}đ")
                }
            };

            var (bytes, _) = await _pdf.GenerateAsync(model);
            return File(bytes, "application/pdf", $"PhieuYeuCau_{id}.pdf");
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/WithdrawRequest")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> WithdrawRequest(int maYeuCau, string maDatCho)
        {
            var res = await _refund.CustomerCancelOwnRequestAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/RateRequest")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RateRequest(int maYeuCau, int soSao, string? nhanXet, string? maDatCho)
        {
            var res = await _refund.CustomerRateRequestAsync(maYeuCau, User.GetUserId()!, soSao, nhanXet);
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/SubmitInfoEdit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitInfoEdit(string maDatCho, string? maVe, string loaiSua, string giaTriMoi, string lyDo)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            var (ok, msg) = await _wf.SubmitInfoEditRequestAsync(maDatCho, maVe, loaiSua, giaTriMoi, lyDo, null, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
        }
    }
}
