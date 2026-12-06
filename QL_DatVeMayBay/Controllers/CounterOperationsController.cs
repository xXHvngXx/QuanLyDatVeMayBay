using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class CounterOperationsController : Controller
    {
        private readonly IStaffWorkflowService _wf;
        private readonly IPdfDocumentService _pdf;
        private readonly IFlightOperationService _flightOps;

        public CounterOperationsController(
            IStaffWorkflowService wf,
            IPdfDocumentService pdf,
            IFlightOperationService flightOps)
        {
            _wf = wf;
            _pdf = pdf;
            _flightOps = flightOps;
        }


        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpGet("/Admin/BanVeQuay")]
        public IActionResult BanVeQuay()
        {
            ViewBag.Flights = StaffReportingQueries.GetSalesFlights();

            ViewBag.CounterSales = StaffReportingQueries.GetCounterSales();

            ViewBag.SalesByStaff = StaffReportingQueries.GetSalesByStaff();

            return View("~/Views/StaffWorkflow/BanVeQuay.cshtml");
        }

        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpPost("/Admin/BanVeQuay/Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCounterBooking(
            string maChuyenBay, int maGhe, string tenHanhKhach, DateTime ngaySinh, string loaiGiayTo, string soGiayTo,
            string sdt, string? email, string phuongThuc = "Tiền mặt", bool thuTienNgay = true)
        {
            var (ok, msg, pnr) = await _wf.CreateCounterBookingAsync(maChuyenBay, maGhe, tenHanhKhach, ngaySinh, loaiGiayTo, soGiayTo,
                sdt, email ?? "", phuongThuc, thuTienNgay, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            if (ok && !string.IsNullOrEmpty(pnr)) TempData["LastCounterPnr"] = pnr;
            return RedirectToAction("BanVeQuay");
        }

        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpPost("/Admin/BanVeQuay/Finish")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FinishCounterBooking(string maDatCho, string? phuongThuc, bool? thuTien)
        {
            if (!thuTien.HasValue) return BadRequest();
            var (ok, message) = await _wf.FinishCounterBookingAsync(maDatCho, phuongThuc, thuTien.Value,
                User.GetUserId()!, User.GetDisplayName(), User.HasStaffRole(1), ClientIp());
            TempData[ok ? "Success" : "Error"] = message;
            return RedirectToAction(nameof(BanVeQuay));
        }

        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpGet("/Admin/BanVeQuay/ReceiptPdf")]
        public async Task<IActionResult> CashReceiptPdf(string maDatCho)
        {
            var dt = StaffReportingQueries.GetCashReceipt(maDatCho);
            if (dt.Rows.Count == 0) return NotFound();
            DataRow r = dt.Rows[0];

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "PHIEU_THU_QUAY",
                MaThamChieu = maDatCho,
                TieuDe = "PHIẾU THU TIỀN MẶT / THANH TOÁN TẠI QUẦY",
                PhuDe = $"PNR: {maDatCho} • Hóa đơn: {r["MaHD"]}",
                NguoiLap = r["NguoiThu"].ToString(),
                NguoiDuyet = "Quầy giao dịch SkyVN Air",
                NguoiNhan = r["NguoiLienHe"].ToString(),
                TongTien = r["TongTien"] != DBNull.Value ? Convert.ToDecimal(r["TongTien"]) : Convert.ToDecimal(r["TongTienSauGiam"]),
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã đặt chỗ (PNR)", maDatCho),
                    ("Khách hàng", $"{r["NguoiLienHe"]} ({r["SDTLienHe"]})"),
                    ("Kênh bán", r["KenhDat"].ToString()!),
                    ("Phương thức thu", r["PhuongThuc"] == DBNull.Value ? "Tiền mặt" : r["PhuongThuc"].ToString()!),
                    ("Nhân viên thu tiền", r["NguoiThu"].ToString()!),
                    ("Thời gian", DateTime.Now.ToString("HH:mm dd/MM/yyyy"))
                }
            };
            var (bytes, _) = await _pdf.GenerateAsync(model);
            return File(bytes, "application/pdf", $"PhieuThuQuay_{maDatCho}.pdf");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/KetCa")]
        public IActionResult KetCa()
        {
            ViewBag.Shifts = StaffReportingQueries.GetShifts();
            return View("~/Views/StaffWorkflow/KetCa.cshtml");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/KetCa/Open")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OpenShift(decimal tienMatDauCa)
        {
            var (ok, msg) = await _wf.OpenCashierShiftAsync(User.GetUserId()!, User.GetDisplayName(), tienMatDauCa, ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("KetCa");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/KetCa/Close")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CloseShift(int maKetCa, decimal tienMatNopVe, string? ghiChu)
        {
            var (ok, msg) = await _wf.CloseCashierShiftAsync(maKetCa, User.GetUserId()!, User.GetDisplayName(), tienMatNopVe, ghiChu, ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("KetCa");
        }

        [Authorize(Policy = AuthPolicies.TruongNhom)]
        [HttpPost("/Admin/KetCa/Confirm")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmShift(int maKetCa)
        {
            var (ok, msg) = await _wf.ConfirmCashierShiftAsync(maKetCa, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("KetCa");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/KetCa/Pdf/{id:int}")]
        public async Task<IActionResult> ShiftHandoverPdf(int id)
        {
            var dt = StaffReportingQueries.GetShiftSummary(id);
            if (dt.Rows.Count == 0) return NotFound();
            DataRow r = dt.Rows[0];

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "BIEN_BAN_KET_CA",
                MaThamChieu = $"CA-{id}",
                TieuDe = "BIÊN BẢN BÀN GIAO & KẾT CA THU NGÂN",
                PhuDe = $"Ca #{id} • Thu ngân {r["TenNV"]}",
                NguoiLap = $"{r["TenNV"]} ({r["MaNV"]})",
                NguoiDuyet = r["NguoiXacNhanTen"].ToString(),
                NguoiNhan = "Phòng Tài chính – Kế toán SkyVN Air",
                TongTien = r["TienMatNopVe"] != DBNull.Value ? Convert.ToDecimal(r["TienMatNopVe"]) : 0m,
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã ca / Trạng thái", $"#{id} — {r["TrangThai"]}"),
                    ("Giờ mở ca / đóng ca", $"{Convert.ToDateTime(r["GioMoCa"]):HH:mm dd/MM/yyyy} → {(r["GioDongCa"] == DBNull.Value ? "Đang mở" : Convert.ToDateTime(r["GioDongCa"]).ToString("HH:mm dd/MM/yyyy"))}"),
                    ("Tiền mặt đầu ca", $"{Convert.ToDecimal(r["TienMatDauCa"]):N0} VNĐ"),
                    ("Thu tiền mặt trong ca", $"{Convert.ToDecimal(r["TienMatThuTrongCa"]):N0} VNĐ"),
                    ("Thu chuyển khoản VietQR", $"{Convert.ToDecimal(r["ChuyenKhoanTrongCa"]):N0} VNĐ"),
                    ("Thu ví điện tử / thẻ", $"{Convert.ToDecimal(r["ViDienTuTrongCa"]):N0} VNĐ"),
                    ("Chi hoàn tiền trong ca", $"{Convert.ToDecimal(r["TienChiHoanTrongCa"]):N0} VNĐ"),
                    ("Tiền mặt thực nộp / Chênh lệch", $"{(r["TienMatNopVe"] == DBNull.Value ? 0 : Convert.ToDecimal(r["TienMatNopVe"])):N0} VNĐ (Chênh lệch: {(r["ChenhLech"] == DBNull.Value ? 0 : Convert.ToDecimal(r["ChenhLech"])):N0} VNĐ)")
                }
            };
            var (bytes, _) = await _pdf.GenerateAsync(model);
            return File(bytes, "application/pdf", $"BienBanKetCa_{id}.pdf");
        }

        [Authorize(Policy = AuthPolicies.SanBay)]
        [HttpGet("/Admin/CheckInQuay")]
        public IActionResult CheckInQuay(string? maChuyenBay = null, string? tuKhoa = null)
        {
            ViewBag.Flights = StaffReportingQueries.GetAirportFlights();

            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.TuKhoa = tuKhoa ?? "";

            if (!string.IsNullOrWhiteSpace(maChuyenBay) || !string.IsNullOrWhiteSpace(tuKhoa))
            {
                ViewBag.Passengers = StaffReportingQueries.SearchAirportPassengers(maChuyenBay, tuKhoa);
            }
            return View("~/Views/StaffWorkflow/CheckInQuay.cshtml");
        }

        [Authorize(Policy = AuthPolicies.SanBay)]
        [HttpPost("/Admin/CheckInQuay/Process")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessAirportCheckIn(string maVe, int? maGheMoi, decimal hanhLyKg = 0, decimal phiQuaCuoc = 0, string? maChuyenBay = null, string? tuKhoa = null)
        {
            var (ok, msg) = await _wf.AirportCounterCheckInAsync(maVe, maGheMoi, hanhLyKg, phiQuaCuoc, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("CheckInQuay", new { maChuyenBay, tuKhoa });
        }

        [Authorize(Policy = AuthPolicies.SanBay)]
        [HttpPost("/Admin/CheckInQuay/FlightGateAction")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FlightGateAction(string maChuyenBay, string trangThaiMoi, string? congRaTau)
        {
            var (ok, msg) = await _flightOps.UpdateOperationalStatusAsync(maChuyenBay, trangThaiMoi, "Cập nhật tại quầy sân bay", congRaTau, null, null,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("CheckInQuay", new { maChuyenBay });
        }
    }
}
