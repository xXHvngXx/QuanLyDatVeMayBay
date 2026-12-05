using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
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

        public FlightOpsController(IConfiguration config, IFlightOperationService ops, IPdfDocumentService pdf, IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _ops = ops;
            _pdf = pdf;
            _audit = audit;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 1. CÔNG KHAI: TRẠNG THÁI CHUYẾN BAY TRỰC TIẾP (/TrangThaiChuyenBay)
        // =========================================================================
        [HttpGet("/TrangThaiChuyenBay")]
        public IActionResult TrangThaiChuyenBay(string? maChuyenBay = null, DateTime? ngay = null, string? sanBayDi = null, string? sanBayDen = null)
        {
            DateTime filterDate = ngay?.Date ?? DateTime.Today;
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 80 *
                FROM dbo.vw_DanhSachChuyenBayChiTiet
                WHERE (@Ma IS NULL OR @Ma = '' OR MaChuyenBay LIKE '%' + @Ma + '%')
                  AND (@Di IS NULL OR @Di = '' OR MaSanBayDi = @Di)
                  AND (@Den IS NULL OR @Den = '' OR MaSanBayDen = @Den)
                  AND (@HasMa = 1 OR CAST(NgayGioBay AS date) = @Ngay)
                ORDER BY NgayGioBay ASC;",
                CommandType.Text,
                new SqlParameter("@Ma", string.IsNullOrWhiteSpace(maChuyenBay) ? DBNull.Value : maChuyenBay.Trim().ToUpperInvariant()),
                new SqlParameter("@Di", string.IsNullOrWhiteSpace(sanBayDi) ? DBNull.Value : sanBayDi.Trim().ToUpperInvariant()),
                new SqlParameter("@Den", string.IsNullOrWhiteSpace(sanBayDen) ? DBNull.Value : sanBayDen.Trim().ToUpperInvariant()),
                new SqlParameter("@HasMa", string.IsNullOrWhiteSpace(maChuyenBay) ? 0 : 1),
                new SqlParameter("@Ngay", filterDate));

            ViewBag.ChuyenBays = dt;
            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.Ngay = filterDate.ToString("yyyy-MM-dd");
            ViewBag.SanBayDi = sanBayDi ?? "";
            ViewBag.SanBayDen = sanBayDen ?? "";
            ViewBag.SanBays = DatabaseHelper.ExecuteQuery("SELECT MaSanBay, ThanhPho FROM dbo.SanBay WHERE TrangThai = 1 ORDER BY ThanhPho;");
            return View();
        }

        // =========================================================================
        // 2. KHÁCH HÀNG CHỌN PHƯƠNG ÁN KHI CHUYẾN BAY HOÃN / HỦY (/SuCo/ChonPhuongAn/{id})
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/SuCo/ChonPhuongAn/{id:int}")]
        public IActionResult ChonPhuongAn(int id)
        {
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT k.*, s.MaChuyenBay, s.LoaiSuCo, s.GioBayCu, s.GioBayMoi, s.SoPhutTre, s.LyDo, s.NgayTao AS NgayBaoSuCo,
                       v.TenHanhKhach, v.SoGhe, v.TenHangGhe, v.MaSanBayDi, v.MaSanBayDen, v.ThanhPhoDi, v.ThanhPhoDen, v.GiaVe
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.SuCoChuyenBay s ON k.MaSuCo = s.MaSuCo
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                WHERE k.MaAnhHuong = @Id AND k.MaKH = @KH;",
                CommandType.Text,
                new SqlParameter("@Id", id),
                new SqlParameter("@KH", User.GetUserId()!));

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
            var dtFlights = DatabaseHelper.ExecuteQuery(@"
                SELECT f.*, CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.VeMayBay v WHERE v.MaChuyenBay=f.MaChuyenBay)
                    OR EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaChuyenBayMoi=f.MaChuyenBay) THEN 1 ELSE 0 END AS bit) AS CoVe
                FROM dbo.vw_DanhSachChuyenBayChiTiet f
                WHERE CAST(NgayGioBay AS date) = @Ngay
                  AND (@MB IS NULL OR @MB = '' OR MaMayBay = @MB)
                ORDER BY MaMayBay, NgayGioBay;",
                CommandType.Text,
                new SqlParameter("@Ngay", date),
                new SqlParameter("@MB", string.IsNullOrWhiteSpace(maMayBay) ? DBNull.Value : maMayBay.Trim()));

            ViewBag.Ngay = date.ToString("yyyy-MM-dd");
            ViewBag.MaMayBay = maMayBay ?? "";
            ViewBag.Flights = dtFlights;
            ViewBag.Stops = DatabaseHelper.ExecuteQuery("""
                SELECT s.MaChuyenBay, s.MaSanBayTG, s.ThoiGianDung
                FROM dbo.ChiTietChuyenBay s JOIN dbo.ChuyenBay c ON c.MaChuyenBay = s.MaChuyenBay
                WHERE c.NgayGioBay >= @Ngay AND c.NgayGioBay < DATEADD(DAY, 1, @Ngay)
                ORDER BY s.MaChuyenBay, s.ThuTuDung;
                """, CommandType.Text, new SqlParameter("@Ngay", date));
            ViewBag.TuyenBays = DatabaseHelper.ExecuteQuery("SELECT MaTuyenBay, MaSanBayDi, MaSanBayDen FROM dbo.TuyenBay ORDER BY MaTuyenBay;");
            ViewBag.MayBays = DatabaseHelper.ExecuteQuery("SELECT MaMayBay, TenMayBay, MaHang, TrangThai, TongSoGhe FROM dbo.MayBay ORDER BY MaHang, MaMayBay;");
            ViewBag.RecentHistory = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 20 ls.*, ISNULL(nv.TenNV, N'Hệ thống') AS TenNV
                FROM dbo.LichSuTrangThaiChuyenBay ls
                LEFT JOIN dbo.NhanVien nv ON ls.MaNVThucHien = nv.MaNV
                ORDER BY ls.NgayCapNhat DESC;");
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
            ViewBag.SuCos = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 50 s.*, nv.TenNV,
                       (SELECT COUNT(*) FROM dbo.KhachBiAnhHuong k WHERE k.MaSuCo = s.MaSuCo) AS SoKhachAnhHuong
                FROM dbo.SuCoChuyenBay s
                JOIN dbo.NhanVien nv ON s.MaNVTao = nv.MaNV
                ORDER BY s.NgayTao DESC;");

            ViewBag.ChuyenBays = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 100 MaChuyenBay, MaTuyenBay, NgayGioBay, TrangThai
                FROM dbo.ChuyenBay
                WHERE NgayGioBay >= DATEADD(DAY, -1, GETDATE()) AND TrangThai <> N'Đã hạ cánh'
                ORDER BY NgayGioBay ASC;");

            if (maSuCo.HasValue)
            {
                ViewBag.SelectedMaSuCo = maSuCo.Value;
                ViewBag.KhachAnhHuong = DatabaseHelper.ExecuteQuery(@"
                    SELECT k.*, v.TenHanhKhach, v.SoGhe, v.TenHangGhe, kh.SDT, kh.HangThanhVien, ISNULL(nv.TenNV, N'Chưa giao') AS TenNVHoTro
                    FROM dbo.KhachBiAnhHuong k
                    JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                    JOIN dbo.KhachHang kh ON k.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nv ON k.MaNVHoTro = nv.MaNV
                    WHERE k.MaSuCo = @SC
                    ORDER BY k.MaAnhHuong;",
                    CommandType.Text, new SqlParameter("@SC", maSuCo.Value));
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
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT s.*, nv.TenNV, cb.MaTuyenBay
                FROM dbo.SuCoChuyenBay s
                JOIN dbo.NhanVien nv ON s.MaNVTao = nv.MaNV
                JOIN dbo.ChuyenBay cb ON s.MaChuyenBay = cb.MaChuyenBay
                WHERE s.MaSuCo = @Id;", CommandType.Text, new SqlParameter("@Id", maSuCo));
            if (dt.Rows.Count == 0) return NotFound();
            DataRow sc = dt.Rows[0];

            var dtPax = DatabaseHelper.ExecuteQuery(@"
                SELECT k.MaVe, k.MaDatCho, v.TenHanhKhach, v.TenHangGhe, k.PhuongAnChon, k.TrangThai
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                WHERE k.MaSuCo = @Id;", CommandType.Text, new SqlParameter("@Id", maSuCo));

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
        [Authorize(Policy = AuthPolicies.DanhMucCauHinh)]
        [HttpGet("/Admin/DanhMuc")]
        public IActionResult DanhMuc(string tab = "sanbay")
        {
            ViewBag.Tab = tab;
            ViewBag.SanBays = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.SanBay ORDER BY MaSanBay;");
            ViewBag.TuyenBays = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.TuyenBay ORDER BY MaTuyenBay;");
            ViewBag.Hangs = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.HangHangKhong ORDER BY MaHang;");
            ViewBag.MayBays = DatabaseHelper.ExecuteQuery("SELECT mb.*, h.TenHang FROM dbo.MayBay mb JOIN dbo.HangHangKhong h ON mb.MaHang = h.MaHang ORDER BY mb.MaHang, mb.MaMayBay;");
            ViewBag.HangGhes = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.HangGhe ORDER BY HeSoGia;");
            ViewBag.GoiGias = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.GoiGia ORDER BY HeSoGia;");
            ViewBag.DichVus = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.DichVuBoSung ORDER BY LoaiDV, DonGia;");
            ViewBag.ThuePhis = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.CauHinhThuePhi ORDER BY Loai, DoiTuong;");
            ViewBag.CauHinhs = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.CauHinhHeThong ORDER BY MaCauHinh;");
            return View();
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveSanBay")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveSanBay(string maSanBay, string tenSanBay, string thanhPho, string quocGia, string khuVuc, string? moTaDiemDen)
        {
            string code = maSanBay.Trim().ToUpperInvariant();
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.SanBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaSanBay = s.Ma
                WHEN MATCHED THEN UPDATE SET TenSanBay=@Ten, ThanhPho=@TP, QuocGia=@QG, KhuVuc=@KV, MoTaDiemDen=@MT
                WHEN NOT MATCHED THEN INSERT (MaSanBay, TenSanBay, ThanhPho, QuocGia, KhuVuc, HinhAnhUrl, MoTaDiemDen, TrangThai)
                VALUES (@Ma, @Ten, @TP, @QG, @KV, '/images/destinations/default.svg', @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code),
                new SqlParameter("@Ten", tenSanBay.Trim()),
                new SqlParameter("@TP", thanhPho.Trim()),
                new SqlParameter("@QG", quocGia.Trim()),
                new SqlParameter("@KV", khuVuc.Trim()),
                new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTaDiemDen) ? DBNull.Value : moTaDiemDen.Trim()));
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
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.TuyenBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaTuyenBay = s.Ma
                WHEN MATCHED THEN UPDATE SET KhoangCachKm = @KM
                WHEN NOT MATCHED THEN INSERT (MaTuyenBay, MaSanBayDi, MaSanBayDen, KhoangCachKm) VALUES (@Ma, @Di, @Den, @KM);",
                CommandType.Text, new SqlParameter("@Ma", maTB), new SqlParameter("@Di", di), new SqlParameter("@Den", den), new SqlParameter("@KM", khoangCachKm));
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
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.MayBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaMayBay = s.Ma
                WHEN MATCHED THEN UPDATE SET TenMayBay=@Ten, MaHang=@Hang, TrangThai=@TT
                WHEN NOT MATCHED THEN INSERT (MaMayBay, TenMayBay, MaHang, TongSoGhe, TrangThai) VALUES (@Ma, @Ten, @Hang, 60, @TT);",
                CommandType.Text, new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenMayBay.Trim()), new SqlParameter("@Hang", maHang), new SqlParameter("@TT", trangThai));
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

            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.HangGhe SET HeSoGia = @HeSo WHERE MaHangGhe = @Hang;",
                CommandType.Text, new SqlParameter("@HeSo", factor), new SqlParameter("@Hang", maHangGhe));
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "UPDATE_FARE_FACTOR", "HangGhe", maHangGhe,
                null, new { HeSoGia = factor }, ClientIp());
            TempData["Success"] = $"Đã cập nhật hệ số hạng {maHangGhe}.";
            return RedirectToAction(nameof(DanhMuc), new { tab = "goigia" });
        }

        [Authorize(Policy = AuthPolicies.VanHanh)]
        [HttpPost("/Admin/DanhMuc/SaveGoiGia")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveGoiGia(string maGoi, string tenGoi, string maHangGhe, int hanhLyXachTayKg, int hanhLyKyGuiKg, bool choPhepDoi, decimal phiDoi, bool choPhepHoan, decimal phanTramHoanToiDa, decimal heSoGia, string? moTa)
        {
            string code = maGoi.Trim().ToUpperInvariant();
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.GoiGia AS t USING (SELECT @Ma AS Ma) AS s ON t.MaGoi = s.Ma
                WHEN MATCHED THEN UPDATE SET TenGoi=@Ten, MaHangGhe=@HG, HanhLyXachTayKg=@XT, HanhLyKyGuiKg=@KG, ChoPhepDoi=@Doi, PhiDoi=@PD, ChoPhepHoan=@Hoan, PhanTramHoanToiDa=@PT, HeSoGia=@HS, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaGoi, TenGoi, MaHangGhe, HanhLyXachTayKg, HanhLyKyGuiKg, ChoPhepDoi, PhiDoi, ChoPhepHoan, PhanTramHoanToiDa, HeSoGia, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @HG, @XT, @KG, @Doi, @PD, @Hoan, @PT, @HS, @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenGoi.Trim()), new SqlParameter("@HG", maHangGhe),
                new SqlParameter("@XT", hanhLyXachTayKg), new SqlParameter("@KG", hanhLyKyGuiKg), new SqlParameter("@Doi", choPhepDoi),
                new SqlParameter("@PD", phiDoi), new SqlParameter("@Hoan", choPhepHoan), new SqlParameter("@PT", phanTramHoanToiDa),
                new SqlParameter("@HS", heSoGia), new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_GOIGIA", "GoiGia", code, null, new { tenGoi, heSoGia, phiDoi }, ClientIp());
            TempData["Success"] = $"Đã lưu gói giá {code}.";
            return RedirectToAction("DanhMuc", new { tab = "goigia" });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/DanhMuc/SaveThuePhi")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveThuePhi(int maCauHinh, decimal soTien, string? ghiChu)
        {
            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.CauHinhThuePhi SET SoTien = @Tien, GhiChu = @GC WHERE MaCauHinh = @Id;",
                CommandType.Text, new SqlParameter("@Tien", soTien), new SqlParameter("@GC", (object?)ghiChu ?? DBNull.Value), new SqlParameter("@Id", maCauHinh));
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
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.DichVuBoSung AS t USING (SELECT @Ma AS Ma) AS s ON t.MaDV = s.Ma
                WHEN MATCHED THEN UPDATE SET TenDV=@Ten, LoaiDV=@Loai, DonGia=@Gia, GioiHanGioTruocBay=@Gio, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaDV, TenDV, LoaiDV, DonGia, GioiHanGioTruocBay, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @Loai, @Gia, @Gio, @MT, 1);",
                CommandType.Text, new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenDV.Trim()), new SqlParameter("@Loai", loaiDV),
                new SqlParameter("@Gia", donGia), new SqlParameter("@Gio", gioiHanGio), new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_DICHVU", "DichVuBoSung", code, null, new { tenDV, donGia }, ClientIp());
            TempData["Success"] = $"Đã lưu dịch vụ {code}.";
            return RedirectToAction("DanhMuc", new { tab = "dichvu" });
        }
    }
}
