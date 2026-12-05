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
    public class StaffWorkflowController : Controller
    {
        private readonly IRefundService _refund;
        private readonly IStaffWorkflowService _wf;
        private readonly IAssignmentService _assignment;
        private readonly ITimelineService _timeline;
        private readonly IPdfDocumentService _pdf;
        private readonly IAuditService _audit;
        private readonly IFlightOperationService _flightOps;
        private readonly IBookingService _bookingService;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly ISeatService _seatService;
        private readonly INotificationService _notification;
        private readonly IPaymentService _paymentService;
        private readonly string _connStr;

        public StaffWorkflowController(
            IRefundService refund,
            IStaffWorkflowService wf,
            IAssignmentService assignment,
            ITimelineService timeline,
            IPdfDocumentService pdf,
            IAuditService audit,
            IFlightOperationService flightOps,
            IBookingService bookingService,
            IHubContext<SeatHub> hubContext,
            ISeatService seatService,
            INotificationService notification,
            IPaymentService paymentService,
            IConfiguration config)
        {
            _refund = refund;
            _wf = wf;
            _assignment = assignment;
            _timeline = timeline;
            _pdf = pdf;
            _audit = audit;
            _flightOps = flightOps;
            _bookingService = bookingService;
            _hubContext = hubContext;
            _seatService = seatService;
            _notification = notification;
            _paymentService = paymentService;
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 4.10. VIỆC CỦA TÔI & VIỆC CỦA NHÓM (/Admin/ViecCuaToi)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.NhanVien)]
        [HttpGet("/Admin/ViecCuaToi")]
        public IActionResult ViecCuaToi(string tab = "mine")
        {
            string maNV = User.GetUserId()!;
            int roleId = User.GetRoleId();
            bool isLead = User.IsTeamLead();

            ViewBag.Tab = tab;
            ViewBag.IsTeamLead = isLead;
            ViewBag.MyTasks = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 80 pc.*, ISNULL(nvG.TenNV, N'Hệ thống tự động') AS TenNVGiao,
                       DATEDIFF(MINUTE, GETDATE(), pc.HanXuLy) AS PhutConLai
                FROM dbo.PhanCongXuLy pc
                LEFT JOIN dbo.NhanVien nvG ON pc.MaNVPhanCong = nvG.MaNV
                WHERE pc.MaNVDuocGiao = @NV AND pc.TrangThai <> N'Chuyển giao'
                ORDER BY CASE WHEN pc.TrangThai = N'Quá hạn' THEN 0 WHEN pc.TrangThai = N'Đã giao' THEN 1 WHEN pc.TrangThai IN (N'Đã tiếp nhận', N'Đang xử lý') THEN 2 ELSE 3 END,
                         pc.HanXuLy ASC;",
                CommandType.Text, new SqlParameter("@NV", maNV));

            ViewBag.DoneToday = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE MaNVDuocGiao = @NV AND TrangThai = N'Hoàn tất' AND CAST(NgayHoanTat AS date) = CAST(GETDATE() AS date);",
                CommandType.Text, new SqlParameter("@NV", maNV)));
            ViewBag.OverdueMine = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE MaNVDuocGiao = @NV AND TrangThai = N'Quá hạn';",
                CommandType.Text, new SqlParameter("@NV", maNV)));
            object? avgObj = DatabaseHelper.ExecuteScalar(
                "SELECT AVG(CAST(DanhGiaSao AS float)) FROM dbo.YeuCauHuyDoiVe WHERE (MaNVXuLy = @NV OR MaNVDuyet = @NV) AND DanhGiaSao IS NOT NULL;",
                CommandType.Text, new SqlParameter("@NV", maNV));
            ViewBag.AvgRating = (avgObj == null || avgObj == DBNull.Value) ? (double?)null : Convert.ToDouble(avgObj);

            // WS-E: Chỉ số ưu tiên "Hôm nay tôi phải làm gì?" theo từng vai trò (1..6)
            var m = new Dictionary<string, object>();
            ViewBag.RoleId = roleId;
            if (roleId == 1) // Ban Giám Đốc
            {
                m["DoanhThuThang"] = Convert.ToDecimal(DatabaseHelper.ExecuteScalar("SELECT ISNULL(SUM(TongTien), 0) FROM dbo.HoaDon WHERE MONTH(NgayThanhToan)=MONTH(GETDATE()) AND YEAR(NgayThanhToan)=YEAR(GETDATE());"));
                m["QuaHanToanHeThong"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE TrangThai = N'Quá hạn';"));
                m["ChoDuyetNgoaiLe"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe WHERE TrangThai = N'Chờ duyệt';"));
                m["EmailLoi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.HangDoiEmail WHERE TrangThai = N'Lỗi';"));
                m["TaiKhoanKhoa"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.KhachHang WHERE TrangThaiKhoa = 1 OR (KhoaDenLuc IS NOT NULL AND KhoaDenLuc > GETDATE());"));
                m["DeNghiCapQuyen"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ThongBao WHERE LoaiThongBao = 'YEU_CAU_CAP_QUYEN' AND DaDoc = 0;"));
            }
            else if (roleId == 2) // Thu ngân
            {
                m["CKChoDuyet"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.GiaoDichThanhToan WHERE TrangThai = N'Chờ duyệt';"));
                m["HoanTienChoChi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.HoanTien WHERE TrangThai = N'Chờ chi';"));
                object? caMo = DatabaseHelper.ExecuteScalar("SELECT TOP 1 MaKetCa FROM dbo.KetCaThuNgan WHERE MaNV = @NV AND TrangThai = N'Đang mở ca' ORDER BY MaKetCa DESC;", CommandType.Text, new SqlParameter("@NV", maNV));
                m["MaCaDangMo"] = (caMo == null || caMo == DBNull.Value) ? 0 : Convert.ToInt32(caMo);
            }
            else if (roleId == 3) // Bán vé
            {
                m["VeQuayHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' AND CAST(NgayDat AS date) = CAST(GETDATE() AS date);"));
                m["TongThuQuayHomNay"] = Convert.ToDecimal(DatabaseHelper.ExecuteScalar("SELECT ISNULL(SUM(TongTienSauGiam), 0) FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' AND CAST(NgayDat AS date) = CAST(GETDATE() AS date);"));
                m["PnrQuayGanNhat"] = DatabaseHelper.ExecuteScalar("SELECT TOP 1 MaDatCho FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' ORDER BY NgayDat DESC;")?.ToString() ?? "";
            }
            else if (roleId == 4) // CSKH
            {
                m["YeuCauChoXuLy"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe WHERE TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ duyệt');"));
                m["ChatChuaTraLoi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhongChat WHERE TrangThai IN (N'Chờ tiếp nhận', N'Đang hỗ trợ');"));
                m["SuaThongTinCho"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauSuaThongTin WHERE TrangThai = N'Chờ duyệt';"));
            }
            else if (roleId == 5) // Quản lý Vận hành
            {
                m["ChuyenBayHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE CAST(NgayGioBay AS date) = CAST(GETDATE() AS date);"));
                m["SuCoDangMo"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.SuCoChuyenBay WHERE TrangThai <> N'Đã đóng';"));
                m["ChuyenHoanHuy"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE TrangThai IN (N'Hoãn chuyến', N'Đã hủy');"));
            }
            else if (roleId == 6) // Nhân viên Sân bay
            {
                m["ChuyenSapBay6h"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE NgayGioBay BETWEEN DATEADD(HOUR, -1, GETDATE()) AND DATEADD(HOUR, 6, GETDATE());"));
                m["VeDaCheckInHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.VeMayBay WHERE TrangThai = N'Đã Check-in' AND CAST(ISNULL(NgayCheckIn, GETDATE()) AS date) = CAST(GETDATE() AS date);"));
            }
            ViewBag.RoleMetrics = m;

            if (isLead)
            {
                ViewBag.TeamTasks = DatabaseHelper.ExecuteQuery(@"
                    SELECT TOP 100 pc.*, ISNULL(nvN.TenNV, N'Chưa giao') AS TenNVNhan, nvN.RoleID,
                           DATEDIFF(MINUTE, GETDATE(), pc.HanXuLy) AS PhutConLai
                    FROM dbo.PhanCongXuLy pc
                    LEFT JOIN dbo.NhanVien nvN ON pc.MaNVDuocGiao = nvN.MaNV
                    WHERE pc.TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Chờ khách bổ sung', N'Quá hạn')
                      AND (@Role = 1 OR @Role = 5 OR nvN.RoleID = @Role)
                    ORDER BY CASE WHEN pc.TrangThai = N'Quá hạn' THEN 0 ELSE 1 END, pc.HanXuLy ASC;",
                    CommandType.Text, new SqlParameter("@Role", roleId));

                ViewBag.TeamMembers = DatabaseHelper.ExecuteQuery(@"
                    SELECT nv.MaNV, nv.TenNV, vt.TenRole
                    FROM dbo.NhanVien nv JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID
                    WHERE nv.TrangThai = 1 AND (@Role = 1 OR @Role = 5 OR nv.RoleID = @Role)
                    ORDER BY nv.RoleID, nv.TenNV;",
                    CommandType.Text, new SqlParameter("@Role", roleId));
            }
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
                "KHIEU_NAI" => $"/Admin/KhieuNai?id={maDoiTuong}",
                "SU_CO_CHUYEN_BAY" => "/Admin/SuCo",
                _ => "/Admin/ViecCuaToi"
            };
            await _assignment.GiaoLaiThuCongAsync(loaiDoiTuong, maDoiTuong, maNVMoi, User.GetUserId()!, User.GetDisplayName(), lyDo, link, ClientIp());
            TempData["Success"] = $"Đã giao lại công việc {loaiDoiTuong} #{maDoiTuong} cho {maNVMoi} và gửi thông báo realtime!";
            return RedirectToAction("ViecCuaToi", new { tab = "team" });
        }

        // =========================================================================
        // 4.1, 4.2, 4.4. HÀNG ĐỢI YÊU CẦU CSKH: HỦY/ĐỔI VÉ & SỬA THÔNG TIN (/Admin/YeuCau)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpGet("/Admin/YeuCau")]
        public IActionResult YeuCau(string tab = "huydoi", string? trangThai = null)
        {
            ViewBag.Tab = tab;
            ViewBag.TrangThai = trangThai ?? "";

            ViewBag.HuyDoiList = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 80 yc.*, v.MaDatCho, v.TenHanhKhach, v.MaChuyenBay, v.NgayGioBay, v.SoGhe, v.TenHangGhe,
                       ISNULL(nvXL.TenNV, N'Chưa giao') AS TenNVXuLy,
                       ISNULL(nvD.TenNV, N'—') AS TenNVDuyet
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                WHERE (@TT IS NULL OR @TT = '' OR yc.TrangThai = @TT)
                ORDER BY CASE WHEN yc.TrangThai IN (N'Chờ duyệt', N'Chờ tiếp nhận', N'Đang chờ duyệt') THEN 0 ELSE 1 END, yc.NgayYeuCau DESC;",
                CommandType.Text, new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai));

            ViewBag.SuaThongTinList = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 60 s.*, kh.TenKH, ISNULL(nv.TenNV, N'Chưa giao') AS TenNVXuLy
                FROM dbo.YeuCauSuaThongTin s
                JOIN dbo.KhachHang kh ON s.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nv ON s.MaNVXuLy = nv.MaNV
                ORDER BY CASE WHEN s.TrangThai = N'Chờ tiếp nhận' THEN 0 ELSE 1 END, s.NgayYeuCau DESC;");
            return View();
        }

        [Authorize(Policy = AuthPolicies.XemYeuCau)]
        [HttpGet("/Admin/YeuCau/ChiTiet/{id:int}")]
        public async Task<IActionResult> ChiTietYeuCau(int id)
        {
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.SoGiayTo, v.LoaiGiayTo, v.MaChuyenBay, v.NgayGioBay,
                       v.MaSanBayDi, v.MaSanBayDen, v.SoGhe, v.TenHangGhe, v.TrangThaiVe,
                       kh.MaKH, kh.TenKH, kh.SDT, kh.Email, kh.HangThanhVien,
                       ISNULL(nvTN.TenNV, N'—') AS TenNVTiepNhan,
                       ISNULL(nvXL.TenNV, N'Chưa giao') AS TenNVXuLy,
                       ISNULL(nvD.TenNV, N'—') AS TenNVDuyet
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nvTN ON yc.MaNVTiepNhan = nvTN.MaNV
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                WHERE yc.MaYeuCau = @Id;",
                CommandType.Text, new SqlParameter("@Id", id));
            if (dt.Rows.Count == 0) return NotFound();

            ViewBag.YeuCau = dt.Rows[0];
            ViewBag.Timeline = await _timeline.GetAsync("HUY_DOI_VE", id.ToString(), chiCongKhai: false);
            ViewBag.HoanTien = DatabaseHelper.ExecuteQuery(@"
                SELECT ht.*, ISNULL(nv.TenNV, N'Chưa chi') AS TenNVChi
                FROM dbo.HoanTien ht LEFT JOIN dbo.NhanVien nv ON ht.MaNVChi = nv.MaNV
                WHERE ht.MaYeuCau = @Id;", CommandType.Text, new SqlParameter("@Id", id));
            ViewBag.CskhList = DatabaseHelper.ExecuteQuery("SELECT MaNV, TenNV FROM dbo.NhanVien WHERE TrangThai = 1 AND RoleID IN (1, 4, 5) ORDER BY TenNV;");
            return View();
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/Accept")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcceptRequest(int maYeuCau)
        {
            var res = await _refund.StaffAcceptRequestAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("ChiTietYeuCau", new { id = maYeuCau });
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

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/Approve")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(int maYeuCau, decimal? phiPhatDieuChinh, string? lyDoNgoaiLe, string? ghiChu)
        {
            try
            {
                var res = await _refund.StaffApproveOrEscalateAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), User.IsTeamLead(), phiPhatDieuChinh, lyDoNgoaiLe, ghiChu, ClientIp());
                TempData[res.Ok ? "Success" : "Error"] = res.Message;
            }
            catch (SqlException ex) when (ex.Number is 1205 or >= 51000)
            {
                TempData["Error"] = ex.Number == 1205 ? "Yêu cầu đang được xử lý đồng thời. Vui lòng thử lại." : ex.Message;
            }
            return RedirectToAction("ChiTietYeuCau", new { id = maYeuCau });
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/YeuCau/Reject")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(int maYeuCau, string lyDoTuChoi)
        {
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

        // PDF Phiếu Hủy / Hoàn tiền (có đủ tên NV tiếp nhận, Người duyệt, Thu ngân chi!)
        [Authorize]
        [HttpGet("/Admin/YeuCau/PhieuPdf/{id:int}")]
        public async Task<IActionResult> PhieuYeuCauPdf(int id)
        {
            if (!await _bookingService.CanAccessRequestAsync(User, id, ClientIp())) return Forbid();

            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.MaChuyenBay, v.NgayGioBay, v.MaSanBayDi, v.MaSanBayDen, v.SoGhe,
                       ISNULL(nvTN.TenNV + N' (' + yc.MaNVTiepNhan + N')', ISNULL(nvXL.TenNV + N' (' + yc.MaNVXuLy + N')', N'Chưa tiếp nhận')) AS NguoiTiepNhan,
                       ISNULL(nvD.TenNV + N' (' + yc.MaNVDuyet + N')', N'Chờ phê duyệt') AS NguoiDuyet,
                       ISNULL(nvChi.TenNV + N' (' + ht.MaNVChi + N')', N'Chưa chi hoàn') AS ThuNganChi,
                       ht.MaGiaoDichChi, ht.NgayChi
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN dbo.NhanVien nvTN ON yc.MaNVTiepNhan = nvTN.MaNV
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                LEFT JOIN dbo.HoanTien ht   ON ht.MaYeuCau = yc.MaYeuCau
                LEFT JOIN dbo.NhanVien nvChi ON ht.MaNVChi = nvChi.MaNV
                WHERE yc.MaYeuCau = @Id;", CommandType.Text, new SqlParameter("@Id", id));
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

        // Khách tự hủy yêu cầu, đánh giá xử lý, hoặc gửi yêu cầu sửa thông tin
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/WithdrawRequest")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> WithdrawRequest(int maYeuCau, string maDatCho)
        {
            var res = await _refund.CustomerCancelOwnRequestAsync(maYeuCau, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("Lookup", "Booking", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/RateRequest")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RateRequest(int maYeuCau, int soSao, string? nhanXet, string? maDatCho)
        {
            var res = await _refund.CustomerRateRequestAsync(maYeuCau, User.GetUserId()!, soSao, nhanXet);
            TempData[res.Ok ? "Success" : "Error"] = res.Message;
            return RedirectToAction("Lookup", "Booking", new { maDatCho });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/Booking/SubmitInfoEdit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitInfoEdit(string maDatCho, string? maVe, string loaiSua, string giaTriMoi, string lyDo)
        {
            if (!await _bookingService.CanAccessBookingAsync(User, maDatCho, ClientIp())) return Forbid();
            var (ok, msg) = await _wf.SubmitInfoEditRequestAsync(maDatCho, maVe, loaiSua, giaTriMoi, lyDo, null, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("Lookup", "Booking", new { maDatCho });
        }

        // =========================================================================
        // 4.3 & 4.1(6). BÀN LÀM VIỆC THU NGÂN: DUYỆT CK + CHI HOÀN TIỀN (/Admin/ThuNgan)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/ThuNgan")]
        public IActionResult ThuNgan(string tab = "vietqr", string? q = null, string? trangThai = null,
            DateTime? tuNgay = null, DateTime? denNgay = null, int trang = 1)
        {
            tab = tab is "hoantien" or "vat" ? tab : "vietqr";
            trang = Math.Clamp(trang, 1, 10000);

            string sql = tab switch
            {
                "hoantien" => @"
                    SELECT ht.*, ISNULL(v.TenHanhKhach, pdc.NguoiLienHe) AS TenHanhKhach, kh.SDT, ISNULL(nvC.TenNV, N'Chưa chi') AS TenNVChi
                    FROM dbo.HoanTien ht
                    LEFT JOIN dbo.VeMayBay v ON ht.MaVe = v.MaVe
                    JOIN dbo.PhieuDatCho pdc ON ht.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nvC ON ht.MaNVChi = nvC.MaNV
                    WHERE (@Tim IS NULL OR ht.MaDatCho LIKE @Tim OR ht.MaVe LIKE @Tim OR CONVERT(varchar, ht.MaHoanTien) LIKE @Tim OR ISNULL(ht.MaGiaoDichThu, '') LIKE @Tim)
                      AND (@TT IS NULL OR ht.TrangThai = @TT)
                      AND (@Tu IS NULL OR ht.NgayTao >= @Tu) AND (@Den IS NULL OR ht.NgayTao < @Den)
                    ORDER BY CASE WHEN ht.TrangThai = N'Chờ chi' THEN 0 ELSE 1 END, ht.NgayTao DESC, ht.MaHoanTien DESC",
                "vat" => @"
                    SELECT hd.*, kh.TenKH, ISNULL(nv.TenNV, N'—') AS TenNVXuatVAT
                    FROM dbo.HoaDon hd
                    JOIN dbo.PhieuDatCho pdc ON hd.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nv ON hd.MaNV_XuatVAT = nv.MaNV
                    WHERE (@Tim IS NULL OR hd.MaHD LIKE @Tim OR hd.MaDatCho LIKE @Tim OR hd.SoHoaDonVAT LIKE @Tim)
                      AND (@TT IS NULL OR hd.TrangThaiVAT = @TT)
                      AND (@Tu IS NULL OR hd.NgayThanhToan >= @Tu) AND (@Den IS NULL OR hd.NgayThanhToan < @Den)
                    ORDER BY hd.NgayThanhToan DESC, hd.MaHD DESC",
                _ => @"
                    SELECT g.*, pdc.NguoiLienHe, kh.TenKH, kh.SDT,
                           ISNULL(nvL.TenNV, N'') AS TenNVDangXuLy, ISNULL(nvD.TenNV, N'') AS TenNVDuyet
                    FROM dbo.GiaoDichThanhToan g
                    JOIN dbo.PhieuDatCho pdc ON g.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nvL ON g.MaNV_DangXuLy = nvL.MaNV
                    LEFT JOIN dbo.NhanVien nvD ON g.MaNV_Duyet = nvD.MaNV
                    WHERE (@Tim IS NULL OR g.MaDatCho LIKE @Tim OR g.MaGiaoDich LIKE @Tim)
                      AND (@TT IS NULL OR g.TrangThai = @TT)
                      AND (@Tu IS NULL OR g.NgayTao >= @Tu) AND (@Den IS NULL OR g.NgayTao < @Den)
                    ORDER BY CASE WHEN g.TrangThai IN (N'Chờ duyệt', N'Chờ xác nhận ngân hàng', N'Đã nhận tiền - quá hạn') THEN 0 ELSE 1 END,
                             ISNULL(g.NgayGuiMinhChung, g.NgayTao) DESC, g.MaGiaoDich DESC"
            };

            const int pageSize = 20;
            var rows = DatabaseHelper.ExecuteQuery(sql + " OFFSET @Skip ROWS FETCH NEXT 21 ROWS ONLY;",
                CommandType.Text,
                new SqlParameter("@Tim", string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%"),
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai),
                new SqlParameter("@Tu", (object?)tuNgay?.Date ?? DBNull.Value),
                new SqlParameter("@Den", (object?)(denNgay?.Date < DateTime.MaxValue.Date ? denNgay?.Date.AddDays(1) : null) ?? DBNull.Value),
                new SqlParameter("@Skip", (trang - 1) * pageSize));

            ViewBag.HasNext = rows.Rows.Count > pageSize;
            if (rows.Rows.Count > pageSize) rows.Rows.RemoveAt(pageSize);
            ViewBag.Tab = tab;
            ViewBag.Q = q;
            ViewBag.FilterState = trangThai;
            ViewBag.FromDate = tuNgay?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = denNgay?.ToString("yyyy-MM-dd");
            ViewBag.Page = trang;
            if (tab == "hoantien") ViewBag.RefundQueue = rows;
            else if (tab == "vat") ViewBag.Invoices = rows;
            else ViewBag.TransferQueue = rows;
            return View();
        }

        private IActionResult CashierQueueReturn(string? returnUrl, string tab) =>
            !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? Redirect(returnUrl)
                : RedirectToAction("ThuNgan", new { tab });

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/ThuNgan/LockTransfer")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LockTransfer(string maGiaoDich, string? returnUrl)
        {
            var (ok, msg) = await _wf.LockPaymentReviewAsync(maGiaoDich, User.GetUserId()!, User.GetDisplayName());
            TempData[ok ? "Success" : "Error"] = msg;
            return CashierQueueReturn(returnUrl, "vietqr");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/ThuNgan/ApproveTransfer")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveTransfer(
            string maGiaoDich,
            bool? chapNhan,
            string? maGiaoDichNganHang,
            decimal? soTienThucNhan,
            string? lyDoTuChoi,
            string? returnUrl = null)
        {
            if (chapNhan == null || (!chapNhan.Value && string.IsNullOrWhiteSpace(lyDoTuChoi)))
            {
                TempData["Error"] = "Chọn duyệt hoặc ghi rõ lý do từ chối.";
                return CashierQueueReturn(returnUrl, "vietqr");
            }
            if (chapNhan.Value && (string.IsNullOrWhiteSpace(maGiaoDichNganHang) || !soTienThucNhan.HasValue || soTienThucNhan.Value <= 0))
            {
                TempData["Error"] = "Khi duyệt chuyển khoản bắt buộc nhập Mã giao dịch sao kê ngân hàng và Số tiền thực nhận!";
                return CashierQueueReturn(returnUrl, "vietqr");
            }

            string maNV = User.GetUserId()!;
            string tenNV = User.GetDisplayName();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string maDatCho = "";
                string transactionType = "";
                string state = "";
                bool replay = false;

                using (var cmd = new SqlCommand("sp_DuyetThanhToanChuyenKhoan", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich);
                    cmd.Parameters.AddWithValue("@MaNV", maNV);
                    cmd.Parameters.AddWithValue("@ChapNhan", chapNhan.Value);
                    cmd.Parameters.AddWithValue("@LyDoTuChoi", string.IsNullOrWhiteSpace(lyDoTuChoi) ? DBNull.Value : lyDoTuChoi.Trim());
                    cmd.Parameters.AddWithValue("@MaHDMoi", DBNull.Value);
                    cmd.Parameters.AddWithValue("@MaGiaoDichNganHang", string.IsNullOrWhiteSpace(maGiaoDichNganHang) ? DBNull.Value : maGiaoDichNganHang.Trim());
                    cmd.Parameters.AddWithValue("@SoTienThucNhan", soTienThucNhan.HasValue ? (object)soTienThucNhan.Value : DBNull.Value);
                    using var rd = await cmd.ExecuteReaderAsync();
                    do
                    {
                        if (rd.FieldCount >= 4 && await rd.ReadAsync())
                        {
                            maDatCho = rd.GetString(0);
                            transactionType = rd.GetString(1);
                            state = rd.GetString(2);
                            replay = rd.GetInt32(3) == 1;
                            break;
                        }
                    } while (await rd.NextResultAsync());
                }

                if (replay)
                {
                    TempData["Info"] = "Giao dịch này đã được duyệt trước đó.";
                    return CashierQueueReturn(returnUrl, "vietqr");
                }

                if (string.IsNullOrEmpty(maDatCho))
                {
                    TempData["Error"] = "Không ghi nhận được kết quả duyệt giao dịch.";
                    return CashierQueueReturn(returnUrl, "vietqr");
                }

                string? maKH = null;
                using (var qKH = new SqlCommand("SELECT MaKH FROM PhieuDatCho WHERE MaDatCho = @Ma;", conn))
                {
                    qKH.Parameters.AddWithValue("@Ma", maDatCho);
                    maKH = (await qKH.ExecuteScalarAsync())?.ToString();
                }

                await _assignment.CapNhatTrangThaiAsync("DUYET_CHUYEN_KHOAN", maGiaoDich, "Hoàn tất", maNV,
                    chapNhan.Value ? $"Đã duyệt bởi {tenNV} (BankRef: {maGiaoDichNganHang})" : $"Từ chối: {lyDoTuChoi}");

                await _audit.LogCriticalAsync("NV", maNV, tenNV,
                    chapNhan.Value ? "APPROVE_PAYMENT" : "REJECT_PAYMENT",
                    "GiaoDichThanhToan", maGiaoDich,
                    new { TrangThai = "Chờ duyệt / Chờ xác nhận ngân hàng" },
                    new { TrangThai = state, maDatCho, chapNhan, maGiaoDichNganHang, soTienThucNhan, lyDoTuChoi },
                    diaChiIp: ClientIp(), result: "SUCCESS");

                if (state == "Thành công")
                {
                    await _seatService.BroadcastPaymentSeatsAsync(maDatCho, maGiaoDich, transactionType);
                    string detailUrl = $"/Booking/Lookup?maDatCho={maDatCho}";
                    string resultMessage = "Đã đối soát sao kê ngân hàng, xác nhận chuyển khoản và xuất vé, hóa đơn.";
                    if (transactionType == "DOI_VE")
                    {
                        using var request = new SqlCommand("SELECT MaYeuCau FROM dbo.YeuCauHuyDoiVe WHERE MaGiaoDichThuThem = @GD;", conn);
                        request.Parameters.AddWithValue("@GD", maGiaoDich);
                        var requestId = (await request.ExecuteScalarAsync())?.ToString();
                        if (requestId != null)
                        {
                            detailUrl = $"/Booking/ExchangeForm?maYeuCau={requestId}";
                            await _timeline.AddAsync("HUY_DOI_VE", requestId, "NV", maNV, tenNV,
                                "Xác nhận phụ phí và phát hành vé đổi", "Đã hoàn tất", maGiaoDich, true);
                        }
                        resultMessage = "Đã đối soát phụ phí đổi vé, chuyển trạng thái vé cũ và phát hành vé mới.";
                    }
                    else if (transactionType == "DICH_VU")
                    {
                        resultMessage = "Đã đối soát chuyển khoản cho dịch vụ bổ sung.";
                    }

                    await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                    {
                        maDatCho,
                        maGiaoDich,
                        status = "Thành công",
                        message = resultMessage
                    });

                    if (!string.IsNullOrEmpty(maKH))
                    {
                        await _notification.GuiAsync("KH", maKH, transactionType == "VE_MAY_BAY" ? "THANH_TOAN_THANH_CONG" : "DUYET_CHUYEN_KHOAN",
                            $"Chuyển khoản PNR {maDatCho} đã được duyệt",
                            resultMessage, detailUrl, maDatCho, "Thông tin", guiEmail: true);
                    }
                    TempData["Success"] = resultMessage;
                }
                else if (state is "Đã nhận tiền - quá hạn" or "Đã nhận tiền - sai số tiền")
                {
                    // Claude N2: nhánh riêng cho tiền về muộn / sai số tiền, KHÔNG báo nhầm "đã từ chối"
                    await _paymentService.HandleMoneyReceivedWithoutTicketAsync(
                        maGiaoDich, maDatCho, transactionType, state, soTienThucNhan ?? 0m, maGiaoDichNganHang, ClientIp());
                    TempData["Info"] = state == "Đã nhận tiền - quá hạn"
                        ? $"Đã ghi nhận tiền vào ({soTienThucNhan:N0}đ) cho {maGiaoDich} nhưng đơn đã quá hạn giữ chỗ — hệ thống đã tự lập lệnh hoàn tiền cho Thu ngân."
                        : $"Đã ghi nhận tiền vào ({soTienThucNhan:N0}đ) cho {maGiaoDich} nhưng không khớp số tiền phải thu — hệ thống đã tự lập lệnh hoàn tiền cho Thu ngân.";
                }
                else
                {
                    if (state == "Thất bại")
                        await _paymentService.BroadcastReleasedSeatsAsync(maDatCho);

                    string reasonText = string.IsNullOrWhiteSpace(lyDoTuChoi)
                        ? "Minh chứng chuyển khoản chưa hợp lệ, vui lòng kiểm tra lại."
                        : $"Minh chứng bị từ chối: {lyDoTuChoi.Trim()}";

                    await _hubContext.Clients.Group($"PAYMENT_{maDatCho}").SendAsync("PaymentStatusUpdated", new
                    {
                        maDatCho,
                        maGiaoDich,
                        status = state == "Chờ thanh toán" ? "Từ chối" : state,
                        message = reasonText
                    });

                    if (!string.IsNullOrEmpty(maKH))
                    {
                        await _notification.GuiAsync("KH", maKH, "TU_CHOI_CHUYEN_KHOAN",
                            $"Minh chứng chuyển khoản PNR {maDatCho} bị từ chối",
                            $"{reasonText} (Thu ngân: {tenNV}). Trạng thái hiện tại: {state}.",
                            $"/Booking/Payment?maDatCho={maDatCho}&maGD={maGiaoDich}", maDatCho, "Cảnh báo", guiEmail: true);
                    }
                    TempData["Success"] = $"Đã từ chối giao dịch {maGiaoDich} (trạng thái mới: {state}).";
                }
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Message;
            }
            return CashierQueueReturn(returnUrl, "vietqr");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/ThuNgan/RecordLatePayment")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecordLatePayment(string maGiaoDich, string maGiaoDichNganHang, decimal soTienThucNhan, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDich) || string.IsNullOrWhiteSpace(maGiaoDichNganHang) || soTienThucNhan <= 0)
            {
                TempData["Error"] = "Vui lòng nhập đầy đủ mã giao dịch, mã sao kê ngân hàng và số tiền thực nhận > 0.";
                return CashierQueueReturn(returnUrl, "hoantien");
            }

            string maNV = User.GetUserId()!;
            string tenNV = User.GetDisplayName();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string maDatCho = "", loaiGD = "VE_MAY_BAY";
                using (var q = new SqlCommand("SELECT MaDatCho, LoaiGiaoDich FROM dbo.GiaoDichThanhToan WHERE MaGiaoDich = @GD;", conn))
                {
                    q.Parameters.AddWithValue("@GD", maGiaoDich.Trim());
                    using var rd = await q.ExecuteReaderAsync();
                    if (await rd.ReadAsync()) { maDatCho = rd.GetString(0); loaiGD = rd.GetString(1); }
                }

                string finalState = "Đã nhận tiền - quá hạn";
                using (var cmd = new SqlCommand("dbo.sp_GhiNhanTienVeMuon", conn))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaGiaoDich", maGiaoDich.Trim());
                    cmd.Parameters.AddWithValue("@MaNV", maNV);
                    cmd.Parameters.AddWithValue("@MaGiaoDichNganHang", maGiaoDichNganHang.Trim());
                    cmd.Parameters.AddWithValue("@SoTienThucNhan", soTienThucNhan);
                    var res = await cmd.ExecuteScalarAsync();
                    if (res != null && res != DBNull.Value) finalState = res.ToString()!;
                }

                if (!string.IsNullOrEmpty(maDatCho))
                    await _paymentService.HandleMoneyReceivedWithoutTicketAsync(maGiaoDich.Trim(), maDatCho, loaiGD, finalState, soTienThucNhan, maGiaoDichNganHang.Trim(), ClientIp());

                await _audit.LogCriticalAsync("NV", maNV, tenNV, "RECORD_LATE_PAYMENT", "GiaoDichThanhToan", maGiaoDich.Trim(),
                    null, new { maDatCho, maGiaoDichNganHang, soTienThucNhan, finalState }, diaChiIp: ClientIp());
                TempData["Success"] = $"Đã ghi nhận tiền về muộn ({soTienThucNhan:N0}đ, BankRef: {maGiaoDichNganHang.Trim()}) và lập lệnh hoàn tiền chờ chi.";
            }
            catch (SqlException ex)
            {
                TempData["Error"] = ex.Message;
            }
            return CashierQueueReturn(returnUrl, "hoantien");
        }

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
        // 4.5. BÁN VÉ TẠI QUẦY (/Admin/BanVeQuay)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpGet("/Admin/BanVeQuay")]
        public IActionResult BanVeQuay()
        {
            ViewBag.Flights = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 60 MaChuyenBay, MaTuyenBay, MaSanBayDi, MaSanBayDen, NgayGioBay, GiaVeCoBan, SoGheTrong
                FROM dbo.vw_DanhSachChuyenBayChiTiet
                WHERE TrangThaiChuyenBay = N'Đang mở bán' AND SoGheTrong > 0 AND NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                ORDER BY NgayGioBay ASC;");

            ViewBag.CounterSales = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 30 pdc.MaDatCho, pdc.NgayDat, pdc.NguoiLienHe, pdc.SDTLienHe, pdc.TongTienSauGiam, pdc.TrangThai, pdc.MaNV_TaoDon,
                       ISNULL(nv.TenNV, N'Online') AS TenNVBan
                FROM dbo.PhieuDatCho pdc
                LEFT JOIN dbo.NhanVien nv ON pdc.MaNV_TaoDon = nv.MaNV
                WHERE pdc.KenhDat = N'QUẦY'
                ORDER BY pdc.NgayDat DESC;");

            ViewBag.SalesByStaff = DatabaseHelper.ExecuteQuery(@"
                SELECT nv.MaNV, nv.TenNV, COUNT(pdc.MaDatCho) AS SoDon, ISNULL(SUM(pdc.TongTienSauGiam), 0) AS DoanhSo
                FROM dbo.NhanVien nv
                LEFT JOIN dbo.PhieuDatCho pdc ON pdc.MaNV_TaoDon = nv.MaNV AND pdc.TrangThai = N'Đã thanh toán'
                WHERE nv.RoleID = 3
                GROUP BY nv.MaNV, nv.TenNV;");

            return View();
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
                User.GetUserId()!, User.GetDisplayName(), User.IsTeamLead(), ClientIp());
            TempData[ok ? "Success" : "Error"] = message;
            return RedirectToAction(nameof(BanVeQuay));
        }

        [Authorize(Policy = AuthPolicies.BanVe)]
        [HttpGet("/Admin/BanVeQuay/ReceiptPdf")]
        public async Task<IActionResult> CashReceiptPdf(string maDatCho)
        {
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT pdc.*, hd.MaHD, hd.TongTien, hd.PhuongThuc, hd.NgayThanhToan,
                       ISNULL(nv.TenNV + N' (' + pdc.MaNV_TaoDon + N')', N'Nhân viên Bán vé') AS NguoiThu
                FROM dbo.PhieuDatCho pdc
                LEFT JOIN dbo.HoaDon hd ON pdc.MaDatCho = hd.MaDatCho
                LEFT JOIN dbo.NhanVien nv ON pdc.MaNV_TaoDon = nv.MaNV
                WHERE pdc.MaDatCho = @PNR;", CommandType.Text, new SqlParameter("@PNR", maDatCho));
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

        // =========================================================================
        // 4.6. CA & ĐỐI SOÁT THU NGÂN (/Admin/KetCa)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/KetCa")]
        public IActionResult KetCa()
        {
            ViewBag.Shifts = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 40 kc.*, nv.TenNV, ISNULL(nvX.TenNV, N'Chưa xác nhận') AS TenNguoiXacNhan
                FROM dbo.KetCaThuNgan kc
                JOIN dbo.NhanVien nv ON kc.MaNV = nv.MaNV
                LEFT JOIN dbo.NhanVien nvX ON kc.NguoiXacNhan = nvX.MaNV
                ORDER BY kc.GioMoCa DESC;");
            return View();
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

        [Authorize(Policy = AuthPolicies.DuyetKetCa)]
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
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT kc.*, nv.TenNV, ISNULL(nvX.TenNV + N' (' + kc.NguoiXacNhan + N')', N'Chờ xác nhận') AS NguoiXacNhanTen
                FROM dbo.KetCaThuNgan kc
                JOIN dbo.NhanVien nv ON kc.MaNV = nv.MaNV
                LEFT JOIN dbo.NhanVien nvX ON kc.NguoiXacNhan = nvX.MaNV
                WHERE kc.MaKetCa = @Id;", CommandType.Text, new SqlParameter("@Id", id));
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

        // =========================================================================
        // 4.7. QUẢN LÝ HÓA ĐƠN VAT (/Admin/HoaDonVAT)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpGet("/Admin/HoaDonVAT")]
        public IActionResult HoaDonVAT() => RedirectToAction("ThuNgan", new { tab = "vat" });

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/HoaDonVAT/Issue")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> IssueVat(string maHD, string? returnUrl)
        {
            var (ok, msg) = await _wf.ApproveVatInvoiceAsync(maHD, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return CashierQueueReturn(returnUrl, "vat");
        }

        [Authorize(Policy = AuthPolicies.ThuNgan)]
        [HttpPost("/Admin/HoaDonVAT/Adjust")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdjustVat(string maHD, string lyDo, string? returnUrl)
        {
            var (ok, msg) = await _wf.AdjustOrCancelVatInvoiceAsync(maHD, lyDo, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return CashierQueueReturn(returnUrl, "vat");
        }

        // =========================================================================
        // 4.8. CHECK-IN SÂN BAY & BOARDING PASS (/Admin/CheckInQuay)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.SanBay)]
        [HttpGet("/Admin/CheckInQuay")]
        public IActionResult CheckInQuay(string? maChuyenBay = null, string? tuKhoa = null)
        {
            ViewBag.Flights = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 50 MaChuyenBay, MaTuyenBay, NgayGioBay, CongRaTau, QuayCheckIn, TrangThai
                FROM dbo.ChuyenBay
                WHERE NgayGioBay >= DATEADD(HOUR, -3, GETDATE()) AND NgayGioBay <= DATEADD(DAY, 7, GETDATE())
                ORDER BY NgayGioBay ASC;");

            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.TuKhoa = tuKhoa ?? "";

            if (!string.IsNullOrWhiteSpace(maChuyenBay) || !string.IsNullOrWhiteSpace(tuKhoa))
            {
                ViewBag.Passengers = DatabaseHelper.ExecuteQuery(@"
                    SELECT v.*, vm.HanhLyKyGuiThucTeKg, vm.PhiQuaCuoc, ISNULL(nv.TenNV, N'Online') AS TenNVCheckIn
                    FROM dbo.vw_ChiTietVeVaHanhKhach v
                    JOIN dbo.VeMayBay vm ON v.MaVe = vm.MaVe
                    LEFT JOIN dbo.NhanVien nv ON vm.MaNV_CheckIn = nv.MaNV
                    WHERE (@CB IS NULL OR @CB = '' OR v.MaChuyenBay = @CB)
                      AND (@TK IS NULL OR @TK = '' OR v.MaDatCho LIKE '%' + @TK + '%' OR v.MaVe LIKE '%' + @TK + '%' OR v.TenHanhKhach LIKE N'%' + @TK + N'%' OR v.SoGiayTo LIKE '%' + @TK + '%')
                    ORDER BY v.TrangThaiVe, v.SoGhe;",
                    CommandType.Text,
                    new SqlParameter("@CB", string.IsNullOrWhiteSpace(maChuyenBay) ? DBNull.Value : maChuyenBay.Trim().ToUpperInvariant()),
                    new SqlParameter("@TK", string.IsNullOrWhiteSpace(tuKhoa) ? DBNull.Value : tuKhoa.Trim()));
            }
            return View();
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

        // =========================================================================
        // 4.9. QUẢN LÝ NHÂN SỰ & KHÁCH HÀNG (ADMIN)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/NhanSu")]
        public IActionResult NhanSu()
        {
            ViewBag.Staff = DatabaseHelper.ExecuteQuery("SELECT nv.*, vt.TenRole FROM dbo.NhanVien nv JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID ORDER BY nv.RoleID, nv.MaNV;");
            ViewBag.Roles = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.VaiTro ORDER BY RoleID;");
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/NhanSu/Save")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStaff(string? maNV, string? tenNV, string? taiKhoan, string? email,
            string? sdt, string? chucVu, decimal luong, int roleID, bool laTruongNhom, string? caLamViec, string? matKhauMoi)
        {
            string admin = User.GetUserId()!;
            tenNV = tenNV?.Trim();
            taiKhoan = taiKhoan?.Trim();
            email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
            sdt = string.IsNullOrWhiteSpace(sdt) ? null : sdt.Trim();
            bool create = string.IsNullOrWhiteSpace(maNV);
            if (!ModelState.IsValid || string.IsNullOrEmpty(tenNV) || tenNV.Length > 60 ||
                string.IsNullOrEmpty(taiKhoan) || taiKhoan.Length > 50 || email?.Length > 100 ||
                (email != null && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)) ||
                (sdt != null && (sdt.Length is < 8 or > 15 || !sdt.All(char.IsAsciiDigit))) ||
                chucVu?.Length > 50 || caLamViec?.Length > 30 || luong is < 0 or > 1_000_000_000 ||
                (create && string.IsNullOrWhiteSpace(matKhauMoi)) || (matKhauMoi != null && matKhauMoi.Length is < 6 or > 100))
            {
                TempData["Error"] = "Vui lòng kiểm tra hồ sơ, vai trò, lương và mật khẩu (6–100 ký tự nếu đặt mới).";
                return RedirectToAction(nameof(NhanSu));
            }
            if (roleID != 1 && (string.Equals(maNV, admin, StringComparison.OrdinalIgnoreCase) || maNV == "NV001"))
            {
                TempData["Error"] = "Không thể hạ quyền của quản trị đang đăng nhập hoặc tài khoản gốc.";
                return RedirectToAction(nameof(NhanSu));
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            const string statement = """
                IF NOT EXISTS (SELECT 1 FROM dbo.VaiTro WHERE RoleID=@Role)
                    THROW 51150,N'Vai trò không tồn tại.',1;
                IF EXISTS (SELECT 1 FROM dbo.NhanVien WHERE TaiKhoan=@TK AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51151,N'Tài khoản đã được sử dụng.',1;
                IF @Email IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.NhanVien WHERE Email=@Email AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51152,N'Email đã được sử dụng.',1;
                IF @SDT IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.NhanVien WHERE SDT=@SDT AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51153,N'Số điện thoại đã được sử dụng.',1;

                IF @Ma IS NULL
                BEGIN
                    DECLARE @Next int;
                    SELECT @Next=ISNULL(MAX(TRY_CONVERT(int,SUBSTRING(MaNV,3,8))),0)+1 FROM dbo.NhanVien WITH (UPDLOCK,HOLDLOCK);
                    SET @Ma = 'NV'+CASE WHEN @Next<1000 THEN RIGHT('000'+CONVERT(varchar(8),@Next),3) ELSE CONVERT(varchar(8),@Next) END;
                    INSERT dbo.NhanVien (MaNV,TenNV,SDT,Email,ChucVu,Luong,TaiKhoan,MatKhau,RoleID,LaTruongNhom,CaLamViec)
                    VALUES (@Ma,@Ten,@SDT,@Email,@CV,@Luong,@TK,@Pwd,@Role,@Lead,@Ca);
                END
                ELSE
                BEGIN
                    UPDATE dbo.NhanVien SET TenNV=@Ten, SDT=@SDT, Email=@Email, ChucVu=@CV, Luong=@Luong,
                       TaiKhoan=@TK, RoleID=@Role, LaTruongNhom=@Lead, CaLamViec=@Ca, MatKhau=COALESCE(@Pwd,MatKhau)
                    WHERE MaNV=@Ma;
                    IF @@ROWCOUNT=0 THROW 51154,N'Không tìm thấy hồ sơ nhân sự.',1;
                END;
                SELECT @Ma;
                """;
            try
            {
                using var cmd = new SqlCommand(statement, conn, tx);
                cmd.Parameters.Add("@Ma", SqlDbType.VarChar, 10).Value = create ? DBNull.Value : maNV!;
                cmd.Parameters.AddWithValue("@Ten", tenNV);
                cmd.Parameters.AddWithValue("@TK", taiKhoan);
                cmd.Parameters.AddWithValue("@Role", roleID);
                cmd.Parameters.AddWithValue("@Lead", laTruongNhom);
                cmd.Parameters.Add("@Luong", SqlDbType.Money).Value = luong;
                cmd.Parameters.Add("@Email", SqlDbType.VarChar, 100).Value = (object?)email ?? DBNull.Value;
                cmd.Parameters.Add("@SDT", SqlDbType.VarChar, 15).Value = (object?)sdt ?? DBNull.Value;
                cmd.Parameters.Add("@CV", SqlDbType.NVarChar, 50).Value = string.IsNullOrWhiteSpace(chucVu) ? DBNull.Value : chucVu.Trim();
                cmd.Parameters.Add("@Ca", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(caLamViec) ? DBNull.Value : caLamViec.Trim();
                cmd.Parameters.Add("@Pwd", SqlDbType.VarChar, 255).Value = string.IsNullOrWhiteSpace(matKhauMoi)
                    ? DBNull.Value : PasswordHasherService.HashPassword(matKhauMoi);
                string id = (string)(await cmd.ExecuteScalarAsync())!;
                tx.Commit();
                await _audit.LogAsync("NV", admin, User.GetDisplayName(), create ? "CREATE_STAFF" : "UPDATE_STAFF",
                    "NhanVien", id, null, new { tenNV, taiKhoan, roleID, laTruongNhom, luong }, ClientIp());
                TempData["Success"] = $"Đã lưu hồ sơ {id}.";
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627 or 1205 or >= 51150 and <= 51154)
            {
                TempData["Error"] = ex.Number is 2601 or 2627 ? "Tài khoản, email hoặc số điện thoại vừa được sử dụng."
                    : ex.Number == 1205 ? "Hồ sơ đang được cập nhật ở phiên khác. Vui lòng thử lại." : ex.Message;
            }
            return RedirectToAction(nameof(NhanSu));
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/KhachHang")]
        public IActionResult KhachHang(string? q = null)
        {
            ViewBag.Q = q ?? "";
            ViewBag.Customers = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 100 kh.*,
                       (SELECT COUNT(*) FROM dbo.PhieuDatCho p WHERE p.MaKH = kh.MaKH) AS SoDonDat
                FROM dbo.KhachHang kh
                WHERE (@Q IS NULL OR @Q = '' OR kh.TenKH LIKE N'%' + @Q + N'%' OR kh.SDT LIKE '%' + @Q + '%' OR kh.Email LIKE '%' + @Q + '%' OR kh.MaKH LIKE '%' + @Q + '%')
                ORDER BY kh.NgayDangKy DESC;",
                CommandType.Text, new SqlParameter("@Q", string.IsNullOrWhiteSpace(q) ? DBNull.Value : q.Trim()));
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhachHang/ToggleLock")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleCustomerLock(string maKH, string? lyDoKhoa)
        {
            DatabaseHelper.ExecuteNonQuery(@"
                UPDATE dbo.KhachHang
                SET TrangThaiKhoa = CASE WHEN TrangThaiKhoa = 1 THEN 0 ELSE 1 END,
                    LyDoKhoa = CASE WHEN TrangThaiKhoa = 0 THEN @LyDo ELSE NULL END,
                    KhoaDenLuc = NULL, SoLanSaiMatKhau = 0
                WHERE MaKH = @Ma;",
                CommandType.Text,
                new SqlParameter("@LyDo", string.IsNullOrWhiteSpace(lyDoKhoa) ? "Khóa bởi Ban Giám Đốc" : lyDoKhoa.Trim()),
                new SqlParameter("@Ma", maKH));
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_CUSTOMER_LOCK", "KhachHang", maKH, null, new { lyDoKhoa }, ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái khóa của khách hàng {maKH}.";
            return RedirectToAction("KhachHang");
        }
    }
}
