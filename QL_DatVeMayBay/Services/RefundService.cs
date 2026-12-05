using Microsoft.Data.SqlClient;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public record CancelRequestCreateResult(bool Success, int MaYeuCau, string? AssignedStaffName, string Message);
    public record WorkflowActionResult(bool Ok, string Message);

    public interface IRefundService
    {
        Task<CancelRequestCreateResult> SubmitCancelRequestAsync(
            string maVe, string lyDo, string? taiKhoanNhanHoan, string maKH, string tenKH, bool doSuCoChuyenBay = false, string? ipAddress = null);

        Task<CancelRequestCreateResult> SubmitRescheduleRequestAsync(
            string maVeCu, string maChuyenBayMoi, int maGheMoi, string maHangGheMoi, string? lyDo, string maKH, string tenKH, bool doSuCoChuyenBay = false, string? ipAddress = null);

        Task<WorkflowActionResult> CustomerCancelOwnRequestAsync(int maYeuCau, string maKH, string tenKH, string? ip);
        Task<WorkflowActionResult> CustomerRateRequestAsync(int maYeuCau, string maKH, int sao, string? nhanXet);
        Task<WorkflowActionResult> StaffAcceptRequestAsync(int maYeuCau, string maNV, string tenNV, string? ip);
        Task<WorkflowActionResult> StaffRequestMoreInfoAsync(int maYeuCau, string maNV, string tenNV, string noiDungYeuCau, string? ip);
        Task<WorkflowActionResult> StaffApproveOrEscalateAsync(
            int maYeuCau, string maNV, string tenNV, bool isTeamLeadOrOps, decimal? phiPhatDieuChinh, string? lyDoNgoaiLe, string? ghiChu, string? ip);
        Task<WorkflowActionResult> StaffRejectRequestAsync(int maYeuCau, string maNV, string tenNV, string lyDoTuChoi, string? ip);
        Task<WorkflowActionResult> CashierDisburseRefundAsync(int maHoanTien, string maNV, string tenNV, string phuongThuc, string maGiaoDichChi, string? ghiChu, string? ip);
    }

    public class RefundService : IRefundService
    {
        private readonly string _connStr;
        private readonly IAssignmentService _assignment;
        private readonly INotificationService _notification;
        private readonly ITimelineService _timeline;
        private readonly IAuditService _audit;
        private readonly IPricingService _pricing;
        private readonly ISeatService _seatService;
        private readonly IPaymentGateway _gateway;

        public RefundService(
            IConfiguration config,
            IAssignmentService assignment,
            INotificationService notification,
            ITimelineService timeline,
            IAuditService audit,
            IPricingService pricing,
            ISeatService seatService,
            IPaymentGateway gateway)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _assignment = assignment;
            _notification = notification;
            _timeline = timeline;
            _audit = audit;
            _pricing = pricing;
            _seatService = seatService;
            _gateway = gateway;
        }

        public async Task<CancelRequestCreateResult> SubmitCancelRequestAsync(
            string maVe, string lyDo, string? taiKhoanNhanHoan, string maKH, string tenKH, bool doSuCoChuyenBay = false, string? ipAddress = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string? trangThaiVe = null, maDatCho = null;
            using (var cmdCheck = new SqlCommand(@"
                SELECT v.TrangThai, v.MaDatCho FROM dbo.VeMayBay v WITH (UPDLOCK)
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                WHERE v.MaVe = @MaVe AND (@SuCo = 1 OR (cb.NgayGioBay > GETDATE()
                  AND cb.TrangThai NOT IN (N'Đã cất cánh', N'Đã hạ cánh', N'Đã hủy')));", conn, tx))
            {
                cmdCheck.Parameters.AddWithValue("@MaVe", maVe);
                cmdCheck.Parameters.AddWithValue("@SuCo", doSuCoChuyenBay);
                using var rd = await cmdCheck.ExecuteReaderAsync();
                if (await rd.ReadAsync()) { trangThaiVe = rd.GetString(0); maDatCho = rd.GetString(1); }
            }

            if (trangThaiVe != "Đã xuất vé")
                return new CancelRequestCreateResult(false, 0, null, "Vé không đủ điều kiện gửi yêu cầu hủy (đã Check-in, đã hủy hoặc đã đổi).");

            using (var cmdDup = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe
                WHERE MaVe = @MaVe AND TrangThai NOT IN (N'Đã hoàn tất', N'Bị từ chối', N'Khách đã hủy yêu cầu');", conn, tx))
            {
                cmdDup.Parameters.AddWithValue("@MaVe", maVe);
                if (Convert.ToInt32(await cmdDup.ExecuteScalarAsync()) > 0)
                    return new CancelRequestCreateResult(false, 0, null, "Vé này đang có yêu cầu hủy/đổi đang xử lý. Vui lòng theo dõi tiến độ!");
            }

            decimal giaGoc = 0m, phanTram = 0m, tienHoan = 0m, phiPhat = 0m, gioConLai = 0m;
            using (var cmdCalc = new SqlCommand("SELECT GiaVeGoc, GioConLai, PhanTramHoan, SoTienHoan, PhiPhat FROM dbo.fn_TinhTienHoanTraHuyVe(@MaVe);", conn, tx))
            {
                cmdCalc.Parameters.AddWithValue("@MaVe", maVe);
                using var rd = await cmdCalc.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    giaGoc = rd.GetDecimal(0); gioConLai = rd.GetDecimal(1);
                    phanTram = rd.GetDecimal(2); tienHoan = rd.GetDecimal(3); phiPhat = rd.GetDecimal(4);
                }
            }

            if (doSuCoChuyenBay) { phanTram = 100m; tienHoan = giaGoc; phiPhat = 0m; }

            string ghiChu = $"Trước giờ bay {gioConLai:0.0} giờ. Dự kiến hoàn {phanTram:0}%."
                + (doSuCoChuyenBay ? " [Miễn phí 100% do sự cố hãng]" : "");

            const string insSql = @"
                INSERT INTO dbo.YeuCauHuyDoiVe
                (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, TaiKhoanNhanHoan, DoSuCoChuyenBay, PhanTramHoan, SoTienGoc, PhiPhat, SoTienHoan, TrangThai, MaNVXuLy, GhiChu)
                OUTPUT INSERTED.MaYeuCau
                VALUES
                (@MaVe, N'Hủy vé', GETDATE(), @LyDo, @TK, @SuCo, @PT, @Goc, @Phat, @Hoan, N'Chờ tiếp nhận', NULL, @GhiChu);";
            using var cmdIns = new SqlCommand(insSql, conn, tx);
            cmdIns.Parameters.AddWithValue("@MaVe", maVe);
            cmdIns.Parameters.AddWithValue("@LyDo", string.IsNullOrWhiteSpace(lyDo) ? "Khách thay đổi kế hoạch" : lyDo.Trim());
            cmdIns.Parameters.AddWithValue("@TK", string.IsNullOrWhiteSpace(taiKhoanNhanHoan) ? DBNull.Value : taiKhoanNhanHoan.Trim());
            cmdIns.Parameters.AddWithValue("@SuCo", doSuCoChuyenBay);
            cmdIns.Parameters.AddWithValue("@PT", phanTram);
            cmdIns.Parameters.AddWithValue("@Goc", giaGoc);
            cmdIns.Parameters.AddWithValue("@Phat", phiPhat);
            cmdIns.Parameters.AddWithValue("@Hoan", tienHoan);
            cmdIns.Parameters.AddWithValue("@GhiChu", ghiChu);
            int maYC = Convert.ToInt32(await cmdIns.ExecuteScalarAsync());
            tx.Commit();

            await _timeline.AddAsync("HUY_DOI_VE", maYC.ToString(), "KH", maKH, tenKH,
                "Gửi yêu cầu hủy vé & hoàn tiền", "Chờ tiếp nhận",
                $"Lý do: {lyDo}. Dự kiến hoàn: {tienHoan:N0}đ ({phanTram:0}%).", true);

            var assign = await _assignment.PhanCongTuDongAsync(
                "HUY_DOI_VE", maYC.ToString(), targetRoleId: 4,
                tieuDeThongBao: $"Yêu cầu HỦY VÉ #{maYC} ({maVe})",
                noiDungThongBao: $"Khách {tenKH} yêu cầu hủy vé {maVe} (PNR {maDatCho}). Dự kiến hoàn {tienHoan:N0}đ.",
                duongDanXuLy: $"/Admin/YeuCau/ChiTiet/{maYC}", slaMinutesOverride: 1440);

            if (!string.IsNullOrEmpty(assign.MaNVDuocGiao))
            {
                using var cmdUpNV = new SqlCommand("UPDATE dbo.YeuCauHuyDoiVe SET MaNVXuLy = @NV WHERE MaYeuCau = @Id;", conn);
                cmdUpNV.Parameters.AddWithValue("@NV", assign.MaNVDuocGiao);
                cmdUpNV.Parameters.AddWithValue("@Id", maYC);
                await cmdUpNV.ExecuteNonQueryAsync();
            }

            await _notification.GuiAsync("KH", maKH, "YEU_CAU_HUY_VE",
                $"Đã nhận yêu cầu hủy vé #{maYC}",
                $"Yêu cầu hủy vé {maVe} đã được phân công cho nhân viên CSKH {assign.TenNVDuocGiao ?? "trực ca"}. Vé vẫn giữ nguyên cho đến khi được thẩm định & phê duyệt.",
                $"/Booking/CancellationForm?maYeuCau={maYC}", maYC.ToString(), "Thông tin", guiEmail: true);

            await _audit.LogAsync("KH", maKH, tenKH, "SUBMIT_CANCEL_REQUEST", "YeuCauHuyDoiVe", maYC.ToString(),
                null, new { maVe, maDatCho, tienHoan, phiPhat, assign.MaNVDuocGiao }, ipAddress);

            return new CancelRequestCreateResult(true, maYC, assign.TenNVDuocGiao,
                $"Đã gửi yêu cầu hủy vé #{maYC}! Nhân viên CSKH {assign.TenNVDuocGiao ?? "phụ trách"} đã nhận thông báo thẩm định (SLA 24h).");
        }

        public async Task<CancelRequestCreateResult> SubmitRescheduleRequestAsync(
            string maVeCu, string maChuyenBayMoi, int maGheMoi, string maHangGheMoi, string? lyDo, string maKH, string tenKH, bool doSuCoChuyenBay = false, string? ipAddress = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            decimal giaVeCu;
            string maDatCho, oldRoute, loaiHanhKhach;
            string? maGoiGia = null;
            using (var q = new SqlCommand(@"
                SELECT (v.GiaVe - ISNULL(v.GiamPhanBo, 0)) AS GiaThucTra, v.MaDatCho, cb.MaTuyenBay, v.LoaiHanhKhach, v.MaGoiGia
                FROM dbo.VeMayBay v WITH (UPDLOCK)
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                WHERE v.MaVe = @V AND v.TrangThai = N'Đã xuất vé' AND v.MaChuyenBay <> @Moi
                  AND (@SuCo = 1 OR (cb.NgayGioBay >= DATEADD(HOUR, 24, GETDATE())
                    AND cb.TrangThai NOT IN (N'Đã cất cánh', N'Đã hạ cánh', N'Đã hủy')));", conn, tx))
            {
                q.Parameters.AddWithValue("@V", maVeCu);
                q.Parameters.AddWithValue("@Moi", maChuyenBayMoi);
                q.Parameters.AddWithValue("@SuCo", doSuCoChuyenBay);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync())
                    return new CancelRequestCreateResult(false, 0, null, "Chỉ đổi vé đã xuất sang chuyến khác, từ 24 giờ trước giờ bay.");
                giaVeCu = rd.GetDecimal(0);
                maDatCho = rd.GetString(1);
                oldRoute = rd.GetString(2);
                loaiHanhKhach = rd.GetString(3);
                maGoiGia = rd.IsDBNull(4) ? null : rd.GetString(4);
            }
            bool choPhepDoiGoi = true;
            decimal? phiDoiGoi = null;
            if (!string.IsNullOrEmpty(maGoiGia))
            {
                using var qGoi = new SqlCommand("SELECT ChoPhepDoi, PhiDoi FROM dbo.GoiGia WHERE MaGoi = @G;", conn, tx);
                qGoi.Parameters.AddWithValue("@G", maGoiGia);
                using var rdGoi = await qGoi.ExecuteReaderAsync();
                if (await rdGoi.ReadAsync())
                {
                    choPhepDoiGoi = rdGoi.GetBoolean(0);
                    phiDoiGoi = rdGoi.GetDecimal(1);
                }
            }
            if (!choPhepDoiGoi && !doSuCoChuyenBay)
                return new CancelRequestCreateResult(false, 0, null, $"Gói giá '{maGoiGia}' của vé không hỗ trợ đổi chuyến bay (ngoại trừ trường hợp hãng điều chỉnh lịch bay).");
            using (var pending = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe WHERE MaVe = @V
                  AND TrangThai NOT IN (N'Đã hoàn tất', N'Bị từ chối', N'Khách đã hủy yêu cầu');", conn, tx))
            {
                pending.Parameters.AddWithValue("@V", maVeCu);
                if (Convert.ToInt32(await pending.ExecuteScalarAsync()) > 0)
                    return new CancelRequestCreateResult(false, 0, null, "Vé đã có yêu cầu hủy hoặc đổi đang xử lý.");
            }
            if (loaiHanhKhach == "Em bé")
                return new CancelRequestCreateResult(false, 0, null, "Liên hệ CSKH để đổi vé em bé cùng hành khách đi kèm.");

            decimal classFare;
            bool isIntlMoi;
            using (var qNew = new SqlCommand(@"
                SELECT dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, g.MaHangGhe), g.MaHangGhe,
                       CAST(CASE WHEN sb1.QuocGia <> N'Việt Nam' OR sb2.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS bit)
                FROM dbo.ChuyenBay cb JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                JOIN dbo.SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay JOIN dbo.SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
                JOIN dbo.GheNgoi g ON g.MaMayBay = cb.MaMayBay AND g.MaGhe = @Ghe AND g.TrangThai = 1
                WHERE cb.MaChuyenBay = @CB AND cb.MaTuyenBay = @Tuyen AND cb.TrangThai = N'Đang mở bán'
                  AND cb.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                  AND NOT EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x WHERE x.MaChuyenBayMoi = @CB AND x.MaGheMoi = @Ghe)
                  AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay v WHERE v.MaChuyenBay = @CB AND v.MaGhe = @Ghe
                    AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in'));", conn, tx))
            {
                qNew.Parameters.AddWithValue("@CB", maChuyenBayMoi);
                qNew.Parameters.AddWithValue("@Tuyen", oldRoute);
                qNew.Parameters.AddWithValue("@Ghe", maGheMoi);
                using var rd = await qNew.ExecuteReaderAsync();
                if (!await rd.ReadAsync())
                    return new CancelRequestCreateResult(false, 0, null, "Chọn ghế còn trống trên chuyến cùng tuyến đang mở bán và còn trên 60 phút.");
                classFare = rd.GetDecimal(0);
                maHangGheMoi = rd.GetString(1);
                isIntlMoi = rd.GetBoolean(2);
            }

            decimal taxMoi = await _pricing.GetTaxFeeAsync(isIntlMoi, loaiHanhKhach);
            decimal giaVeMoi = (loaiHanhKhach == "Trẻ em" ? FlightPricingHelper.ChildFare(classFare, isIntlMoi) : classFare) + taxMoi;
            decimal chenhLech = doSuCoChuyenBay ? 0m : Math.Max(0m, giaVeMoi - giaVeCu);
            decimal phiDoi = (doSuCoChuyenBay || maHangGheMoi is "BUS" or "FIR")
                ? 0m
                : (phiDoiGoi ?? await _pricing.GetSystemConfigDecimalAsync("PhiDoiEco", FlightPricingHelper.EcoRescheduleFee));

            const string insSql = @"
                INSERT INTO dbo.YeuCauHuyDoiVe
                (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, MaChuyenBayMoi, MaGheMoi, MaHangGheMoi, DoSuCoChuyenBay, SoTienGoc, PhiPhat, PhiChenhLech, GiaVeMoi, ThueVeMoi, TrangThai, MaNVXuLy, GhiChu)
                OUTPUT INSERTED.MaYeuCau
                VALUES
                (@MaVe, N'Đổi vé', GETDATE(), @LyDo, @CBMoi, @GheMoi, @HangMoi, @SuCo, @GiaCu, @PhiDoi, @ChenhLech, @GiaMoi, @ThueMoi, N'Chờ tiếp nhận', NULL, @GhiChu);";
            using var cmdIns = new SqlCommand(insSql, conn, tx);
            cmdIns.Parameters.AddWithValue("@MaVe", maVeCu);
            cmdIns.Parameters.AddWithValue("@LyDo", string.IsNullOrWhiteSpace(lyDo) ? $"Đổi sang chuyến {maChuyenBayMoi}" : lyDo.Trim());
            cmdIns.Parameters.AddWithValue("@CBMoi", maChuyenBayMoi);
            cmdIns.Parameters.AddWithValue("@GheMoi", maGheMoi);
            cmdIns.Parameters.AddWithValue("@HangMoi", maHangGheMoi);
            cmdIns.Parameters.AddWithValue("@SuCo", doSuCoChuyenBay);
            cmdIns.Parameters.AddWithValue("@GiaCu", giaVeCu);
            cmdIns.Parameters.AddWithValue("@PhiDoi", phiDoi);
            cmdIns.Parameters.AddWithValue("@ChenhLech", chenhLech);
            cmdIns.Parameters.AddWithValue("@GiaMoi", giaVeMoi);
            cmdIns.Parameters.AddWithValue("@ThueMoi", taxMoi);
            cmdIns.Parameters.AddWithValue("@GhiChu", $"Đổi sang {maChuyenBayMoi} ({maHangGheMoi}) | Phí đổi {phiDoi:N0}đ + Chênh lệch {chenhLech:N0}đ");
            int maYC = Convert.ToInt32(await cmdIns.ExecuteScalarAsync());
            tx.Commit();

            await _timeline.AddAsync("HUY_DOI_VE", maYC.ToString(), "KH", maKH, tenKH,
                $"Gửi yêu cầu đổi vé sang chuyến {maChuyenBayMoi}", "Chờ tiếp nhận",
                $"Tổng thu thêm dự kiến: {(phiDoi + chenhLech):N0}đ.", true);

            var assign = await _assignment.PhanCongTuDongAsync(
                "HUY_DOI_VE", maYC.ToString(), targetRoleId: 4,
                tieuDeThongBao: $"Yêu cầu ĐỔI VÉ #{maYC} ({maVeCu} → {maChuyenBayMoi})",
                noiDungThongBao: $"Khách {tenKH} yêu cầu đổi vé {maVeCu} sang {maChuyenBayMoi}. Thu thêm dự kiến: {(phiDoi + chenhLech):N0}đ.",
                duongDanXuLy: $"/Admin/YeuCau/ChiTiet/{maYC}", slaMinutesOverride: 1440);

            if (!string.IsNullOrEmpty(assign.MaNVDuocGiao))
            {
                using var cmdUpNV = new SqlCommand("UPDATE dbo.YeuCauHuyDoiVe SET MaNVXuLy = @NV WHERE MaYeuCau = @Id;", conn);
                cmdUpNV.Parameters.AddWithValue("@NV", assign.MaNVDuocGiao);
                cmdUpNV.Parameters.AddWithValue("@Id", maYC);
                await cmdUpNV.ExecuteNonQueryAsync();
            }

            await _notification.GuiAsync("KH", maKH, "YEU_CAU_DOI_VE",
                $"Đã nhận yêu cầu đổi vé #{maYC}",
                $"Yêu cầu đổi vé {maVeCu} sang {maChuyenBayMoi} đang được nhân viên CSKH {assign.TenNVDuocGiao ?? "trực ca"} thẩm định.",
                $"/Booking/ExchangeForm?maYeuCau={maYC}", maYC.ToString(), "Thông tin", guiEmail: true);

            await _audit.LogAsync("KH", maKH, tenKH, "SUBMIT_RESCHEDULE_REQUEST", "YeuCauHuyDoiVe", maYC.ToString(),
                null, new { maVeCu, maChuyenBayMoi, maGheMoi, phiDoi, chenhLech }, ipAddress);

            return new CancelRequestCreateResult(true, maYC, assign.TenNVDuocGiao,
                $"Đã gửi yêu cầu đổi vé #{maYC}! Nhân viên CSKH {assign.TenNVDuocGiao ?? "phụ trách"} đã nhận thông báo xử lý.");
        }

        public async Task<WorkflowActionResult> CustomerCancelOwnRequestAsync(int maYeuCau, string maKH, string tenKH, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                UPDATE yc
                SET yc.TrangThai = N'Khách đã hủy yêu cầu', yc.NgayXuLy = GETDATE()
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id AND pdc.MaKH = @KH
                  AND yc.TrangThai IN (N'Chờ tiếp nhận', N'Đang chờ duyệt', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ khách bổ sung');", conn);
            cmd.Parameters.AddWithValue("@Id", maYeuCau);
            cmd.Parameters.AddWithValue("@KH", maKH);
            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows == 0) return new WorkflowActionResult(false, "Không thể hủy yêu cầu (đã được duyệt hoặc không thuộc quyền sở hữu).");

            await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Hoàn tất", null, "Khách tự rút yêu cầu");
            await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "KH", maKH, tenKH, "Khách hàng hủy yêu cầu trước khi duyệt", "Khách đã hủy yêu cầu", null, true);
            await _audit.LogAsync("KH", maKH, tenKH, "WITHDRAW_REQUEST", "YeuCauHuyDoiVe", maYeuCau.ToString(), null, null, ip);
            return new WorkflowActionResult(true, $"Đã hủy yêu cầu #{maYeuCau}. Vé của bạn vẫn giữ nguyên hiệu lực!");
        }

        public async Task<WorkflowActionResult> CustomerRateRequestAsync(int maYeuCau, string maKH, int sao, string? nhanXet)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                UPDATE yc SET yc.DanhGiaSao = @Sao, yc.NhanXetKhach = @NX
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id AND pdc.MaKH = @KH AND yc.TrangThai = N'Đã hoàn tất';", conn);
            cmd.Parameters.AddWithValue("@Sao", Math.Clamp(sao, 1, 5));
            cmd.Parameters.AddWithValue("@NX", string.IsNullOrWhiteSpace(nhanXet) ? DBNull.Value : nhanXet.Trim());
            cmd.Parameters.AddWithValue("@Id", maYeuCau);
            cmd.Parameters.AddWithValue("@KH", maKH);
            int rows = await cmd.ExecuteNonQueryAsync();
            return rows > 0 ? new WorkflowActionResult(true, "Cảm ơn bạn đã đánh giá chất lượng xử lý!") : new WorkflowActionResult(false, "Chỉ đánh giá được yêu cầu đã hoàn tất.");
        }

        public async Task<WorkflowActionResult> StaffAcceptRequestAsync(int maYeuCau, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string? maKH = null;
            using (var q = new SqlCommand(@"
                SELECT pdc.MaKH FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id;", conn))
            {
                q.Parameters.AddWithValue("@Id", maYeuCau);
                maKH = (await q.ExecuteScalarAsync())?.ToString();
            }

            using var cmd = new SqlCommand(@"
                UPDATE dbo.YeuCauHuyDoiVe
                SET TrangThai = N'Đang thẩm định',
                    MaNVXuLy = @NV,
                    MaNVTiepNhan = ISNULL(MaNVTiepNhan, @NV),
                    NgayTiepNhan = ISNULL(NgayTiepNhan, GETDATE())
                WHERE MaYeuCau = @Id AND TrangThai IN (N'Chờ tiếp nhận', N'Đang chờ duyệt', N'Đã tiếp nhận', N'Chờ khách bổ sung');", conn);
            cmd.Parameters.AddWithValue("@NV", maNV);
            cmd.Parameters.AddWithValue("@Id", maYeuCau);
            if (await cmd.ExecuteNonQueryAsync() == 0)
                return new WorkflowActionResult(false, "Yêu cầu không ở trạng thái có thể tiếp nhận.");

            await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Đang xử lý", maNV, $"Tiếp nhận bởi {tenNV}");
            await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                "Tiếp nhận và bắt đầu thẩm định hồ sơ", "Đang thẩm định", null, true);

            if (!string.IsNullOrEmpty(maKH))
            {
                await _notification.GuiAsync("KH", maKH, "TIEP_NHAN_YEU_CAU",
                    $"Yêu cầu #{maYeuCau} đã được tiếp nhận",
                    $"Chuyên viên CSKH {tenNV} ({maNV}) đã tiếp nhận và đang thẩm định hồ sơ của bạn.",
                    $"/Booking/CancellationForm?maYeuCau={maYeuCau}", maYeuCau.ToString());
            }

            await _audit.LogAsync("NV", maNV, tenNV, "ACCEPT_REQUEST", "YeuCauHuyDoiVe", maYeuCau.ToString(), null, new { TrangThai = "Đang thẩm định" }, ip);
            return new WorkflowActionResult(true, $"Bạn đã tiếp nhận xử lý yêu cầu #{maYeuCau}.");
        }

        public async Task<WorkflowActionResult> StaffRequestMoreInfoAsync(int maYeuCau, string maNV, string tenNV, string noiDungYeuCau, string? ip)
        {
            if (string.IsNullOrWhiteSpace(noiDungYeuCau))
                return new WorkflowActionResult(false, "Vui lòng nhập nội dung cần khách bổ sung.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string? maKH = null;
            using (var q = new SqlCommand(@"
                SELECT pdc.MaKH FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id;", conn))
            {
                q.Parameters.AddWithValue("@Id", maYeuCau);
                maKH = (await q.ExecuteScalarAsync())?.ToString();
            }

            using var cmd = new SqlCommand("UPDATE dbo.YeuCauHuyDoiVe SET TrangThai = N'Chờ khách bổ sung', GhiChu = ISNULL(GhiChu, N'') + N' | Yêu cầu bổ sung: ' + @ND WHERE MaYeuCau = @Id;", conn);
            cmd.Parameters.AddWithValue("@ND", noiDungYeuCau.Trim());
            cmd.Parameters.AddWithValue("@Id", maYeuCau);
            await cmd.ExecuteNonQueryAsync();

            await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Chờ khách bổ sung", maNV, noiDungYeuCau);
            await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV, "Yêu cầu khách hàng bổ sung thông tin", "Chờ khách bổ sung", noiDungYeuCau.Trim(), true);

            if (!string.IsNullOrEmpty(maKH))
            {
                await _notification.GuiAsync("KH", maKH, "BO_SUNG_HO_SO",
                    $"Yêu cầu #{maYeuCau} cần bổ sung thông tin",
                    $"CSKH {tenNV} nhắn: {noiDungYeuCau.Trim()}. Vui lòng phản hồi qua hộp chat Hỗ trợ trực tuyến.",
                    "/HoTro", maYeuCau.ToString(), "Cảnh báo", guiEmail: true);
            }

            await _audit.LogAsync("NV", maNV, tenNV, "REQUEST_MORE_INFO", "YeuCauHuyDoiVe", maYeuCau.ToString(), null, new { noiDungYeuCau }, ip);
            return new WorkflowActionResult(true, "Đã gửi yêu cầu bổ sung thông tin cho khách hàng.");
        }

        public async Task<WorkflowActionResult> StaffApproveOrEscalateAsync(
            int maYeuCau, string maNV, string tenNV, bool isTeamLeadOrOps, decimal? phiPhatDieuChinh, string? lyDoNgoaiLe, string? ghiChu, string? ip)
        {
            decimal threshold = await _pricing.GetSystemConfigDecimalAsync("NguongDuyetHoanTien", 5000000m);

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string? loaiYC = null, maVe = null, maDatCho = null, maKH = null, maCB = null, tkHoan = null, maCBMoi = null, maHangMoi = null;
            string? maNVTiepNhan = null, ycTrangThai = null;
            int maGheCu = 0, maGheMoi = 0;
            decimal giaGoc = 0m, phiPhat = 0m, soTienHoan = 0m, phiChenhLech = 0m, netPaid = 0m;
            bool coNgoaiLe = false;

            using (var q = new SqlCommand(@"
                SELECT yc.LoaiYeuCau, yc.MaVe, v.MaDatCho, pdc.MaKH, v.MaChuyenBay, ISNULL(v.MaGhe, 0),
                       yc.SoTienGoc, yc.PhiPhat, yc.SoTienHoan, yc.PhiChenhLech, yc.TaiKhoanNhanHoan,
                       yc.MaChuyenBayMoi, ISNULL(yc.MaGheMoi, 0), ISNULL(yc.MaHangGheMoi, 'ECO'), yc.CoNgoaiLePhi,
                       v.TrangThai, cb.NgayGioBay, yc.DoSuCoChuyenBay, yc.MaNVTiepNhan, yc.TrangThai AS YcTrangThai,
                       CASE WHEN v.GiaVe > ISNULL(v.GiamPhanBo, 0) THEN v.GiaVe - ISNULL(v.GiamPhanBo, 0) ELSE 0 END AS NetPaid
                FROM dbo.YeuCauHuyDoiVe yc WITH (UPDLOCK)
                JOIN dbo.VeMayBay v WITH (UPDLOCK) ON yc.MaVe = v.MaVe
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id AND yc.TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ duyệt');", conn, tx))
            {
                q.Parameters.AddWithValue("@Id", maYeuCau);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return new WorkflowActionResult(false, "Không tìm thấy yêu cầu.");
                loaiYC = rd.GetString(0); maVe = rd.GetString(1); maDatCho = rd.GetString(2); maKH = rd.GetString(3);
                maCB = rd.GetString(4); maGheCu = rd.GetInt32(5);
                giaGoc = rd.GetDecimal(6); phiPhat = rd.GetDecimal(7); soTienHoan = rd.GetDecimal(8); phiChenhLech = rd.GetDecimal(9);
                tkHoan = rd.IsDBNull(10) ? null : rd.GetString(10);
                maCBMoi = rd.IsDBNull(11) ? null : rd.GetString(11);
                maGheMoi = rd.GetInt32(12);
                maHangMoi = rd.GetString(13);
                coNgoaiLe = rd.GetBoolean(14);
                maNVTiepNhan = rd.IsDBNull(18) ? null : rd.GetString(18);
                ycTrangThai = rd.GetString(19);
                netPaid = rd.GetDecimal(20);
                if (rd.GetString(15) != "Đã xuất vé" || (!rd.GetBoolean(17) && rd.GetDateTime(16) <= DateTime.Now))
                    return new WorkflowActionResult(false, "Vé không còn đủ điều kiện xử lý yêu cầu này.");
            }

            decimal oldPhiPhat = phiPhat;
            decimal oldSoTienHoan = soTienHoan;

            // Nếu điều chỉnh phí phạt khác giá trị mặc định -> đánh dấu có ngoại lệ phí
            if (phiPhatDieuChinh.HasValue && Math.Abs(phiPhatDieuChinh.Value - phiPhat) >= 1m)
            {
                if (string.IsNullOrWhiteSpace(lyDoNgoaiLe))
                    return new WorkflowActionResult(false, "Điều chỉnh phí ngoại lệ bắt buộc phải nhập lý do ngoại lệ!");
                phiPhat = Math.Max(0m, phiPhatDieuChinh.Value);
                if (loaiYC == "Hủy vé") soTienHoan = Math.Max(0m, giaGoc - phiPhat);
                coNgoaiLe = true;
            }

            if (loaiYC == "Hủy vé" && soTienHoan > netPaid)
                return new WorkflowActionResult(false, $"Số tiền hoàn ({soTienHoan:N0}đ) không được vượt quá giá thực trả của vé ({netPaid:N0}đ).");

            decimal pnrCumulativeRefund = 0m;
            if (loaiYC == "Hủy vé")
            {
                using var qCum = new SqlCommand(@"
                    SELECT ISNULL(SUM(yc2.SoTienHoan), 0)
                    FROM dbo.YeuCauHuyDoiVe yc2
                    JOIN dbo.VeMayBay v2 ON yc2.MaVe = v2.MaVe
                    WHERE v2.MaDatCho = @PNR AND yc2.LoaiYeuCau = N'Hủy vé' AND yc2.MaYeuCau <> @Id
                      AND yc2.TrangThai IN (N'Chờ duyệt', N'Chờ chi hoàn', N'Đã hoàn tất');", conn, tx);
                qCum.Parameters.AddWithValue("@PNR", maDatCho!);
                qCum.Parameters.AddWithValue("@Id", maYeuCau);
                pnrCumulativeRefund = Convert.ToDecimal(await qCum.ExecuteScalarAsync());
            }

            // Kiểm tra ngưỡng duyệt cấp cao (lũy kế PNR > 5.000.000đ hoặc có ngoại lệ phí)
            bool needManagerApproval = (loaiYC == "Hủy vé" && (pnrCumulativeRefund + soTienHoan) > threshold) || coNgoaiLe;
            if (needManagerApproval && !isTeamLeadOrOps)
            {
                if (ycTrangThai == "Chờ duyệt")
                    return new WorkflowActionResult(false, "Yêu cầu đang chờ Trưởng nhóm CSKH phê duyệt cấp cao.");

                using (var upEsc = new SqlCommand(@"
                    UPDATE dbo.YeuCauHuyDoiVe
                    SET TrangThai = N'Chờ duyệt', PhiPhat = @Phat, SoTienHoan = @Hoan, CoNgoaiLePhi = @NL, LyDoNgoaiLe = @LyDoNL,
                        MaNVTiepNhan = ISNULL(MaNVTiepNhan, @NV), NgayTiepNhan = ISNULL(NgayTiepNhan, GETDATE())
                    WHERE MaYeuCau = @Id AND TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định');", conn, tx))
                {
                    upEsc.Parameters.AddWithValue("@Phat", phiPhat);
                    upEsc.Parameters.AddWithValue("@Hoan", soTienHoan);
                    upEsc.Parameters.AddWithValue("@NL", coNgoaiLe);
                    upEsc.Parameters.AddWithValue("@LyDoNL", (object?)lyDoNgoaiLe ?? DBNull.Value);
                    upEsc.Parameters.AddWithValue("@NV", maNV);
                    upEsc.Parameters.AddWithValue("@Id", maYeuCau);
                    if (await upEsc.ExecuteNonQueryAsync() != 1)
                        return new WorkflowActionResult(false, "Yêu cầu vừa được cập nhật ở phiên khác.");
                }

                tx.Commit();

                var escAssign = await _assignment.PhanCongTuDongAsync(
                    "HUY_DOI_VE", maYeuCau.ToString(), targetRoleId: 4,
                    tieuDeThongBao: $"[DUYỆT CẤP CAO] Yêu cầu #{maYeuCau} ({soTienHoan:N0}đ)",
                    noiDungThongBao: $"NV {tenNV} trình duyệt yêu cầu #{maYeuCau} (vượt ngưỡng {threshold:N0}đ hoặc có ngoại lệ phí). Lý do: {lyDoNgoaiLe ?? "Vượt hạn mức"}.",
                    duongDanXuLy: $"/Admin/YeuCau/ChiTiet/{maYeuCau}", slaMinutesOverride: 480, maNVPhanCong: maNV, chiTruongNhom: true);

                await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                    "Trình Trưởng nhóm CSKH phê duyệt vượt hạn mức", "Chờ duyệt",
                    $"Giao cho {escAssign.TenNVDuocGiao}. Ngoại lệ: {lyDoNgoaiLe ?? "Vượt ngưỡng 5.000.000đ"}.", true);

                await _audit.LogAsync("NV", maNV, tenNV, "ESCALATE_REQUEST", "YeuCauHuyDoiVe", maYeuCau.ToString(), null,
                    new { soTienHoan, coNgoaiLe, lyDoNgoaiLe, escAssign.MaNVDuocGiao }, ip);

                return new WorkflowActionResult(true, $"Yêu cầu #{maYeuCau} vượt hạn mức hoặc có ngoại lệ phí — đã tự động trình Trưởng nhóm ({escAssign.TenNVDuocGiao}) phê duyệt!");
            }

            // Maker-Checker nghiêm ngặt ở MỌI trạng thái trước khi phê duyệt chính thức (Claude N9 + ChatGPT 5.3):
            // 1. Bắt buộc đã có nhân viên tiếp nhận thẩm định (không duyệt trực tiếp từ 'Chờ tiếp nhận')
            if (ycTrangThai == "Chờ tiếp nhận" || string.IsNullOrWhiteSpace(maNVTiepNhan))
                return new WorkflowActionResult(false, "Yêu cầu cần được nhân viên tiếp nhận thẩm định trước khi phê duyệt!");

            // 2. Người phê duyệt phải KHÁC người tiếp nhận/thẩm định (áp dụng cả khi Trưởng nhóm tự tiếp nhận rồi tự duyệt)
            if (string.Equals(maNVTiepNhan, maNV, StringComparison.OrdinalIgnoreCase))
                return new WorkflowActionResult(false, "Vi phạm Maker-Checker: Nhân viên tiếp nhận/thẩm định không được phép tự phê duyệt yêu cầu của chính mình!");

            // PHÊ DUYỆT CHÍNH THỨC
            if (loaiYC == "Hủy vé")
            {
                // 1. Hủy vé & nhả ghế realtime chỉ SAU KHI DUYỆT
                using (var upVe = new SqlCommand("UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaVe = @MaVe;", conn, tx))
                {
                    upVe.Parameters.AddWithValue("@MaVe", maVe);
                    await upVe.ExecuteNonQueryAsync();
                }

                string nextStatus = soTienHoan > 0 ? "Chờ chi hoàn" : "Đã hoàn tất";
                using (var upYC = new SqlCommand(@"
                    UPDATE dbo.YeuCauHuyDoiVe
                    SET TrangThai = @TT, PhiPhat = @Phat, SoTienHoan = @Hoan, CoNgoaiLePhi = @NL, LyDoNgoaiLe = COALESCE(@LyDoNL, LyDoNgoaiLe),
                        MaNVDuyet = @NV, NgayDuyet = GETDATE(), NgayXuLy = GETDATE(),
                        GhiChu = ISNULL(GhiChu, N'') + CASE WHEN @GC IS NOT NULL THEN N' | Duyệt: ' + @GC ELSE N'' END
                    WHERE MaYeuCau = @Id AND TrangThai IN (N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ duyệt')
                      AND MaNVTiepNhan IS NOT NULL AND MaNVTiepNhan <> @NV;", conn, tx))
                {
                    upYC.Parameters.AddWithValue("@TT", nextStatus);
                    upYC.Parameters.AddWithValue("@Phat", phiPhat);
                    upYC.Parameters.AddWithValue("@Hoan", soTienHoan);
                    upYC.Parameters.AddWithValue("@NL", coNgoaiLe);
                    upYC.Parameters.AddWithValue("@LyDoNL", (object?)lyDoNgoaiLe ?? DBNull.Value);
                    upYC.Parameters.AddWithValue("@NV", maNV);
                    upYC.Parameters.AddWithValue("@GC", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
                    upYC.Parameters.AddWithValue("@Id", maYeuCau);
                    if (await upYC.ExecuteNonQueryAsync() != 1)
                    {
                        tx.Rollback();
                        return new WorkflowActionResult(false, "Không thể phê duyệt (trạng thái thay đổi hoặc vi phạm Maker-Checker).");
                    }
                }

                // 2. Nếu có tiền hoàn > 0 -> tạo bản ghi HoanTien (Chờ chi) + phân công Thu ngân (RoleID = 2)
                int? maHT = null;
                if (soTienHoan > 0)
                {
                    using (var insHT = new SqlCommand(@"
                        INSERT INTO dbo.HoanTien (MaYeuCau, MaDatCho, MaVe, LoaiHoan, SoTienHoan, TaiKhoanNhan, TrangThai, NgayTao)
                        OUTPUT INSERTED.MaHoanTien
                        VALUES (@YC, @PNR, @Ve, N'HUY_VE', @Tien, @TK, N'Chờ chi', GETDATE());", conn, tx))
                    {
                        insHT.Parameters.AddWithValue("@YC", maYeuCau);
                        insHT.Parameters.AddWithValue("@PNR", maDatCho);
                        insHT.Parameters.AddWithValue("@Ve", maVe);
                        insHT.Parameters.AddWithValue("@Tien", soTienHoan);
                        insHT.Parameters.AddWithValue("@TK", (object?)tkHoan ?? DBNull.Value);
                        maHT = Convert.ToInt32(await insHT.ExecuteScalarAsync());
                    }

                }
                await _audit.LogInTransactionAsync(conn, tx, "NV", maNV, tenNV, "APPROVE_CANCEL_TICKET", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                    new { TrangThai = ycTrangThai, PhiPhat = oldPhiPhat, SoTienHoan = oldSoTienHoan },
                    new { TrangThai = nextStatus, maVe, PhiPhat = phiPhat, SoTienHoan = soTienHoan, coNgoaiLe, lyDoNgoaiLe },
                    diaChiIp: ip);
                tx.Commit();

                if (maGheCu > 0 && !string.IsNullOrEmpty(maCB))
                    await _seatService.BroadcastSeatChangeAsync(maCB, new[] { maGheCu }, false, "available", $"Ghế vừa mở bán lại sau khi duyệt hủy vé {maVe}.");

                await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Hoàn tất", maNV, $"Đã duyệt bởi {tenNV}");
                await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                    $"Phê duyệt hủy vé {maVe} (Số tiền hoàn: {soTienHoan:N0}đ)", nextStatus, ghiChu, true);

                if (maHT.HasValue)
                {
                    var cashAssign = await _assignment.PhanCongTuDongAsync(
                        "HOAN_TIEN", maHT.Value.ToString(), targetRoleId: 2,
                        tieuDeThongBao: $"Chi hoàn tiền #{maHT} ({soTienHoan:N0}đ — {maVe})",
                        noiDungThongBao: $"Yêu cầu hủy vé #{maYeuCau} đã được {tenNV} duyệt. Vui lòng chi hoàn {soTienHoan:N0}đ tới TK: {tkHoan ?? "Theo phương thức gốc"}.",
                        duongDanXuLy: "/Admin/ThuNgan", slaMinutesOverride: 480, maNVPhanCong: maNV);

                    await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "HE_THONG", maNV, "Hệ thống tài chính SkyVN",
                        $"Tạo lệnh chi hoàn #{maHT} chuyển Thu ngân {cashAssign.TenNVDuocGiao}", "Chờ chi hoàn",
                        $"Số tiền hoàn: {soTienHoan:N0}đ.", true);
                }

                await _notification.GuiAsync("KH", maKH!, "DUYET_HUY_VE",
                    $"Yêu cầu hủy vé #{maYeuCau} đã được phê duyệt",
                    soTienHoan > 0
                        ? $"Vé {maVe} đã được {tenNV} duyệt hủy và giải phóng ghế. Lệnh hoàn {soTienHoan:N0}đ đã chuyển sang bộ phận Thu ngân để chi hoàn."
                        : $"Vé {maVe} đã được {tenNV} duyệt hủy hoàn tất.",
                    $"/Booking/CancellationForm?maYeuCau={maYeuCau}", maYeuCau.ToString(), "Thông tin", guiEmail: true);

                return new WorkflowActionResult(true, $"Đã duyệt hủy vé {maVe}!" + (soTienHoan > 0 ? $" Lệnh chi hoàn {soTienHoan:N0}đ đã chuyển tới Thu ngân." : ""));
            }
            else
            {
                // ĐỔI VÉ: nếu có thu thêm > 0 -> tạo giao dịch DOI_VE cho khách thanh toán; nếu = 0 -> xuất vé mới ngay
                decimal tongThuThem = Math.Max(0m, phiPhat + phiChenhLech);
                using var verifySeat = new SqlCommand("""
                    SELECT cb.NgayGioBay FROM dbo.ChuyenBay cb WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.GheNgoi g ON g.MaMayBay = cb.MaMayBay AND g.MaGhe = @Ghe AND g.TrangThai = 1
                    WHERE cb.MaChuyenBay = @CB AND cb.TrangThai = N'Đang mở bán'
                      AND cb.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                     AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
                          WHERE v.MaChuyenBay = @CB AND v.MaGhe = @Ghe
                            AND v.TrangThai IN (N'Đã đặt chỗ',N'Đã xuất vé',N'Đã Check-in'))
                     AND NOT EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x WHERE x.MaChuyenBayMoi = @CB AND x.MaGheMoi = @Ghe);
                    """, conn, tx);
                verifySeat.Parameters.AddWithValue("@CB", maCBMoi!);
                verifySeat.Parameters.AddWithValue("@Ghe", maGheMoi);
                if (await verifySeat.ExecuteScalarAsync() is not DateTime newDeparture)
                    return new WorkflowActionResult(false, "Chuyến đổi hoặc ghế mới không còn khả dụng.");

                if (tongThuThem > 0)
                {
                    DateTime deadline = DateTime.Now.AddHours(2);
                    if (deadline > newDeparture.AddHours(-1)) deadline = newDeparture.AddHours(-1);
                    var txn = await _gateway.CreateOrGetTransactionAsync(conn, maDatCho!, "DOI_VE", "Chuyển khoản ngân hàng (VietQR)",
                        tongThuThem, deadline, $"EXCH_{maYeuCau}_{DateTime.Now:HHmmss}", tx);

                    using (var upYC = new SqlCommand(@"
                        UPDATE dbo.YeuCauHuyDoiVe
                        SET TrangThai = N'Chờ thanh toán thêm', PhiPhat = @Phat, CoNgoaiLePhi = @NL, LyDoNgoaiLe = COALESCE(@LyDoNL, LyDoNgoaiLe),
                            MaNVTiepNhan = ISNULL(MaNVTiepNhan, @NV), NgayTiepNhan = ISNULL(NgayTiepNhan, GETDATE()),
                            MaNVDuyet = @NV, NgayDuyet = GETDATE(), MaGiaoDichThuThem = @GD
                        WHERE MaYeuCau = @Id;", conn, tx))
                    {
                        upYC.Parameters.AddWithValue("@Phat", phiPhat);
                        upYC.Parameters.AddWithValue("@NL", coNgoaiLe);
                        upYC.Parameters.AddWithValue("@LyDoNL", (object?)lyDoNgoaiLe ?? DBNull.Value);
                        upYC.Parameters.AddWithValue("@NV", maNV);
                        upYC.Parameters.AddWithValue("@GD", txn.MaGiaoDich);
                        upYC.Parameters.AddWithValue("@Id", maYeuCau);
                        await upYC.ExecuteNonQueryAsync();
                    }

                    await _audit.LogInTransactionAsync(conn, tx, "NV", maNV, tenNV, "APPROVE_EXCHANGE_PAID", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                        new { TrangThai = ycTrangThai, PhiPhat = oldPhiPhat },
                        new { TrangThai = "Chờ thanh toán thêm", MaGiaoDich = txn.MaGiaoDich, tongThuThem, PhiPhat = phiPhat, coNgoaiLe, lyDoNgoaiLe },
                        diaChiIp: ip);

                    tx.Commit();
                    await _seatService.BroadcastSeatChangeAsync(maCBMoi!, new[] { maGheMoi }, true, "held");
                    await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                        $"Duyệt đổi vé, tạo yêu cầu thanh toán bổ sung {tongThuThem:N0}đ", "Chờ thanh toán thêm", $"Mã GD: {txn.MaGiaoDich}", true);

                    await _notification.GuiAsync("KH", maKH!, "THANH_TOAN_DOI_VE",
                        $"Duyệt đổi vé #{maYeuCau} — Vui lòng thanh toán {tongThuThem:N0}đ",
                        $"CSKH {tenNV} đã duyệt đổi vé {maVe} sang chuyến {maCBMoi}. Vui lòng thanh toán phí đổi + chênh lệch {tongThuThem:N0}đ để xuất vé mới.",
                        $"/Booking/Payment?maDatCho={maDatCho}&maGD={txn.MaGiaoDich}", maYeuCau.ToString(), "Cảnh báo", guiEmail: true);

                    return new WorkflowActionResult(true, $"Đã duyệt đổi vé #{maYeuCau} và gửi liên kết thanh toán thêm {tongThuThem:N0}đ cho khách!");
                }
                else
                {
                    using (var upFee = new SqlCommand(@"
                        UPDATE dbo.YeuCauHuyDoiVe
                        SET PhiPhat = @Phi, CoNgoaiLePhi = @NL, LyDoNgoaiLe = COALESCE(@LyDoNL, LyDoNgoaiLe), TrangThai = N'Đang thẩm định'
                        WHERE MaYeuCau = @Id;", conn, tx))
                    {
                        upFee.Parameters.AddWithValue("@Phi", phiPhat);
                        upFee.Parameters.AddWithValue("@NL", coNgoaiLe);
                        upFee.Parameters.AddWithValue("@LyDoNL", (object?)lyDoNgoaiLe ?? DBNull.Value);
                        upFee.Parameters.AddWithValue("@Id", maYeuCau);
                        await upFee.ExecuteNonQueryAsync();
                    }
                    using (var cmdExec = new SqlCommand("dbo.sp_HoanTatYeuCauDoiVe", conn, tx))
                    {
                        cmdExec.CommandType = CommandType.StoredProcedure;
                        cmdExec.Parameters.AddWithValue("@Id", maYeuCau);
                        cmdExec.Parameters.AddWithValue("@MaNV", maNV);
                        await cmdExec.ExecuteNonQueryAsync();
                    }
                    await _audit.LogInTransactionAsync(conn, tx, "NV", maNV, tenNV, "APPROVE_EXCHANGE_FREE", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                        new { TrangThai = ycTrangThai, PhiPhat = oldPhiPhat },
                        new { TrangThai = "Đã hoàn tất", maVe, maCBMoi, maGheMoi, PhiPhat = phiPhat, coNgoaiLe, lyDoNgoaiLe },
                        diaChiIp: ip);
                    tx.Commit();
                    if (maGheCu > 0 && maCB != null)
                        await _seatService.BroadcastSeatChangeAsync(maCB, new[] { maGheCu }, false, "available");
                    if (maGheMoi > 0 && maCBMoi != null)
                        await _seatService.BroadcastSeatChangeAsync(maCBMoi, new[] { maGheMoi }, true, "sold");

                    await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Hoàn tất", maNV, "Đã xuất vé đổi miễn phí");
                    await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                        $"Duyệt & xuất vé mới trên chuyến {maCBMoi} (miễn phí)", "Đã hoàn tất", ghiChu, true);
                    await _notification.GuiAsync("KH", maKH!, "HOAN_TAT_DOI_VE",
                        $"Đổi vé #{maYeuCau} hoàn tất",
                        $"Vé {maVe} đã được đổi sang chuyến {maCBMoi} thành công bởi {tenNV}.",
                        $"/Booking/ExchangeForm?maYeuCau={maYeuCau}", maYeuCau.ToString(), "Thông tin", guiEmail: true);
                    return new WorkflowActionResult(true, $"Đã duyệt & xuất vé đổi miễn phí sang chuyến {maCBMoi}!");
                }
            }
        }

        public async Task<WorkflowActionResult> StaffRejectRequestAsync(int maYeuCau, string maNV, string tenNV, string lyDoTuChoi, string? ip)
        {
            if (string.IsNullOrWhiteSpace(lyDoTuChoi))
                return new WorkflowActionResult(false, "Từ chối yêu cầu bắt buộc phải nhập lý do rõ ràng!");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            string? maKH = null, maVe = null, oldState = null, maGdThuThem = null, maCBMoi = null;
            int maGheMoi = 0;
            try
            {
                using (var q = new SqlCommand(@"
                    SELECT pdc.MaKH, yc.MaVe, yc.TrangThai, yc.MaGiaoDichThuThem, yc.MaChuyenBayMoi, ISNULL(yc.MaGheMoi, 0)
                    FROM dbo.YeuCauHuyDoiVe yc WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                    WHERE yc.MaYeuCau = @Id;", conn, tx))
                {
                    q.Parameters.AddWithValue("@Id", maYeuCau);
                    using var rd = await q.ExecuteReaderAsync();
                    if (!await rd.ReadAsync())
                    {
                        tx.Rollback();
                        return new WorkflowActionResult(false, "Không tìm thấy yêu cầu hủy/đổi vé.");
                    }
                    maKH = rd.GetString(0); maVe = rd.GetString(1); oldState = rd.GetString(2);
                    maGdThuThem = rd.IsDBNull(3) ? null : rd.GetString(3);
                    maCBMoi = rd.IsDBNull(4) ? null : rd.GetString(4);
                    maGheMoi = rd.GetInt32(5);
                }

                using (var cmd = new SqlCommand(@"
                    UPDATE dbo.YeuCauHuyDoiVe
                    SET TrangThai = N'Bị từ chối', LyDoTuChoi = @LyDo, MaNVDuyet = @NV, NgayDuyet = GETDATE(), NgayXuLy = GETDATE()
                    WHERE MaYeuCau = @Id
                      AND TrangThai IN (N'Chờ tiếp nhận', N'Đang chờ duyệt', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ duyệt', N'Chờ khách bổ sung', N'Chờ thanh toán thêm');", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@LyDo", lyDoTuChoi.Trim());
                    cmd.Parameters.AddWithValue("@NV", maNV);
                    cmd.Parameters.AddWithValue("@Id", maYeuCau);
                    if (await cmd.ExecuteNonQueryAsync() != 1)
                    {
                        tx.Rollback();
                        return new WorkflowActionResult(false, $"Yêu cầu hiện ở trạng thái '{oldState}', không thể từ chối.");
                    }
                }

                if (!string.IsNullOrEmpty(maGdThuThem))
                {
                    using var cancelGd = new SqlCommand(@"
                        UPDATE dbo.GiaoDichThanhToan
                        SET TrangThai = N'Đã hủy', NgayCapNhat = GETDATE()
                        WHERE MaGiaoDich = @GD AND TrangThai IN (N'Chờ thanh toán', N'Chờ duyệt', N'Chờ xác nhận ngân hàng');", conn, tx);
                    cancelGd.Parameters.AddWithValue("@GD", maGdThuThem);
                    await cancelGd.ExecuteNonQueryAsync();
                }

                await _audit.LogInTransactionAsync(conn, tx, "NV", maNV, tenNV, "REJECT_REQUEST", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                    new { TrangThai = oldState }, new { TrangThai = "Bị từ chối", lyDoTuChoi = lyDoTuChoi.Trim() }, diaChiIp: ip);

                tx.Commit();
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { }
                return new WorkflowActionResult(false, "Lỗi từ chối yêu cầu: " + ex.Message);
            }

            if (!string.IsNullOrEmpty(maCBMoi) && maGheMoi > 0)
                await _seatService.BroadcastSeatChangeAsync(maCBMoi, new[] { maGheMoi }, false, "available", $"Ghế trên chuyến {maCBMoi} đã mở bán lại.");

            await _assignment.CapNhatTrangThaiAsync("HUY_DOI_VE", maYeuCau.ToString(), "Hoàn tất", maNV, $"Từ chối: {lyDoTuChoi}");
            await _timeline.AddAsync("HUY_DOI_VE", maYeuCau.ToString(), "NV", maNV, tenNV,
                "Từ chối yêu cầu", "Bị từ chối", lyDoTuChoi.Trim(), true);

            if (!string.IsNullOrEmpty(maKH))
            {
                await _notification.GuiAsync("KH", maKH, "TU_CHOI_YEU_CAU",
                    $"Yêu cầu #{maYeuCau} bị từ chối",
                    $"Yêu cầu cho vé {maVe} bị từ chối bởi {tenNV}. Lý do: {lyDoTuChoi.Trim()}. Vé của bạn vẫn giữ nguyên hiệu lực.",
                    $"/Booking/CancellationForm?maYeuCau={maYeuCau}", maYeuCau.ToString(), "Cảnh báo", guiEmail: true);
            }

            return new WorkflowActionResult(true, $"Đã từ chối yêu cầu #{maYeuCau} và thông báo tới khách hàng.");
        }

        public async Task<WorkflowActionResult> CashierDisburseRefundAsync(int maHoanTien, string maNV, string tenNV, string phuongThuc, string maGiaoDichChi, string? ghiChu, string? ip)
        {
            if (string.IsNullOrWhiteSpace(maGiaoDichChi))
                return new WorkflowActionResult(false, "Bắt buộc nhập Mã giao dịch chuyển khoản chi hoàn!");

            string normMethod = (phuongThuc ?? "").Trim();
            if (normMethod is not ("Chuyển khoản ngân hàng" or "Hoàn ví điện tử" or "Chi tiền mặt tại quầy"))
                return new WorkflowActionResult(false, "Phương thức hoàn tiền không hợp lệ.");

            int? maYC = null;
            string? maDatCho = null, maVe = null, maKH = null, maNVDuyet = null;
            decimal soTien = 0m;

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                // Khóa PhieuDatCho trước khi đọc HoanTien / tính sổ cái để chống race 2 Thu ngân chi 2 lệnh cùng PNR (Claude N9)
                using (var lockPnr = new SqlCommand(@"
                    SELECT pdc.MaDatCho
                    FROM dbo.PhieuDatCho pdc WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.HoanTien ht ON ht.MaDatCho = pdc.MaDatCho
                    WHERE ht.MaHoanTien = @Id;", conn, tx))
                {
                    lockPnr.Parameters.AddWithValue("@Id", maHoanTien);
                    if (await lockPnr.ExecuteScalarAsync() == null)
                    {
                        tx.Rollback();
                        return new WorkflowActionResult(false, "Lệnh hoàn tiền không tồn tại.");
                    }
                }

                using (var q = new SqlCommand(@"
                    SELECT ht.MaYeuCau, ht.MaDatCho, ht.MaVe, ht.SoTienHoan, pdc.MaKH, yc.MaNVDuyet
                    FROM dbo.HoanTien ht WITH (UPDLOCK, HOLDLOCK)
                    JOIN dbo.PhieuDatCho pdc ON ht.MaDatCho = pdc.MaDatCho
                    LEFT JOIN dbo.YeuCauHuyDoiVe yc ON ht.MaYeuCau = yc.MaYeuCau
                    WHERE ht.MaHoanTien = @Id AND ht.TrangThai = N'Chờ chi';", conn, tx))
                {
                    q.Parameters.AddWithValue("@Id", maHoanTien);
                    using var rd = await q.ExecuteReaderAsync();
                    if (!await rd.ReadAsync()) { tx.Rollback(); return new WorkflowActionResult(false, "Lệnh hoàn tiền không tồn tại hoặc đã được chi trước đó."); }
                    maYC = rd.IsDBNull(0) ? null : rd.GetInt32(0);
                    maDatCho = rd.GetString(1);
                    maVe = rd.IsDBNull(2) ? null : rd.GetString(2);
                    soTien = rd.GetDecimal(3);
                    maKH = rd.GetString(4);
                    maNVDuyet = rd.IsDBNull(5) ? null : rd.GetString(5);
                }

                if (!string.IsNullOrEmpty(maNVDuyet) && string.Equals(maNVDuyet, maNV, StringComparison.OrdinalIgnoreCase))
                {
                    tx.Rollback();
                    return new WorkflowActionResult(false, "Vi phạm Maker-Checker: Người duyệt hoàn tiền không được phép tự chi hoàn!");
                }

                // Kiểm tra trần sổ cái: lấy MAX(tổng thu GiaoDichThanhToan theo thực nhận, tổng HoaDon đã thanh toán) để hỗ trợ cả vé bán quầy POS
                using (var qLedger = new SqlCommand(@"
                    SELECT
                        ISNULL((SELECT SUM(COALESCE(SoTienThucNhan, SoTien)) FROM dbo.GiaoDichThanhToan
                                WHERE MaDatCho = @PNR AND TrangThai IN (N'Thành công', N'Đã nhận tiền - quá hạn', N'Đã nhận tiền - sai số tiền')), 0),
                        ISNULL((SELECT SUM(TongTien) FROM dbo.HoaDon WHERE MaDatCho = @PNR AND TrangThai = N'Đã thanh toán'), 0),
                        ISNULL((SELECT SUM(SoTienHoan) FROM dbo.HoanTien WHERE MaDatCho = @PNR AND TrangThai = N'Đã chi'), 0);", conn, tx))
                {
                    qLedger.Parameters.AddWithValue("@PNR", maDatCho!);
                    using var rdL = await qLedger.ExecuteReaderAsync();
                    if (await rdL.ReadAsync())
                    {
                        decimal totalCollected = Math.Max(rdL.GetDecimal(0), rdL.GetDecimal(1));
                        decimal totalDisbursed = rdL.GetDecimal(2);
                        if (totalDisbursed + soTien > totalCollected + 1m)
                        {
                            tx.Rollback();
                            return new WorkflowActionResult(false, $"Vi phạm đối soát sổ cái: Lũy kế chi hoàn ({(totalDisbursed + soTien):N0}đ) vượt quá tổng tiền đã thu ({totalCollected:N0}đ) của PNR {maDatCho}.");
                        }
                    }
                }

                using (var upHT = new SqlCommand(@"
                    UPDATE dbo.HoanTien
                    SET TrangThai = N'Đã chi', PhuongThucHoan = @PT, MaNVChi = @NV, MaGiaoDichChi = @GD, NgayChi = GETDATE(), GhiChu = @GC
                    WHERE MaHoanTien = @Id AND TrangThai = N'Chờ chi';", conn, tx))
                {
                    upHT.Parameters.AddWithValue("@PT", normMethod);
                    upHT.Parameters.AddWithValue("@NV", maNV);
                    upHT.Parameters.AddWithValue("@GD", maGiaoDichChi.Trim());
                    upHT.Parameters.AddWithValue("@GC", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
                    upHT.Parameters.AddWithValue("@Id", maHoanTien);
                    if (await upHT.ExecuteNonQueryAsync() != 1)
                    {
                        tx.Rollback();
                        return new WorkflowActionResult(false, "Lệnh hoàn tiền vừa được xử lý ở phiên khác.");
                    }
                }

                if (maYC.HasValue)
                {
                    using var upYC = new SqlCommand("UPDATE dbo.YeuCauHuyDoiVe SET TrangThai = N'Đã hoàn tất', NgayXuLy = GETDATE() WHERE MaYeuCau = @YC;", conn, tx);
                    upYC.Parameters.AddWithValue("@YC", maYC.Value);
                    await upYC.ExecuteNonQueryAsync();
                }

                await _audit.LogInTransactionAsync(conn, tx, "NV", maNV, tenNV, "DISBURSE_REFUND", "HoanTien", maHoanTien.ToString(),
                    new { TrangThai = "Chờ chi" }, new { TrangThai = "Đã chi", maGiaoDichChi = maGiaoDichChi.Trim(), soTien, phuongThuc = normMethod }, diaChiIp: ip);

                tx.Commit();
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                try { tx.Rollback(); } catch { }
                return new WorkflowActionResult(false, $"Mã giao dịch chi hoàn '{maGiaoDichChi}' đã được sử dụng cho một lệnh khác (trùng mã tham chiếu ngân hàng).");
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { }
                return new WorkflowActionResult(false, "Lỗi chi hoàn: " + ex.Message);
            }

            try
            {
                await _assignment.CapNhatTrangThaiAsync("HOAN_TIEN", maHoanTien.ToString(), "Hoàn tất", maNV, $"Đã chi GD {maGiaoDichChi}");
                if (maYC.HasValue)
                {
                    await _timeline.AddAsync("HUY_DOI_VE", maYC.Value.ToString(), "NV", maNV, tenNV,
                        $"Thu ngân đã chi hoàn {soTien:N0}đ (Mã GD chi: {maGiaoDichChi.Trim()})", "Đã hoàn tất", ghiChu, true);
                }

                string targetUrl = maYC.HasValue ? $"/Booking/CancellationForm?maYeuCau={maYC.Value}" : $"/Booking/Lookup?maDatCho={maDatCho}";
                await _notification.GuiAsync("KH", maKH!, "HOAN_TIEN_THANH_CONG",
                    $"Đã hoàn tiền {soTien:N0}đ cho {(string.IsNullOrEmpty(maVe) ? $"PNR {maDatCho}" : $"vé {maVe}")}",
                    $"Thu ngân {tenNV} ({maNV}) đã chuyển hoàn {soTien:N0}đ (Mã GD: {maGiaoDichChi.Trim()}).",
                    targetUrl, maHoanTien.ToString(), "Thông tin", guiEmail: true);
            }
            catch { }

            return new WorkflowActionResult(true, $"Đã xác nhận chi hoàn #{maHoanTien} ({soTien:N0}đ) và gửi thông báo tới khách hàng!");
        }
    }
}
