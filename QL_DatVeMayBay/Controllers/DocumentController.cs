using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class DocumentController : Controller
    {
        private readonly string _connStr;
        private readonly InvoiceDocumentService _invoices;
        private readonly IBookingService _bookingService;
        private readonly IPdfDocumentService _pdfService;
        private readonly ITimelineService _timelineService;
        private readonly IAuditService _audit;

        public DocumentController(
            IConfiguration config,
            IBookingService bookingService,
            IPdfDocumentService pdfService,
            ITimelineService timelineService,
            IAuditService audit,
            InvoiceDocumentService invoices)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
            _pdfService = pdfService;
            _timelineService = timelineService;
            _audit = audit;
            _invoices = invoices;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [Authorize]
        [HttpGet("/Booking/Invoice")]
        public async Task<IActionResult> Invoice(string maDatCho, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            var data = await _invoices.LoadAsync(maDatCho);
            if (data == null) return NotFound();
            var invoice = data.Invoice;
            if (pdf || (!invoice.IsNull("DaXuatHoaDon") && Convert.ToBoolean(invoice["DaXuatHoaDon"])))
                return await RenderInvoiceAsync(data, maDatCho, pdf);

            return await BuildInvoiceViewAsync(maDatCho, invoice.Field<string>("LoaiHoaDonVAT") ?? "Cá nhân",
                invoice.Field<string>("TenCongTyVAT"), invoice.Field<string>("MaSoThueVAT"),
                invoice.Field<string>("DiaChiCongTyVAT"), invoice.Field<string>("EmailNhanHoaDon"));
        }

        [Authorize]
        [HttpPost("/Booking/RequestVatInvoice")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestVatInvoice(string maDatCho, string loaiHoaDonVAT, string? tenCongTyVAT, string? maSoThueVAT, string? diaChiCongTyVAT, string? emailNhanHoaDon)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            if (loaiHoaDonVAT == "Doanh nghiệp")
            {
                if (string.IsNullOrWhiteSpace(tenCongTyVAT) || !VietnameseCurrencyHelper.IsValidTaxCode(maSoThueVAT))
                {
                    TempData["Error"] = "Xuất hóa đơn doanh nghiệp bắt buộc nhập Tên công ty và Mã số thuế hợp lệ (10 hoặc 13 chữ số).";
                    return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
                }
            }
            return await BuildInvoiceViewAsync(maDatCho, loaiHoaDonVAT, tenCongTyVAT, maSoThueVAT, diaChiCongTyVAT, emailNhanHoaDon);
        }

        [Authorize]
        [HttpGet("/Booking/ExportETicketPdf")]
        public async Task<IActionResult> ExportETicketPdf(string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            var don = await _bookingService.GetBookingHeaderDictAsync(pnr);
            if (don == null) return NotFound();

            string trangThaiDon = don["TrangThaiDonHang"]?.ToString() ?? "";
            if (trangThaiDon is "Đã hủy" or "Hết hạn giữ chỗ")
            {
                TempData["Error"] = $"Đơn đặt chỗ {pnr} đã bị hủy hoặc hết hạn — không còn hiệu lực in Vé điện tử (E-Ticket).";
                return RedirectToAction("MyBookings", "BookingLookup");
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            var rows = new List<List<string>>();
            using (var cmd = new SqlCommand(@"
                SELECT MaVe, TenHanhKhach, LoaiHanhKhach, MaChuyenBay, MaSanBayDi, MaSanBayDen, NgayGioBay, SoGhe, TenHangGhe, TrangThaiVe
                FROM vw_ChiTietVeVaHanhKhach
                WHERE MaDatCho = @Ma AND TrangThaiVe NOT IN (N'Đã hủy', N'Đã đổi')
                ORDER BY HuongBay, ThuTuChang;", conn))
            {
                cmd.Parameters.AddWithValue("@Ma", pnr);
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    rows.Add(new List<string>
                    {
                        rd.GetString(0),
                        $"{rd.GetString(1)} ({rd.GetString(2)})",
                        $"{rd.GetString(3)}: {rd.GetString(4)}→{rd.GetString(5)}",
                        rd.GetDateTime(6).ToString("HH:mm dd/MM/yyyy"),
                        $"{rd.GetString(7)} / {rd.GetString(8)}",
                        rd.GetString(9)
                    });
                }
            }

            if (rows.Count == 0)
            {
                TempData["Error"] = $"Tất cả vé trong đơn {pnr} đã bị hủy hoặc không còn hiệu lực — không thể in Vé điện tử.";
                return RedirectToAction("MyBookings", "BookingLookup");
            }

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "E_TICKET",
                MaThamChieu = pnr,
                TieuDe = "VÉ ĐIỆN TỬ & XÁC NHẬN HÀNH TRÌNH (E-TICKET)",
                PhuDe = $"Mã đặt chỗ PNR: {pnr}",
                NguoiLap = User.IsStaff() ? $"{User.GetDisplayName()} ({User.GetUserId()})" : "Phòng Vé Điện Tử SkyVN Air",
                NguoiDuyet = don["TrangThaiDonHang"].ToString() == "Đã thanh toán" ? "Bộ phận Kế toán / Đối soát SkyVN" : "Chưa thanh toán",
                NguoiNhan = don["TenKH"].ToString(),
                TongTien = Convert.ToDecimal(don["TongTienSauGiam"]) + Convert.ToDecimal(don["TienDichVuThem"]),
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã đặt chỗ (PNR)", pnr),
                    ("Khách hàng", $"{don["TenKH"]} ({don["SDT"]})"),
                    ("Loại hành trình", don["LoaiHanhTrinh"].ToString()!),
                    ("Trạng thái đơn", don["TrangThaiDonHang"].ToString()!),
                    ("Ngày đặt", Convert.ToDateTime(don["NgayDat"]).ToString("HH:mm dd/MM/yyyy")),
                    ("Mã hóa đơn", string.IsNullOrEmpty(don["MaHD"].ToString()) ? "Chưa xuất" : don["MaHD"].ToString()!)
                },
                TableHeaders = new() { "Mã vé", "Hành khách", "Chuyến bay", "Khởi hành", "Ghế / Hạng", "Trạng thái" },
                TableRows = rows,
                GhiChuChanTrang = new()
                {
                    "Hành khách vui lòng mang giấy tờ tùy thân bản gốc (CCCD/Hộ chiếu) khi làm thủ tục tại sân bay.",
                    "Quầy thủ tục đóng trước giờ bay 40 phút đối với chuyến bay nội địa."
                }
            };

            var (bytes, _) = await _pdfService.GenerateAsync(model);
            return File(bytes, "application/pdf", $"ETicket_{pnr}.pdf");
        }

        [Authorize]
        [HttpGet("/Booking/BoardingPassPdf")]
        public async Task<IActionResult> BoardingPassPdf(string maVe)
        {
            if (string.IsNullOrWhiteSpace(maVe)) return NotFound();
            if (!await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            var dt = new DataTable();
            using (var da = new SqlDataAdapter(@"
                SELECT TOP 1 v.*, cb.CongRaTau, h.TenHangHangKhong AS HangBay
                FROM vw_ChiTietVeVaHanhKhach v
                JOIN ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                JOIN HangHangKhong h ON cb.MaHangHangKhong = h.MaHangHangKhong
                WHERE v.MaVe = @MaVe;", conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@MaVe", maVe.Trim().ToUpperInvariant());
                da.Fill(dt);
            }
            if (dt.Rows.Count == 0) return NotFound();
            DataRow v = dt.Rows[0];
            string st = v["TrangThaiVe"].ToString() ?? "";
            if (st != "Đã Check-in")
            {
                TempData["Error"] = st is "Đã hủy" or "Đã đổi"
                    ? $"Vé {maVe} đã chuyển sang trạng thái '{st}' và không còn hiệu lực in Thẻ lên máy bay."
                    : "Chỉ xuất Thẻ lên máy bay (Boarding Pass) sau khi hành khách đã làm thủ tục tại quầy sân bay.";
                return RedirectToAction("MyBookings", "BookingLookup");
            }

            DateTime gioBay = Convert.ToDateTime(v["NgayGioBay"]);
            var bpModel = new PdfDocumentModel
            {
                LoaiChungTu = "BOARDING_PASS",
                MaThamChieu = v["MaVe"].ToString()!,
                TieuDe = "THẺ LÊN MÁY BAY (BOARDING PASS)",
                PhuDe = $"Chuyến bay {v["MaChuyenBay"]} • {v["MaSanBayDi"]} → {v["MaSanBayDen"]}",
                NguoiLap = User.IsStaff() ? $"{User.GetDisplayName()} ({User.GetUserId()})" : "Quầy thủ tục sân bay SkyVN Air",
                NguoiDuyet = "Bộ phận Kiểm soát An ninh & Cổng lên tàu",
                NguoiNhan = v["TenHanhKhach"].ToString(),
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã đặt chỗ (PNR)", v["MaDatCho"].ToString()!),
                    ("Mã vé điện tử", v["MaVe"].ToString()!),
                    ("Hành khách", $"{v["TenHanhKhach"]} ({v["LoaiHanhKhach"]})"),
                    ("Giấy tờ tùy thân", $"{v["LoaiGiayTo"]}: {v["SoGiayTo"]}"),
                    ("Chuyến bay / Hãng", $"{v["MaChuyenBay"]} — {v["HangBay"]}"),
                    ("Hành trình", $"{v["ThanhPhoDi"]} ({v["MaSanBayDi"]}) → {v["ThanhPhoDen"]} ({v["MaSanBayDen"]})"),
                    ("Giờ khởi hành", gioBay.ToString("HH:mm dd/MM/yyyy")),
                    ("Giờ lên tàu (Boarding)", gioBay.AddMinutes(-30).ToString("HH:mm dd/MM/yyyy")),
                    ("Cửa lên máy bay", v["CongRaTau"] == DBNull.Value ? "Chưa công bố" : v["CongRaTau"].ToString()!),
                    ("Số ghế / Hạng", $"{v["SoGhe"]} ({v["TenHangGhe"]})")
                },
                GhiChuChanTrang = new()
                {
                    "Vui lòng có mặt tại cửa khởi hành tối thiểu 30 phút trước giờ bay.",
                    "Cửa khởi hành đóng trước giờ bay 15 phút. Hành khách mang theo bản gốc CCCD/Hộ chiếu khớp thông tin trên thẻ."
                }
            };

            var (bytes, _) = await _pdfService.GenerateAsync(bpModel);
            return File(bytes, "application/pdf", $"BoardingPass_{maVe}.pdf");
        }

        [Authorize]
        [HttpGet("/Booking/ItineraryForm")]
        public async Task<IActionResult> ItineraryForm(string maDatCho, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return NotFound();
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();

            string pnr = maDatCho.Trim().ToUpperInvariant();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var dtDon = new DataTable();
            using (var da = new SqlDataAdapter(@"
                SELECT v.*, pdc.MaKM, pdc.GhiChu, kh.CCCD, kh.LoaiKhachHang, kh.DiaChi
                FROM vw_LichSuDatVeKhachHang v
                JOIN PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                JOIN KhachHang kh ON v.MaKH = kh.MaKH
                WHERE v.MaDatCho = @Ma;", conn))
            {
                da.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                da.Fill(dtDon);
            }
            if (dtDon.Rows.Count == 0) return NotFound();
            ViewBag.DonDatCho = dtDon.Rows[0];

            var dtVe = new DataTable();
            using (var daVe = new SqlDataAdapter(@"
                SELECT v.*, mb.MaMayBay, mb.TenMayBay
                FROM vw_ChiTietVeVaHanhKhach v
                JOIN ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                JOIN MayBay mb ON cb.MaMayBay = mb.MaMayBay
                WHERE v.MaDatCho = @Ma ORDER BY v.HuongBay, v.ThuTuChang, v.MaVe;", conn))
            {
                daVe.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daVe.Fill(dtVe);
            }
            ViewBag.DanhSachVe = dtVe;

            var dtDV = new DataTable();
            using (var daDV = new SqlDataAdapter(@"
                SELECT dv.TenDV, dv.LoaiDV, ct.SoLuong, ct.ThanhTien, ct.TrangThaiThanhToan, v.TenHanhKhach, v.MaChuyenBay
                FROM ChiTietDichVuDatVe ct JOIN DichVuBoSung dv ON ct.MaDV = dv.MaDV
                LEFT JOIN dbo.VeMayBay v ON v.MaVe = ct.MaVe WHERE ct.MaDatCho = @Ma;", conn))
            {
                daDV.SelectCommand.Parameters.AddWithValue("@Ma", pnr);
                daDV.Fill(dtDV);
            }
            ViewBag.DanhSachDichVu = dtDV;
            if (pdf)
            {
                var row = dtDon.Rows[0];
                var model = Document("PNR_ITINERARY", pnr, "BM1 · Phiếu xác nhận đặt chỗ và lịch trình bay");
                model.NguoiNhan = row["NguoiLienHe"].ToString();
                model.ThongTinChung = [("Mã đặt chỗ", pnr), ("Trạng thái", Text(row, "TrangThaiDonHang")),
                    ("Vé sau giảm", Money(row, "TongTienSauGiam"))];
                model.TableHeaders = ["Mã vé", "Hành khách", "Chuyến / tuyến", "Giờ bay", "Ghế", "Trạng thái"];
                model.TableRows = dtVe.AsEnumerable().Select(v => new List<string> {
                    Text(v,"MaVe"), Text(v,"TenHanhKhach"), $"{v["MaChuyenBay"]} · {v["MaSanBayDi"]} → {v["MaSanBayDen"]}",
                    Date(v,"NgayGioBay"), Text(v,"SoGhe"), Text(v,"TrangThaiVe") }).ToList();
                foreach (DataRow d in dtDV.Rows)
                    model.GhiChuChanTrang.Add($"{d["TenDV"]} · {(d.IsNull("TenHanhKhach") ? "Cả đơn" : d["TenHanhKhach"])} · {d["MaChuyenBay"]} · {Money(d,"ThanhTien")} · {d["TrangThaiThanhToan"]}");
                return await DownloadDocumentAsync(model, "BM1");
            }
            return View("~/Views/Booking/ItineraryForm.cshtml");
        }

        [Authorize]
        [HttpGet("/Booking/CancellationForm")]
        public async Task<IActionResult> CancellationForm(string? maVe, int? maYeuCau, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maVe) && !maYeuCau.HasValue) return NotFound();
            if (!string.IsNullOrWhiteSpace(maVe) && !await _bookingService.CanAccessTicketAsync(User, maVe, ClientIp())) return Forbid();
            if (maYeuCau.HasValue && !await _bookingService.CanAccessRequestAsync(User, maYeuCau.Value, ClientIp())) return Forbid();

            var dt = await _invoices.LoadCancellationAsync(maVe, maYeuCau);
            if (dt.Rows.Count == 0)
            {
                TempData["Error"] = "Không tìm thấy phiếu yêu cầu hủy vé cho vé này.";
                return RedirectToAction("Lookup", "BookingLookup");
            }

            var refund = dt.Rows[0];
            if (pdf)
            {
                var model = Document("PHIEU_HUY_VE", Text(refund,"MaYeuCau"), "BM4 · Phiếu yêu cầu hủy vé và hoàn tiền");
                model.NguoiNhan = Text(refund,"TenHanhKhach");
                model.ThongTinChung = [("Mã đặt chỗ / vé", $"{refund["MaDatCho"]} / {refund["MaVe"]}"),
                    ("Chuyến và giờ bay", $"{refund["MaChuyenBay"]} · {Date(refund,"NgayGioBay")}"),
                    ("Trạng thái yêu cầu", Text(refund,"TrangThaiYeuCau")), ("Giá gốc", Money(refund,"SoTienGoc")),
                    ("Phí hủy", Money(refund,"PhiPhat")), ("Tỷ lệ hoàn", $"{refund["PhanTramHoan"]}%"),
                    ("Số tiền hoàn", Money(refund,"SoTienHoan")), ("Trạng thái chi", Text(refund,"TrangThaiChi")),
                    ("Ngày chi", Date(refund,"NgayChi")), ("Nhân viên", Text(refund,"TenNVXuLy")), ("Lý do", Text(refund,"LyDo"))];
                return await DownloadDocumentAsync(model, "BM4");
            }
            ViewBag.PhieuHuy = refund;
            ViewBag.Timeline = await _timelineService.GetAsync("HUY_DOI_VE", dt.Rows[0]["MaYeuCau"].ToString()!, chiCongKhai: !User.IsStaff());
            return View("~/Views/Booking/CancellationForm.cshtml");
        }

        [Authorize]
        [HttpGet("/Booking/ExchangeForm")]
        public async Task<IActionResult> ExchangeForm(string? maVeCu, int? maYeuCau, bool pdf = false)
        {
            if (string.IsNullOrWhiteSpace(maVeCu) && !maYeuCau.HasValue) return NotFound();
            if (!string.IsNullOrWhiteSpace(maVeCu) && !await _bookingService.CanAccessTicketAsync(User, maVeCu, ClientIp())) return Forbid();
            if (maYeuCau.HasValue && !await _bookingService.CanAccessRequestAsync(User, maYeuCau.Value, ClientIp())) return Forbid();

            var dt = await _invoices.LoadExchangeAsync(maVeCu, maYeuCau);
            if (dt.Rows.Count == 0)
            {
                TempData["Error"] = "Không tìm thấy phiếu xác nhận đổi vé cho vé này.";
                return RedirectToAction("Lookup", "BookingLookup");
            }

            var change = dt.Rows[0];
            decimal totalDue = Convert.ToDecimal(change["PhiChenhLech"]) + Convert.ToDecimal(change["PhiDoi"]);
            ViewBag.ExchangeTotal = totalDue;
            if (pdf)
            {
                bool issued = Text(change,"TrangThaiYeuCau") == "Đã hoàn tất";
                var model = Document("PHIEU_DOI_VE", Text(change,"MaYeuCau"), "BM5 · Phiếu yêu cầu đổi vé");
                model.NguoiNhan = Text(change,"TenHanhKhach");
                model.ThongTinChung = [("Mã đặt chỗ", Text(change,"MaDatCho")), ("Trạng thái", Text(change,"TrangThaiYeuCau")),
                    ("Chênh lệch giá", Money(change,"PhiChenhLech")), ("Phí đổi", Money(change,"PhiDoi")),
                    ("Tổng thu thêm", $"{totalDue:N0} VNĐ"),
                    ("Mã vé cũ", Text(change,"MaVeCu")), ("Mã vé mới", Text(change,"MaVeMoi"))];
                model.TableHeaders = ["Vé", "Mã vé", "Chuyến", "Giờ bay", "Ghế", "Giá"];
                model.TableRows = [
                    ["Cũ",Text(change,"MaVeCu"),Text(change,"MaCBCu"),Date(change,"GioBayCu"),Text(change,"SoGheCu"),Money(change,"GiaVeCu")],
                    [issued ? "Mới" : "Dự kiến",Text(change,"MaVeMoi"),Text(change,"MaCBMoi"),Date(change,"GioBayMoi"),
                        Text(change,"SoGheMoi"),Money(change,"GiaVeMoi")]
                ];
                return await DownloadDocumentAsync(model, "BM5");
            }
            ViewBag.PhieuDoi = change;
            ViewBag.Timeline = await _timelineService.GetAsync("HUY_DOI_VE", dt.Rows[0]["MaYeuCau"].ToString()!, chiCongKhai: !User.IsStaff());
            return View("~/Views/Booking/ExchangeForm.cshtml");
        }

        private async Task<IActionResult> BuildInvoiceViewAsync(
            string maDatCho, string loaiHoaDonVAT, string? tenCongTyVAT, string? maSoThueVAT, string? diaChiCongTyVAT, string? emailNhanHoaDon)
        {
            try
            {
                await _invoices.IssueAsync(maDatCho, loaiHoaDonVAT, tenCongTyVAT, maSoThueVAT, diaChiCongTyVAT, emailNhanHoaDon);

                await _audit.LogAsync(User.GetUserType() ?? "KH", User.GetUserId(), User.GetDisplayName(),
                    "REQUEST_VAT_INVOICE", "HoaDon", maDatCho, null, new { loaiHoaDonVAT, maSoThueVAT }, ClientIp());

                return await LoadInvoiceViewDataAsync(maDatCho);
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Message;
                return RedirectToAction("Lookup", "BookingLookup", new { maDatCho });
            }
        }

        private async Task<IActionResult> LoadInvoiceViewDataAsync(string maDatCho, bool pdf = false)
        {
            var data = await _invoices.LoadAsync(maDatCho);
            return data == null ? NotFound() : await RenderInvoiceAsync(data, maDatCho, pdf);
        }

        private async Task<IActionResult> RenderInvoiceAsync(InvoiceDocumentData data, string maDatCho, bool pdf)
        {
            ViewBag.HoaDon = data.Invoice;
            ViewBag.DanhSachVe = data.Tickets;
            ViewBag.DanhSachDichVu = data.Addons;

            if (pdf)
            {
                var hd = data.Invoice;
                var model = Document("HOA_DON_VAT", Text(hd,"MaHD"), "BM3 · Hóa đơn GTGT điện tử mô phỏng");
                model.NguoiNhan = hd.IsNull("TenCongTyVAT") ? Text(hd,"TenKH") : Text(hd,"TenCongTyVAT");
                model.TongTien = Convert.ToDecimal(hd["TongTien"]);
                decimal? tax = InvoiceTax.VatIncluded(model.TongTien.Value, hd["ThueSuatGTGT"]);
                model.ThongTinChung = [("Ký hiệu", "SKY/26E"), ("Mã hóa đơn", Text(hd,"MaHD")), ("PNR", maDatCho),
                    ("Ngày thanh toán", Date(hd,"NgayThanhToan")), ("Phương thức", Text(hd,"PhuongThuc")),
                    ("Trạng thái", Text(hd,"TrangThai")), ("Tiền vé sau giảm", Money(hd,"TienVe")),
                    ("Dịch vụ đã thanh toán", Money(hd,"TienDichVu")), ("Tổng thanh toán", Money(hd,"TongTien"))];
                if (!hd.IsNull("MaSoThueVAT")) model.ThongTinChung.Add(("Mã số thuế", Text(hd,"MaSoThueVAT")));
                if (tax.HasValue)
                {
                    model.ThongTinChung.Add(("Trước GTGT", $"{model.TongTien.Value - tax.Value:N0} VNĐ"));
                    model.ThongTinChung.Add(($"GTGT mô phỏng {hd["ThueSuatGTGT"]:0.##}%", $"{tax.Value:N0} VNĐ"));
                }
                else
                    model.GhiChuChanTrang.Add("Hóa đơn cũ chưa ghi thuế suất GTGT mô phỏng.");
                model.GhiChuChanTrang.Add("Chứng từ mô phỏng phục vụ đồ án.");
                return await DownloadDocumentAsync(model, "BM3");
            }
            return View("~/Views/Booking/Invoice.cshtml");
        }

        private PdfDocumentModel Document(string type, string reference, string title) => new()
        {
            LoaiChungTu = type, MaThamChieu = reference, TieuDe = title,
            BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}", NguoiLap = "SkyVN Air"
        };

        private async Task<IActionResult> DownloadDocumentAsync(PdfDocumentModel model, string form)
        {
            var (bytes, _) = await _pdfService.GenerateAsync(model);
            return File(bytes, "application/pdf", $"{form}_{model.MaThamChieu}.pdf");
        }

        private static string Text(DataRow r, string column) => r.IsNull(column) ? "—" : r[column].ToString()!;

        private static string Date(DataRow r, string column) => r.IsNull(column) ? "—" : Convert.ToDateTime(r[column]).ToString("dd/MM/yyyy HH:mm");

        private static string Money(DataRow r, string column) => r.IsNull(column) ? "—" : $"{Convert.ToDecimal(r[column]):N0} VNĐ";
    }
}
