using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class FlightOpsController : Controller
    {
        private readonly string _connStr;
        private readonly IFlightOperationService _ops;
        private readonly IPdfDocumentService _pdf;
        private readonly IAuditService _audit;

        public FlightOpsController(IConfiguration config, IFlightOperationService ops, IPdfDocumentService pdf, IAuditService audit, FlightCatalogService catalog)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _ops = ops;
            _pdf = pdf;
            _audit = audit;
            _catalog = catalog;
        }

        private readonly FlightCatalogService _catalog;

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 1. CÔNG KHAI: TRẠNG THÁI CHUYẾN BAY TRỰC TIẾP (/TrangThaiChuyenBay)
        // =========================================================================
        [HttpGet("/TrangThaiChuyenBay")]
        public IActionResult TrangThaiChuyenBay(string? maChuyenBay = null, DateTime? ngay = null, string? sanBayDi = null, string? sanBayDen = null)
        {
            DateTime filterDate = ngay?.Date ?? DateTime.Today;
            var dt = FlightOperationsQueries.GetFlightStatus(maChuyenBay, filterDate, sanBayDi, sanBayDen);

            ViewBag.ChuyenBays = dt;
            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.Ngay = filterDate.ToString("yyyy-MM-dd");
            ViewBag.SanBayDi = sanBayDi ?? "";
            ViewBag.SanBayDen = sanBayDen ?? "";
            ViewBag.SanBays = FlightOperationsQueries.GetAirports();
            return View();
        }

        // =========================================================================
        // 2. KHÁCH HÀNG CHỌN PHƯƠNG ÁN KHI CHUYẾN BAY HOÃN / HỦY (/SuCo/ChonPhuongAn/{id})
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/SuCo/ChonPhuongAn/{id:int}")]
        public IActionResult ChonPhuongAn(int id)
        {
            var dt = FlightOperationsQueries.GetCustomerIncident(id, User.GetUserId()!);

            if (dt.Rows.Count == 0) return NotFound();
            ViewBag.Info = dt.Rows[0];
            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/SuCo/ChonPhuongAn")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChonPhuongAnPost(int maAnhHuong, string phuongAn)
        {
            var (ok, msg) = await _ops.CustomerChooseIncidentOptionAsync(maAnhHuong, phuongAn, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg;
            else TempData["Error"] = msg;
            return RedirectToAction("ChonPhuongAn", new { id = maAnhHuong });
        }

        // =========================================================================
        // 3. QUẢN LÝ VẬN HÀNH: ĐIỀU HÀNH CHUYẾN BAY & SƠ ĐỒ GANTT (/Admin/VanHanh)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpGet("/Admin/VanHanh")]
        public IActionResult VanHanh(DateTime? ngay = null, string? maMayBay = null)
        {
            DateTime date = ngay?.Date ?? DateTime.Today.AddDays(3);
            var dtFlights = FlightOperationsQueries.GetOperationsFlights(date, maMayBay);

            ViewBag.Ngay = date.ToString("yyyy-MM-dd");
            ViewBag.MaMayBay = maMayBay ?? "";
            ViewBag.Flights = dtFlights;
            ViewBag.Stops = FlightOperationsQueries.GetStops(date);
            ViewBag.TuyenBays = FlightOperationsQueries.GetRoutes();
            ViewBag.MayBays = FlightOperationsQueries.GetAircraft();
            ViewBag.RecentHistory = FlightOperationsQueries.GetRecentHistory();
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/CreateFlight")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateFlight(
            string maChuyenBay, string maTuyenBay, string maMayBay, DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan,
            string? nhaGaDi = "T1", string? nhaGaDen = "T1", string? quayCheckIn = "C01–C06", string? congRaTau = "G12", string? diemDung = null, string? ngay = null, string? locTau = null)
        {
            if (!ModelState.IsValid || !TryParseStops(diemDung, out var stops))
            {
                TempData["Error"] = "Kiểm tra lại lịch bay. Mỗi điểm dừng nhập trên một dòng, theo mẫu DAD 60.";
                return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay = locTau });
            }
            var (ok, msg) = await _ops.CreateFlightAsync(maChuyenBay, maTuyenBay, maMayBay, ngayGioBay, ngayGioDenDK, giaVeCoBan,
                nhaGaDi ?? "T1", nhaGaDen ?? "T1", quayCheckIn, congRaTau, User.GetUserId()!, User.GetDisplayName(), ClientIp(), stops);
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay = ngay ?? ngayGioBay.ToString("yyyy-MM-dd"), maMayBay = locTau });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/SaveStops")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStops(string maChuyenBay, string? diemDung, string? ngay, string? maMayBay)
        {
            if (!TryParseStops(diemDung, out var stops))
            {
                TempData["Error"] = "Nhập mỗi điểm dừng trên một dòng, theo mẫu DAD 60.";
                return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay });
            }
            var (ok, msg) = await _ops.SaveStopsAsync(maChuyenBay, stops, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/EditFlight")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditFlight(string maChuyenBay, string maTuyenBay, string maMayBay,
            DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan, string? diemDung, string? ngay, string? locTau)
        {
            if (!ModelState.IsValid || !TryParseStops(diemDung, out var stops))
            {
                TempData["Error"] = "Kiểm tra dữ liệu lịch bay và điểm dừng.";
                return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay = locTau });
            }
            var (ok, msg) = await _ops.EditFlightAsync(maChuyenBay, maTuyenBay, maMayBay, ngayGioBay, ngayGioDenDK,
                giaVeCoBan, stops, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay = locTau });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/DeleteFlight")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteFlight(string maChuyenBay, string? ngay, string? maMayBay, string? returnUrl)
        {
            var (ok, msg) = await _ops.DeleteUnusedFlightAsync(maChuyenBay, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(VanHanh), new { ngay, maMayBay });
        }

        internal static bool TryParseStops(string? input, out List<(string Airport, int Minutes)> stops)
        {
            stops = [];
            foreach (var line in (input ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 2 || !int.TryParse(fields[1], out int minutes)) return false;
                stops.Add((fields[0].ToUpperInvariant(), minutes));
            }
            return true;
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/CloneWeekly")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CloneWeekly(string sourceMaCB, int soTuan = 4, string? ngay = null, string? maMayBay = null)
        {
            var (ok, msg) = await _ops.CloneFlightWeeklyAsync(sourceMaCB, soTuan, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg; else TempData["Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/VanHanh/UpdateStatus")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(string maChuyenBay, string trangThaiMoi, string? lyDo, string? congRaTau, string? quayCheckIn, string? bangChuyen, string? ngay, string? maMayBay)
        {
            var (ok, msg) = await _ops.UpdateOperationalStatusAsync(maChuyenBay, trangThaiMoi, lyDo, congRaTau, quayCheckIn, bangChuyen,
                User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg; else TempData["Error"] = msg;
            return RedirectToAction(nameof(VanHanh), new { ngay, maMayBay });
        }

        // =========================================================================
        // 4. QUẢN LÝ SỰ CỐ CHUYẾN BAY (/Admin/SuCo)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpGet("/Admin/SuCo")]
        public IActionResult SuCo(int? maSuCo = null)
        {
            ViewBag.SuCos = FlightOperationsQueries.GetIncidents();

            ViewBag.ChuyenBays = FlightOperationsQueries.GetIncidentFlights();

            if (maSuCo.HasValue)
            {
                ViewBag.SelectedMaSuCo = maSuCo.Value;
                ViewBag.KhachAnhHuong = FlightOperationsQueries.GetAffectedCustomers(maSuCo.Value);
            }
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/SuCo/Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateIncident(string maChuyenBay, string loaiSuCo, DateTime? gioBayMoi, string lyDo)
        {
            var res = await _ops.CreateFlightIncidentAsync(maChuyenBay, loaiSuCo, gioBayMoi, lyDo, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (res.Ok) TempData["Success"] = res.Message; else TempData["Error"] = res.Message;
            return RedirectToAction("SuCo", res.MaSuCo > 0 ? new { maSuCo = res.MaSuCo } : null);
        }

        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpGet("/Admin/SuCo/NoticePdf/{maSuCo:int}")]
        public async Task<IActionResult> NoticePdf(int maSuCo)
        {
            var dt = FlightOperationsQueries.GetIncidentNotice(maSuCo);
            if (dt.Rows.Count == 0) return NotFound();
            DataRow sc = dt.Rows[0];

            var dtPax = FlightOperationsQueries.GetNoticePassengers(maSuCo);

            var rows = new List<List<string>>();
            foreach (DataRow r in dtPax.Rows)
                rows.Add(new List<string> { r["MaVe"].ToString()!, r["MaDatCho"].ToString()!, r["TenHanhKhach"].ToString()!, r["TenHangGhe"].ToString()!, r["PhuongAnChon"].ToString()!, r["TrangThai"].ToString()! });

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "SU_CO_CHUYEN_BAY",
                MaThamChieu = $"SC-{maSuCo}",
                TieuDe = "PHIẾU THÔNG BÁO THAY ĐỔI LỊCH BAY / SỰ CỐ VẬN HÀNH",
                PhuDe = $"Chuyến bay {sc["MaChuyenBay"]} ({sc["MaTuyenBay"]})",
                NguoiLap = $"{sc["TenNV"]} ({sc["MaNVTao"]})",
                NguoiDuyet = "Trung tâm Điều hành Khai thác Bay (OCC) SkyVN Air",
                NguoiNhan = $"Hành khách bị ảnh hưởng ({rows.Count} vé)",
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã sự cố", $"SC-{maSuCo}"),
                    ("Chuyến bay / Tuyến", $"{sc["MaChuyenBay"]} ({sc["MaTuyenBay"]})"),
                    ("Loại sự cố", sc["LoaiSuCo"].ToString()!),
                    ("Giờ khởi hành cũ", Convert.ToDateTime(sc["GioBayCu"]).ToString("HH:mm dd/MM/yyyy")),
                    ("Giờ khởi hành mới", sc["GioBayMoi"] == DBNull.Value ? "Hủy chuyến" : Convert.ToDateTime(sc["GioBayMoi"]).ToString("HH:mm dd/MM/yyyy")),
                    ("Lý do", sc["LyDo"].ToString()!)
                },
                TableHeaders = new() { "Mã vé", "PNR", "Hành khách", "Hạng ghế", "Phương án chọn", "Trạng thái" },
                TableRows = rows,
                GhiChuChanTrang = new()
                {
                    "Hành khách bị ảnh hưởng được miễn 100% phí đổi chuyến hoặc hoàn tiền 100% không tính phí phạt.",
                    "Quý khách có thể sử dụng phiếu này để xác nhận trễ/hủy chuyến với cơ quan, đơn vị hoặc bảo hiểm du lịch."
                }
            };

            var (bytes, _) = await _pdf.GenerateAsync(model);
            return File(bytes, "application/pdf", $"ThongBaoSuCo_{sc["MaChuyenBay"]}_SC{maSuCo}.pdf");
        }

        // =========================================================================
        // 5. CRUD 10 DANH MỤC HỆ THỐNG + SINH SƠ ĐỒ GHẾ TỰ ĐỘNG (/Admin/DanhMuc)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpGet("/Admin/DanhMuc")]
        public async Task<IActionResult> DanhMuc([FromServices] IPricingService pricing, string tab = "sanbay")
        {
            ViewBag.Tab = tab;
            var entries = _catalog.GetCatalog();
            ViewBag.ExchangeFee = await pricing.GetExchangeFeeAsync();
            ViewBag.SanBays = entries.SanBays;
            ViewBag.TuyenBays = entries.TuyenBays;
            ViewBag.Hangs = entries.Hangs;
            ViewBag.MayBays = entries.MayBays;
            ViewBag.HangGhes = entries.HangGhes;
            ViewBag.GoiGias = entries.GoiGias;
            ViewBag.DichVus = entries.DichVus;
            ViewBag.ThuePhis = entries.ThuePhis;
            ViewBag.CauHinhs = entries.CauHinhs;
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveSanBay")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveSanBay(string maSanBay, string tenSanBay, string thanhPho, string quocGia, string khuVuc, string? moTaDiemDen)
        {
            string code = maSanBay.Trim().ToUpperInvariant();
            _catalog.SaveSanBay(code, tenSanBay, thanhPho, quocGia, khuVuc, moTaDiemDen);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_SANBAY", "SanBay", code, null, new { tenSanBay, thanhPho }, ClientIp());
            TempData["Success"] = $"Đã lưu sân bay {code}.";
            return RedirectToAction("DanhMuc", new { tab = "sanbay" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveTuyenBay")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveTuyenBay(string maSanBayDi, string maSanBayDen, decimal khoangCachKm)
        {
            string di = maSanBayDi.Trim().ToUpperInvariant();
            string den = maSanBayDen.Trim().ToUpperInvariant();
            if (di == den) { TempData["Error"] = "Sân bay đi và đến phải khác nhau."; return RedirectToAction("DanhMuc", new { tab = "tuyenbay" }); }
            string maTB = $"{di}-{den}";
            _catalog.SaveTuyenBay(maTB, di, den, khoangCachKm);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_TUYENBAY", "TuyenBay", maTB, null, new { khoangCachKm }, ClientIp());
            TempData["Success"] = $"Đã lưu tuyến bay {maTB}.";
            return RedirectToAction("DanhMuc", new { tab = "tuyenbay" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveMayBay")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveMayBay(string maMayBay, string tenMayBay, string maHang, string trangThai)
        {
            string code = maMayBay.Trim().ToUpperInvariant();
            _catalog.SaveMayBay(code, tenMayBay, maHang, trangThai);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_MAYBAY", "MayBay", code, null, new { tenMayBay, maHang, trangThai }, ClientIp());
            TempData["Success"] = $"Đã lưu tàu bay {code}.";
            return RedirectToAction("DanhMuc", new { tab = "maybay" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/GenerateSeatMap")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateSeatMap(string maMayBay, int soHang = 14, string cauHinh = "3-3", int soHangThuongGia = 2, int hangThoatHiem = 8)
        {
            var (ok, msg) = await _ops.GenerateSeatMapAsync(maMayBay, soHang, cauHinh, soHangThuongGia, hangThoatHiem, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            if (ok) TempData["Success"] = msg; else TempData["Error"] = msg;
            return RedirectToAction("DanhMuc", new { tab = "maybay" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/DanhMuc/SaveHeSoHangGhe")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveHeSoHangGhe(string maHangGhe, string? heSo)
        {
            if (maHangGhe is not ("ECO" or "BUS" or "FIR")
                || !decimal.TryParse(heSo?.Replace(',', '.'), System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out decimal factor)
                || factor is < 1 or > 10 || decimal.Round(factor, 2) != factor)
            {
                TempData["Error"] = "Hệ số giá phải từ 1 đến 10, tối đa hai chữ số thập phân.";
                return RedirectToAction(nameof(DanhMuc), new { tab = "goigia" });
            }

            _catalog.SaveHeSoHangGhe(maHangGhe, factor);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "UPDATE_FARE_FACTOR", "HangGhe", maHangGhe,
                null, new { HeSoGia = factor }, ClientIp());
            TempData["Success"] = $"Đã cập nhật hệ số hạng {maHangGhe}.";
            return RedirectToAction(nameof(DanhMuc), new { tab = "goigia" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveGoiGia")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveGoiGia(string maGoi, string tenGoi, string maHangGhe, int hanhLyXachTayKg, int hanhLyKyGuiKg, bool choPhepDoi, bool choPhepHoan, decimal phanTramHoanToiDa, decimal heSoGia, string? moTa, [FromServices] IPricingService pricing)
        {
            decimal phiDoi = await pricing.GetExchangeFeeAsync();
            string code = maGoi.Trim().ToUpperInvariant();
            _catalog.SaveGoiGia(code, tenGoi, maHangGhe, hanhLyXachTayKg, hanhLyKyGuiKg, choPhepDoi, choPhepHoan, phanTramHoanToiDa, heSoGia, moTa, phiDoi);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_GOIGIA", "GoiGia", code, null, new { tenGoi, heSoGia, phiDoi }, ClientIp());
            TempData["Success"] = $"Đã lưu gói giá {code}.";
            return RedirectToAction("DanhMuc", new { tab = "goigia" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/DanhMuc/SaveThuePhi")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveThuePhi(int maCauHinh, decimal soTien, string? ghiChu)
        {
            _catalog.SaveThuePhi(maCauHinh, soTien, ghiChu);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "UPDATE_TAX_CONFIG", "CauHinhThuePhi", maCauHinh.ToString(), null, new { soTien, ghiChu }, ClientIp());
            TempData["Success"] = "Đã cập nhật biểu thuế & phí sân bay!";
            return RedirectToAction("DanhMuc", new { tab = "thuephi" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/DanhMuc/SaveDichVu")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDichVu(string maDV, string tenDV, string loaiDV, decimal donGia, int gioiHanGio, string? moTa)
        {
            string code = maDV.Trim().ToUpperInvariant();
            _catalog.SaveDichVu(code, tenDV, loaiDV, donGia, gioiHanGio, moTa);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_DICHVU", "DichVuBoSung", code, null, new { tenDV, donGia }, ClientIp());
            TempData["Success"] = $"Đã lưu dịch vụ {code}.";
            return RedirectToAction("DanhMuc", new { tab = "dichvu" });
        }
    }
}
