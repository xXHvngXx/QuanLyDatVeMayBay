using Microsoft.Data.SqlClient;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public interface IStaffWorkflowService
    {
        int LevenshteinDistance(string a, string b);
        Task<(bool Ok, string Message)> SubmitInfoEditRequestAsync(string maDatCho, string? maVe, string loaiSua, string giaTriMoi, string lyDo, string? anhUrl, string maKH, string tenKH, string? ip);
        Task<(bool Ok, string Message)> ProcessInfoEditRequestAsync(int maYeuCauSua, bool chapNhan, string? ghiChu, string maNV, string tenNV, string? ip);
        Task<(bool Ok, string Message)> LockPaymentReviewAsync(string maGiaoDich, string maNV, string tenNV);
        Task<(bool Ok, string Message, string? MaDatCho)> CreateCounterBookingAsync(
            string maCB, int maGhe, string tenHK, DateTime ngaySinh, string loaiGiayTo, string soGiayTo,
            string sdt, string email, string phuongThuc, bool thuTienNgay, string maNV, string tenNV, string? ip);
        Task<(bool Ok, string Message)> FinishCounterBookingAsync(string pnr, string? method, bool collect,
            string staff, string staffName, bool isAdmin, string? ip);
        Task<(bool Ok, string Message)> OpenCashierShiftAsync(string maNV, string tenNV, decimal tienMatDauCa, string? ip);
        Task<(bool Ok, string Message)> CloseCashierShiftAsync(int maKetCa, string maNV, string tenNV, decimal tienMatNopVe, string? ghiChu, string? ip);
        Task<(bool Ok, string Message)> ConfirmCashierShiftAsync(int maKetCa, string maNVXacNhan, string tenNVXacNhan, string? ip);
        Task<(bool Ok, string Message)> ApproveVatInvoiceAsync(string maHD, string maNV, string tenNV, string? ip);
        Task<(bool Ok, string Message)> AdjustOrCancelVatInvoiceAsync(string maHD, string lyDo, string maNV, string tenNV, string? ip);
        Task<(bool Ok, string Message)> AirportCounterCheckInAsync(string maVe, int? maGheMoi, decimal hanhLyKg, decimal phiQuaCuoc, string maNV, string tenNV, string? ip);
    }

    public class StaffWorkflowService : IStaffWorkflowService
    {
        private readonly string _connStr;
        private readonly IAssignmentService _assignment;
        private readonly INotificationService _notification;
        private readonly ITimelineService _timeline;
        private readonly IAuditService _audit;
        private readonly ISeatService _seatService;
        private readonly IPricingService _pricing;

        public StaffWorkflowService(
            IConfiguration config,
            IAssignmentService assignment,
            INotificationService notification,
            ITimelineService timeline,
            IAuditService audit,
            ISeatService seatService,
            IPricingService pricing)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _assignment = assignment;
            _notification = notification;
            _timeline = timeline;
            _audit = audit;
            _seatService = seatService;
            _pricing = pricing;
        }

        public int LevenshteinDistance(string a, string b)
        {
            a = (a ?? "").Trim().ToUpperInvariant();
            b = (b ?? "").Trim().ToUpperInvariant();
            int n = a.Length, m = b.Length;
            var d = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) d[i, 0] = i;
            for (int j = 0; j <= m; j++) d[0, j] = j;
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                }
            }
            return d[n, m];
        }

        public async Task<(bool Ok, string Message)> SubmitInfoEditRequestAsync(
            string maDatCho, string? maVe, string loaiSua, string giaTriMoi, string lyDo, string? anhUrl, string maKH, string tenKH, string? ip)
        {
            if (string.IsNullOrWhiteSpace(giaTriMoi) || string.IsNullOrWhiteSpace(lyDo))
                return (false, "Vui lòng nhập giá trị mới và lý do chỉnh sửa.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string giaTriCu = "";
            if (loaiSua != "Sửa liên hệ đơn")
            {
                if (string.IsNullOrWhiteSpace(maVe)) return (false, "Vui lòng chọn vé cần chỉnh sửa.");
                using var q = new SqlCommand("SELECT v.TenHanhKhach, v.SoGiayTo, v.NgaySinh, v.TrangThai, CAST(CASE WHEN (cb.NgayGioBay <= GETDATE() OR cb.TrangThai IN (N'Đã cất cánh', N'Đã hạ cánh')) THEN 1 ELSE 0 END AS bit) FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaVe = @V AND v.MaDatCho = @PNR;", conn, tx);
                q.Parameters.AddWithValue("@V", maVe);
                q.Parameters.AddWithValue("@PNR", maDatCho);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy vé hợp lệ.");
                if (rd.GetBoolean(4)) return (false, "Chuyến bay đã khởi hành");
                if (rd.GetString(3) == "Đã Check-in")
                    return (false, "Không thể sửa thông tin hành khách sau khi vé đã Check-in!");
                giaTriCu = loaiSua switch
                {
                    "Sửa họ tên" => rd.GetString(0),
                    "Sửa số giấy tờ" => rd.IsDBNull(1) ? "" : rd.GetString(1),
                    "Sửa ngày sinh" => rd.IsDBNull(2) ? "" : rd.GetDateTime(2).ToString("yyyy-MM-dd"),
                    _ => ""
                };
            }
            else
            {
                using var q = new SqlCommand("SELECT ISNULL(SDTLienHe, '') + ' | ' + ISNULL(EmailLienHe, '') FROM dbo.PhieuDatCho WHERE MaDatCho = @PNR;", conn, tx);
                q.Parameters.AddWithValue("@PNR", maDatCho);
                giaTriCu = (await q.ExecuteScalarAsync())?.ToString() ?? "";
            }

            if (loaiSua == "Sửa họ tên")
            {
                int diff = LevenshteinDistance(giaTriCu, giaTriMoi);
                if (diff > 3)
                    return (false, $"Quy định hàng không chỉ cho phép sửa lỗi chính tả họ tên tối đa 3 ký tự (hiện khác {diff} ký tự). Đổi sang người khác cần hủy vé và đặt mới!");
            }

            int id;
            using (var ins = new SqlCommand(@"
                INSERT INTO dbo.YeuCauSuaThongTin (MaVe, MaDatCho, MaKH, LoaiSua, GiaTriCu, GiaTriMoi, AnhMinhChungUrl, LyDo, TrangThai, NgayYeuCau)
                OUTPUT INSERTED.MaYeuCauSua
                VALUES (@Ve, @PNR, @KH, @Loai, @Cu, @Moi, @Anh, @LyDo, N'Chờ tiếp nhận', GETDATE());", conn, tx))
            {
                ins.Parameters.AddWithValue("@Ve", (object?)maVe ?? DBNull.Value);
                ins.Parameters.AddWithValue("@PNR", maDatCho);
                ins.Parameters.AddWithValue("@KH", maKH);
                ins.Parameters.AddWithValue("@Loai", loaiSua);
                ins.Parameters.AddWithValue("@Cu", giaTriCu);
                ins.Parameters.AddWithValue("@Moi", giaTriMoi.Trim());
                ins.Parameters.AddWithValue("@Anh", (object?)anhUrl ?? DBNull.Value);
                ins.Parameters.AddWithValue("@LyDo", lyDo.Trim());
                id = Convert.ToInt32(await ins.ExecuteScalarAsync());
            }

            tx.Commit();

            var assign = await _assignment.PhanCongTuDongAsync(
                "SUA_THONG_TIN", id.ToString(), targetRoleId: 4,
                $"Yêu cầu sửa thông tin #{id} ({loaiSua} — {maDatCho})",
                $"Khách {tenKH} yêu cầu {loaiSua}: '{giaTriCu}' → '{giaTriMoi.Trim()}'.",
                "/Admin/YeuCau?tab=suathongtin", slaMinutesOverride: 720);

            if (!string.IsNullOrEmpty(assign.MaNVDuocGiao))
            {
                using var up = new SqlCommand("UPDATE dbo.YeuCauSuaThongTin SET MaNVXuLy = @NV WHERE MaYeuCauSua = @Id;", conn);
                up.Parameters.AddWithValue("@NV", assign.MaNVDuocGiao);
                up.Parameters.AddWithValue("@Id", id);
                await up.ExecuteNonQueryAsync();
            }

            await _timeline.AddAsync("SUA_THONG_TIN", id.ToString(), "KH", maKH, tenKH, $"Gửi yêu cầu {loaiSua}", "Chờ tiếp nhận", $"'{giaTriCu}' → '{giaTriMoi.Trim()}'", true);
            await _audit.LogAsync("KH", maKH, tenKH, "SUBMIT_INFO_EDIT", "YeuCauSuaThongTin", id.ToString(), new { giaTriCu }, new { giaTriMoi }, ip);
            return (true, $"Đã gửi yêu cầu sửa thông tin #{id} cho CSKH {assign.TenNVDuocGiao ?? "trực ca"} thẩm định!");
        }

        public async Task<(bool Ok, string Message)> ProcessInfoEditRequestAsync(int maYeuCauSua, bool chapNhan, string? ghiChu, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string? maVe = null, maDatCho = null, maKH = null, loaiSua = null, cu = null, moi = null;
            using (var q = new SqlCommand("SELECT MaVe, MaDatCho, MaKH, LoaiSua, GiaTriCu, GiaTriMoi FROM dbo.YeuCauSuaThongTin WITH (UPDLOCK) WHERE MaYeuCauSua = @Id AND TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận');", conn, tx))
            {
                q.Parameters.AddWithValue("@Id", maYeuCauSua);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy yêu cầu sửa thông tin.");
                maVe = rd.IsDBNull(0) ? null : rd.GetString(0);
                maDatCho = rd.GetString(1); maKH = rd.GetString(2);
                loaiSua = rd.GetString(3); cu = rd.GetString(4); moi = rd.GetString(5);
            }

            if (chapNhan)
            {
                if (loaiSua == "Sửa họ tên" && LevenshteinDistance(cu!, moi!) > 3)
                    return (false, "Không thể duyệt: sai khác họ tên vượt quá 3 ký tự cho phép!");

                if (!string.IsNullOrEmpty(maVe))
                {
                    using var qSt = new SqlCommand("SELECT v.TrangThai, CAST(CASE WHEN (cb.NgayGioBay <= GETDATE() OR cb.TrangThai IN (N'Đã cất cánh', N'Đã hạ cánh')) THEN 1 ELSE 0 END AS bit) FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaVe = @V;", conn, tx);
                    qSt.Parameters.AddWithValue("@V", maVe);
                    using var rd = await qSt.ExecuteReaderAsync();
                    if (!await rd.ReadAsync()) return (false, "Không tìm thấy vé.");
                    if (rd.GetBoolean(1)) return (false, "Chuyến bay đã khởi hành");
                    if (rd.GetString(0) == "Đã Check-in")
                        return (false, "Vé đã Check-in, cấm chỉnh sửa thông tin hành khách!");
                }

                if (loaiSua == "Sửa họ tên")
                {
                    using var up = new SqlCommand("UPDATE dbo.VeMayBay SET TenHanhKhach = @M WHERE MaVe = @V;", conn, tx);
                    up.Parameters.AddWithValue("@M", moi!.ToUpperInvariant());
                    up.Parameters.AddWithValue("@V", maVe);
                    await up.ExecuteNonQueryAsync();
                }
                else if (loaiSua == "Sửa số giấy tờ")
                {
                    using var up = new SqlCommand("UPDATE dbo.VeMayBay SET SoGiayTo = @M, CCCD_HanhKhach = @M WHERE MaVe = @V;", conn, tx);
                    up.Parameters.AddWithValue("@M", moi!.ToUpperInvariant());
                    up.Parameters.AddWithValue("@V", maVe);
                    await up.ExecuteNonQueryAsync();
                }
                else if (loaiSua == "Sửa ngày sinh" && DateTime.TryParse(moi, out DateTime dob))
                {
                    using var up = new SqlCommand("UPDATE dbo.VeMayBay SET NgaySinh = @M WHERE MaVe = @V;", conn, tx);
                    up.Parameters.AddWithValue("@M", dob.Date);
                    up.Parameters.AddWithValue("@V", maVe);
                    await up.ExecuteNonQueryAsync();
                }
                else if (loaiSua == "Sửa liên hệ đơn")
                {
                    using var up = new SqlCommand("UPDATE dbo.PhieuDatCho SET SDTLienHe = @M WHERE MaDatCho = @PNR;", conn, tx);
                    up.Parameters.AddWithValue("@M", moi);
                    up.Parameters.AddWithValue("@PNR", maDatCho);
                    await up.ExecuteNonQueryAsync();
                }
            }

            string newStatus = chapNhan ? "Đã duyệt & cập nhật" : "Bị từ chối";
            using (var upReq = new SqlCommand("UPDATE dbo.YeuCauSuaThongTin SET TrangThai = @TT, MaNVXuLy = @NV, NgayXuLy = GETDATE(), GhiChuXuLy = @GC WHERE MaYeuCauSua = @Id;", conn, tx))
            {
                upReq.Parameters.AddWithValue("@TT", newStatus);
                upReq.Parameters.AddWithValue("@NV", maNV);
                upReq.Parameters.AddWithValue("@GC", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
                upReq.Parameters.AddWithValue("@Id", maYeuCauSua);
                await upReq.ExecuteNonQueryAsync();
            }

            tx.Commit();

            await _assignment.CapNhatTrangThaiAsync("SUA_THONG_TIN", maYeuCauSua.ToString(), "Hoàn tất", maNV, newStatus);
            await _timeline.AddAsync("SUA_THONG_TIN", maYeuCauSua.ToString(), "NV", maNV, tenNV,
                chapNhan ? $"Duyệt & cập nhật {loaiSua}: '{cu}' → '{moi}'" : $"Từ chối yêu cầu {loaiSua}", newStatus, ghiChu, true);
            await _notification.GuiAsync("KH", maKH!, "KET_QUA_SUA_THONG_TIN",
                $"Yêu cầu sửa thông tin #{maYeuCauSua}: {newStatus}",
                chapNhan ? $"CSKH {tenNV} đã cập nhật {loaiSua} từ '{cu}' sang '{moi}'. Bạn có thể tải lại E-Ticket mới!" : $"Yêu cầu sửa thông tin bị từ chối: {ghiChu}",
                $"/Booking/Lookup?maDatCho={maDatCho}", maYeuCauSua.ToString(), "Thông tin", guiEmail: true);
            await _audit.LogAsync("NV", maNV, tenNV, chapNhan ? "APPROVE_INFO_EDIT" : "REJECT_INFO_EDIT", "VeMayBay", maVe ?? maDatCho,
                new { LoaiSua = loaiSua, GiaTriCu = cu }, new { GiaTriMoi = moi, TrangThai = newStatus, GhiChu = ghiChu }, ip);

            return (true, $"Đã {newStatus.ToLowerInvariant()} yêu cầu sửa thông tin #{maYeuCauSua}.");
        }

        public async Task<(bool Ok, string Message)> LockPaymentReviewAsync(string maGiaoDich, string maNV, string tenNV)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                UPDATE dbo.GiaoDichThanhToan
                SET MaNV_DangXuLy = @NV, KhoaXuLyLuc = GETDATE()
                WHERE MaGiaoDich = @GD
                  AND TrangThai = N'Chờ duyệt'
                  AND (MaNV_DangXuLy IS NULL OR MaNV_DangXuLy = @NV OR KhoaXuLyLuc < DATEADD(MINUTE, -10, GETDATE()));", conn);
            cmd.Parameters.AddWithValue("@NV", maNV);
            cmd.Parameters.AddWithValue("@GD", maGiaoDich);
            int affected = await cmd.ExecuteNonQueryAsync();
            if (affected == 0)
                return (false, "Giao dịch này hiện đang được một Thu ngân khác khóa xử lý! Vui lòng chọn giao dịch khác.");

            await _assignment.CapNhatTrangThaiAsync("DUYET_CHUYEN_KHOAN", maGiaoDich, "Đang xử lý", maNV, $"Khóa xử lý bởi {tenNV}");
            return (true, $"Bạn đã khóa tạm giao dịch {maGiaoDich} để kiểm tra đối soát (hiệu lực 10 phút).");
        }

        public async Task<(bool Ok, string Message, string? MaDatCho)> CreateCounterBookingAsync(
            string maCB, int maGhe, string tenHK, DateTime ngaySinh, string loaiGiayTo, string soGiayTo,
            string sdt, string email, string phuongThuc, bool thuTienNgay, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            if (!CounterMethods.Contains(phuongThuc) || string.IsNullOrWhiteSpace(tenHK) ||
                string.IsNullOrWhiteSpace(sdt) || string.IsNullOrWhiteSpace(soGiayTo))
                return (false, "Thiếu thông tin hoặc phương thức thu tiền chưa hợp lệ.", null);

            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {

                // 1. Tìm hoặc tạo hồ sơ khách vãng lai nhanh (theo SĐT)
                string maKH;
                using (var qKH = new SqlCommand("SELECT TOP 1 MaKH FROM dbo.KhachHang WHERE SDT = @SDT;", conn, tx))
                {
                    qKH.Parameters.AddWithValue("@SDT", sdt.Trim());
                    var existing = await qKH.ExecuteScalarAsync();
                    if (existing != null && existing != DBNull.Value)
                    {
                        maKH = existing.ToString()!;
                    }
                    else
                    {
                        int nextNum = Convert.ToInt32(await new SqlCommand("SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(MaKH, 3, 10) AS int)), 0) + 1 FROM dbo.KhachHang;", conn, tx).ExecuteScalarAsync());
                        maKH = "KH" + nextNum.ToString("D5");
                        using var insKH = new SqlCommand(@"
                            INSERT INTO dbo.KhachHang (MaKH, TenKH, GioiTinh, NgaySinh, SDT, Email, MatKhau, LoaiKhachHang, CCCD, QuocTich, TrangThaiKhoa)
                            VALUES (@Ma, @Ten, N'Nam', @NS, @SDT, @Email, @Pwd, N'Việt Nam', @Doc, N'Việt Nam', 0);", conn, tx);
                        insKH.Parameters.AddWithValue("@Ma", maKH);
                        insKH.Parameters.AddWithValue("@Ten", tenHK.Trim());
                        insKH.Parameters.AddWithValue("@NS", ngaySinh.Date);
                        insKH.Parameters.AddWithValue("@SDT", sdt.Trim());
                        insKH.Parameters.AddWithValue("@Email", string.IsNullOrWhiteSpace(email) ? $"{maKH.ToLowerInvariant()}@guest.skyvn.vn" : email.Trim());
                        insKH.Parameters.AddWithValue("@Pwd", PasswordHasherService.HashPassword("Guest@" + Random.Shared.Next(100000, 999999)));
                        insKH.Parameters.AddWithValue("@Doc", soGiayTo.Trim().ToUpperInvariant());
                        await insKH.ExecuteNonQueryAsync();
                    }
                }

                // 2. Lấy giá ghế & thuế phí
                decimal giaCoBan = 0m, giaSauHang = 0m, giaChonGhe = 0m;
                string maHangGhe = "ECO";
                bool isIntl = false;
                using (var q = new SqlCommand(@"
                    SELECT cb.GiaVeCoBan, g.MaHangGhe, dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, g.MaHangGhe), g.GiaChonGhe,
                           CASE WHEN sb1.QuocGia <> N'Việt Nam' OR sb2.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END
                    FROM dbo.ChuyenBay cb
                    JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                    JOIN dbo.SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay
                    JOIN dbo.SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
                    JOIN dbo.GheNgoi g ON g.MaMayBay = cb.MaMayBay
                    WHERE cb.MaChuyenBay = @CB AND g.MaGhe = @Ghe;", conn, tx))
                {
                    q.Parameters.AddWithValue("@CB", maCB);
                    q.Parameters.AddWithValue("@Ghe", maGhe);
                    using var rd = await q.ExecuteReaderAsync();
                    if (!await rd.ReadAsync()) return (false, "Chuyến bay hoặc ghế ngồi không hợp lệ.", null);
                    giaCoBan = rd.GetDecimal(0); maHangGhe = rd.GetString(1); giaSauHang = rd.GetDecimal(2);
                    giaChonGhe = rd.GetDecimal(3); isIntl = rd.GetInt32(4) == 1;
                }

                decimal thue = await _pricing.GetTaxFeeAsync(isIntl, "Người lớn");
                decimal tongVe = giaSauHang + thue + giaChonGhe;

                var tvp = new DataTable();
                tvp.Columns.Add("HuongBay", typeof(string)); tvp.Columns.Add("ThuTuChang", typeof(int));
                tvp.Columns.Add("MaChuyenBay", typeof(string)); tvp.Columns.Add("MaGhe", typeof(int));
                tvp.Columns.Add("MaHangGhe", typeof(string)); tvp.Columns.Add("TenHanhKhach", typeof(string));
                tvp.Columns.Add("NgaySinh", typeof(DateTime)); tvp.Columns.Add("CCCD_HanhKhach", typeof(string));
                tvp.Columns.Add("LoaiGiayTo", typeof(string)); tvp.Columns.Add("SoGiayTo", typeof(string));
                tvp.Columns.Add("HanHoChieu", typeof(DateTime)); tvp.Columns.Add("QuocTich", typeof(string));
                tvp.Columns.Add("LoaiHanhKhach", typeof(string)); tvp.Columns.Add("NguoiLonDiCung", typeof(string));
                tvp.Columns.Add("GiaCoBan", typeof(decimal)); tvp.Columns.Add("ThuePhi", typeof(decimal)); tvp.Columns.Add("GiaVe", typeof(decimal));

                tvp.Rows.Add("DI", 1, maCB, maGhe, maHangGhe, tenHK.Trim().ToUpperInvariant(), ngaySinh.Date,
                    soGiayTo.Trim().ToUpperInvariant(), loaiGiayTo, soGiayTo.Trim().ToUpperInvariant(), DBNull.Value,
                    "Việt Nam", "Người lớn", DBNull.Value, giaSauHang, thue, tongVe);

                string pnr = "PNR" + DateTime.Now.ToString("yyMMdd") + Random.Shared.Next(1000, 9999);
                using (var cmd = new SqlCommand("sp_DatVeMayBay_Batch", conn, tx))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaDatCho", pnr);
                    cmd.Parameters.AddWithValue("@MaKH", maKH);
                    cmd.Parameters.AddWithValue("@LoaiHanhTrinh", "MOT_CHIEU");
                    cmd.Parameters.AddWithValue("@MaKM", DBNull.Value);
                    cmd.Parameters.AddWithValue("@NguoiLienHe", tenHK.Trim());
                    cmd.Parameters.AddWithValue("@SDTLienHe", sdt.Trim());
                    cmd.Parameters.AddWithValue("@EmailLienHe", string.IsNullOrWhiteSpace(email) ? $"{maKH.ToLowerInvariant()}@guest.skyvn.vn" : email.Trim());
                    cmd.Parameters.AddWithValue("@GhiChu", $"Bán vé tại quầy bởi {tenNV} ({maNV})");
                    var p = cmd.Parameters.AddWithValue("@DSVe", tvp);
                    p.SqlDbType = SqlDbType.Structured; p.TypeName = "ChiTietDatVe_Type";
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var upMeta = new SqlCommand("UPDATE dbo.PhieuDatCho SET KenhDat = N'QUẦY', MaNV_TaoDon = @NV WHERE MaDatCho = @PNR;", conn, tx))
                {
                    upMeta.Parameters.AddWithValue("@NV", maNV);
                    upMeta.Parameters.AddWithValue("@PNR", pnr);
                    await upMeta.ExecuteNonQueryAsync();
                }

                if (thuTienNgay)
                {
                    string maHD = "HD" + DateTime.Now.ToString("yyMMddHHmm") + Random.Shared.Next(100, 999);
                    if (maHD.Length > 15) maHD = maHD[..15];
                    using var cmdPay = new SqlCommand("sp_ThanhToanDonVe", conn, tx);
                    cmdPay.CommandType = CommandType.StoredProcedure;
                    cmdPay.Parameters.AddWithValue("@MaHD", maHD);
                    cmdPay.Parameters.AddWithValue("@MaDatCho", pnr);
                    cmdPay.Parameters.AddWithValue("@MaNV", maNV);
                    cmdPay.Parameters.AddWithValue("@PhuongThuc", string.IsNullOrWhiteSpace(phuongThuc) ? "Tiền mặt" : phuongThuc);
                    cmdPay.Parameters.AddWithValue("@MaGiaoDich", $"POS_{pnr}");
                    await cmdPay.ExecuteNonQueryAsync();

                }

                tx.Commit();
                await _seatService.BroadcastSeatChangeAsync(maCB, new[] { maGhe }, true, thuTienNgay ? "sold" : "held");

                await _audit.LogAsync("NV", maNV, tenNV, "COUNTER_BOOKING", "PhieuDatCho", pnr, null,
                    new { maCB, maGhe, tenHK, tongVe, thuTienNgay, phuongThuc }, ip);

                return (true, thuTienNgay
                    ? $"Đã bán vé & thu tiền tại quầy thành công! PNR: {pnr} — Tổng: {tongVe:N0}đ."
                    : $"Đã giữ chỗ 15 phút tại quầy cho PNR: {pnr}!", pnr);
            }
            catch (SqlException ex)
            {
                return (false, ex.Message, null);
            }
        }

        private static readonly HashSet<string> CounterMethods = ["Tiền mặt", "Thẻ ATM nội địa", "VietQR"];

        public async Task<(bool Ok, string Message)> FinishCounterBookingAsync(string pnr, string? method, bool collect,
            string staff, string staffName, bool isAdmin, string? ip)
        {
            if (collect && (method == null || !CounterMethods.Contains(method)))
                return (false, "Chọn phương thức thu tiền tại quầy.");
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            var released = new List<(string Flight, int Seat)>();
            try
            {
                using var booking = new SqlCommand("""
                    SELECT TrangThai FROM dbo.PhieuDatCho WITH (UPDLOCK,HOLDLOCK)
                    WHERE MaDatCho=@PNR AND KenhDat=N'QUẦY' AND (@Admin=1 OR MaNV_TaoDon=@NV);
                    """, conn, tx);
                booking.Parameters.AddWithValue("@PNR", pnr);
                booking.Parameters.AddWithValue("@NV", staff);
                booking.Parameters.AddWithValue("@Admin", isAdmin);
                string? state = (string?)await booking.ExecuteScalarAsync();
                if (state == "Đã thanh toán" && collect)
                    return (true, "Đơn đã được thu tiền trước đó.");
                if (state != "Chờ thanh toán")
                    return (false, "Đơn không được phân cho bạn hoặc không còn giữ chỗ.");

                if (collect)
                {
                    using var pay = new SqlCommand("dbo.sp_ThanhToanDonVe", conn, tx) { CommandType = CommandType.StoredProcedure };
                    pay.Parameters.AddWithValue("@MaHD", $"HD{Guid.NewGuid():N}"[..15].ToUpperInvariant());
                    pay.Parameters.AddWithValue("@MaDatCho", pnr);
                    pay.Parameters.AddWithValue("@MaNV", staff);
                    pay.Parameters.AddWithValue("@PhuongThuc", method!);
                    pay.Parameters.AddWithValue("@MaGiaoDich", $"POS_{pnr}");
                    pay.Parameters.AddWithValue("@SuppressResult", true);
                    await pay.ExecuteNonQueryAsync();
                }
                else
                {
                    using var cancel = new SqlCommand("dbo.sp_KetThucDonCho", conn, tx) { CommandType = CommandType.StoredProcedure };
                    cancel.Parameters.AddWithValue("@PNR", pnr);
                    cancel.Parameters.AddWithValue("@TrangThai", "Đã hủy");
                    using var rows = await cancel.ExecuteReaderAsync();
                    while (await rows.ReadAsync()) released.Add((rows.GetString(0), rows.GetInt32(1)));
                }
                tx.Commit();
            }
            catch (SqlException ex)
            {
                return (false, ex.Message);
            }
            if (collect)
                await _seatService.BroadcastPaymentSeatsAsync(pnr, $"POS_{pnr}", "VE_MAY_BAY");
            else
                foreach (var flight in released.GroupBy(s => s.Flight))
                    await _seatService.BroadcastSeatChangeAsync(flight.Key, flight.Select(s => s.Seat).ToArray(), false, "available");

            await _audit.LogAsync("NV", staff, staffName, collect ? "COLLECT_COUNTER_ORDER" : "CANCEL_COUNTER_ORDER",
                "PhieuDatCho", pnr, null, new { method }, ip);
            return (true, collect ? $"Đã thu tiền và xuất vé cho {pnr}." : $"Đã hủy đơn giữ chỗ {pnr}.");
        }

        public async Task<(bool Ok, string Message)> OpenCashierShiftAsync(string maNV, string tenNV, decimal tienMatDauCa, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using (var check = new SqlCommand("SELECT COUNT(*) FROM dbo.KetCaThuNgan WHERE MaNV = @NV AND TrangThai = N'Đang mở ca';", conn))
            {
                check.Parameters.AddWithValue("@NV", maNV);
                if (Convert.ToInt32(await check.ExecuteScalarAsync()) > 0)
                    return (false, "Bạn đang có một ca thu ngân chưa đóng. Vui lòng kết ca hiện tại trước!");
            }

            using var ins = new SqlCommand("INSERT INTO dbo.KetCaThuNgan (MaNV, GioMoCa, TienMatDauCa, TrangThai) VALUES (@NV, GETDATE(), @Tien, N'Đang mở ca');", conn);
            ins.Parameters.AddWithValue("@NV", maNV);
            ins.Parameters.AddWithValue("@Tien", Math.Max(0m, tienMatDauCa));
            await ins.ExecuteNonQueryAsync();

            await _audit.LogAsync("NV", maNV, tenNV, "OPEN_CASHIER_SHIFT", "KetCaThuNgan", maNV, null, new { tienMatDauCa }, ip);
            return (true, $"Đã mở ca thu ngân với tiền mặt đầu ca {tienMatDauCa:N0}đ.");
        }

        public async Task<(bool Ok, string Message)> CloseCashierShiftAsync(int maKetCa, string maNV, string tenNV, decimal tienMatNopVe, string? ghiChu, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            DateTime gioMoCa;
            decimal dauCa;
            using (var q = new SqlCommand("SELECT GioMoCa, TienMatDauCa FROM dbo.KetCaThuNgan WHERE MaKetCa = @Id AND MaNV = @NV AND TrangThai = N'Đang mở ca';", conn))
            {
                q.Parameters.AddWithValue("@Id", maKetCa);
                q.Parameters.AddWithValue("@NV", maNV);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy ca đang mở của bạn.");
                gioMoCa = rd.GetDateTime(0); dauCa = rd.GetDecimal(1);
            }

            decimal tm = Convert.ToDecimal(await new SqlCommand("SELECT ISNULL(SUM(TongTien), 0) FROM dbo.HoaDon WHERE TrangThai = N'Đã thanh toán' AND PhuongThuc = N'Tiền mặt' AND NgayThanhToan >= @Mo;", conn) { Parameters = { new SqlParameter("@Mo", gioMoCa) } }.ExecuteScalarAsync());
            decimal ck = Convert.ToDecimal(await new SqlCommand("SELECT ISNULL(SUM(TongTien), 0) FROM dbo.HoaDon WHERE TrangThai = N'Đã thanh toán' AND PhuongThuc LIKE N'%VietQR%' AND NgayThanhToan >= @Mo;", conn) { Parameters = { new SqlParameter("@Mo", gioMoCa) } }.ExecuteScalarAsync());
            decimal vi = Convert.ToDecimal(await new SqlCommand("SELECT ISNULL(SUM(TongTien), 0) FROM dbo.HoaDon WHERE TrangThai = N'Đã thanh toán' AND PhuongThuc NOT IN (N'Tiền mặt') AND PhuongThuc NOT LIKE N'%VietQR%' AND NgayThanhToan >= @Mo;", conn) { Parameters = { new SqlParameter("@Mo", gioMoCa) } }.ExecuteScalarAsync());
            decimal chiHoan = Convert.ToDecimal(await new SqlCommand("SELECT ISNULL(SUM(SoTienHoan), 0) FROM dbo.HoanTien WHERE TrangThai = N'Đã chi' AND MaNVChi = @NV AND NgayChi >= @Mo;", conn) { Parameters = { new SqlParameter("@NV", maNV), new SqlParameter("@Mo", gioMoCa) } }.ExecuteScalarAsync());

            decimal kyVongMat = dauCa + tm;
            decimal chenhLech = tienMatNopVe - kyVongMat;

            using var up = new SqlCommand(@"
                UPDATE dbo.KetCaThuNgan
                SET GioDongCa = GETDATE(), TienMatThuTrongCa = @TM, ChuyenKhoanTrongCa = @CK, ViDienTuTrongCa = @Vi,
                    TienChiHoanTrongCa = @Hoan, TienMatNopVe = @Nop, ChenhLech = @CL, TrangThai = N'Chờ xác nhận', GhiChu = @GC
                WHERE MaKetCa = @Id;", conn);
            up.Parameters.AddWithValue("@TM", tm);
            up.Parameters.AddWithValue("@CK", ck);
            up.Parameters.AddWithValue("@Vi", vi);
            up.Parameters.AddWithValue("@Hoan", chiHoan);
            up.Parameters.AddWithValue("@Nop", tienMatNopVe);
            up.Parameters.AddWithValue("@CL", chenhLech);
            up.Parameters.AddWithValue("@GC", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
            up.Parameters.AddWithValue("@Id", maKetCa);
            await up.ExecuteNonQueryAsync();

            await _notification.GuiChoVaiTroAsync(2, "KET_CA_THU_NGAN",
                $"Biên bản kết ca #{maKetCa} chờ xác nhận ({tenNV})",
                $"Thu ngân {tenNV} đóng ca: Tiền mặt nộp {tienMatNopVe:N0}đ, chênh lệch {chenhLech:N0}đ.",
                "/Admin/KetCa", maKetCa.ToString(), chenhLech != 0 ? "Cảnh báo" : "Thông tin", chiTruongNhom: true);

            await _audit.LogAsync("NV", maNV, tenNV, "CLOSE_CASHIER_SHIFT", "KetCaThuNgan", maKetCa.ToString(), null,
                new { tm, ck, vi, chiHoan, tienMatNopVe, chenhLech }, ip);
            return (true, $"Đã gửi biên bản kết ca #{maKetCa} chờ Trưởng nhóm / Admin xác nhận (Chênh lệch: {chenhLech:N0}đ).");
        }

        public async Task<(bool Ok, string Message)> ConfirmCashierShiftAsync(int maKetCa, string maNVXacNhan, string tenNVXacNhan, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var up = new SqlCommand(@"
                UPDATE dbo.KetCaThuNgan
                SET TrangThai = N'Đã xác nhận', NguoiXacNhan = @NV, NgayXacNhan = GETDATE()
                WHERE MaKetCa = @Id AND TrangThai = N'Chờ xác nhận';", conn);
            up.Parameters.AddWithValue("@NV", maNVXacNhan);
            up.Parameters.AddWithValue("@Id", maKetCa);
            if (await up.ExecuteNonQueryAsync() == 0) return (false, "Ca thu ngân không ở trạng thái Chờ xác nhận.");

            await _audit.LogAsync("NV", maNVXacNhan, tenNVXacNhan, "CONFIRM_CASHIER_SHIFT", "KetCaThuNgan", maKetCa.ToString(), null, null, ip);
            return (true, $"Đã xác nhận biên bản kết ca #{maKetCa}. Có thể in Biên bản kết ca PDF!");
        }

        public async Task<(bool Ok, string Message)> ApproveVatInvoiceAsync(string maHD, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            int seq = Convert.ToInt32(await new SqlCommand("SELECT COUNT(*) + 1 FROM dbo.HoaDon WHERE SoHoaDonVAT IS NOT NULL;", conn).ExecuteScalarAsync());
            string soVat = $"VAT-{DateTime.Now:yyyy}-{seq:D6}";

            using var up = new SqlCommand(@"
                UPDATE dbo.HoaDon
                SET DaXuatHoaDon = 1, TrangThaiVAT = N'Đã xuất VAT', SoHoaDonVAT = ISNULL(SoHoaDonVAT, @SoVat), MaNV_XuatVAT = @NV
                WHERE MaHD = @HD;", conn);
            up.Parameters.AddWithValue("@SoVat", soVat);
            up.Parameters.AddWithValue("@NV", maNV);
            up.Parameters.AddWithValue("@HD", maHD);
            await up.ExecuteNonQueryAsync();

            await _audit.LogAsync("NV", maNV, tenNV, "ISSUE_VAT_INVOICE", "HoaDon", maHD, null, new { soVat }, ip);
            return (true, $"Đã cấp số hóa đơn VAT {soVat} cho hóa đơn {maHD}!");
        }

        public async Task<(bool Ok, string Message)> AdjustOrCancelVatInvoiceAsync(string maHD, string lyDo, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var up = new SqlCommand(@"
                UPDATE dbo.HoaDon
                SET TrangThaiVAT = N'Đã hủy/điều chỉnh', GhiChu = ISNULL(GhiChu, N'') + N' | Điều chỉnh VAT: ' + @LyDo
                WHERE MaHD = @HD;", conn);
            up.Parameters.AddWithValue("@LyDo", string.IsNullOrWhiteSpace(lyDo) ? "Điều chỉnh do hủy vé" : lyDo.Trim());
            up.Parameters.AddWithValue("@HD", maHD);
            await up.ExecuteNonQueryAsync();

            await _audit.LogAsync("NV", maNV, tenNV, "CANCEL_ADJUST_VAT", "HoaDon", maHD, null, new { lyDo }, ip);
            return (true, $"Đã lập điều chỉnh / hủy hóa đơn VAT cho {maHD}.");
        }

        public async Task<(bool Ok, string Message)> AirportCounterCheckInAsync(
            string maVe, int? maGheMoi, decimal hanhLyKg, decimal phiQuaCuoc, string maNV, string tenNV, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string? maCB = null, trangThai = null, maKH = null;
            DateTime gioBay;
            using (var q = new SqlCommand(@"
                SELECT v.MaChuyenBay, v.TrangThai, cb.NgayGioBay, pdc.MaKH, CAST(CASE WHEN (cb.NgayGioBay <= GETDATE() OR cb.TrangThai IN (N'Đã cất cánh', N'Đã hạ cánh')) THEN 1 ELSE 0 END AS bit)
                FROM dbo.VeMayBay v WITH (UPDLOCK)
                JOIN dbo.ChuyenBay cb WITH (UPDLOCK) ON v.MaChuyenBay = cb.MaChuyenBay
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE v.MaVe = @V;", conn, tx))
            {
                q.Parameters.AddWithValue("@V", maVe);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy vé.");
                if (rd.GetBoolean(4)) return (false, "Chuyến bay đã khởi hành");
                maCB = rd.GetString(0); trangThai = rd.GetString(1); gioBay = rd.GetDateTime(2); maKH = rd.GetString(3);
            }

            if (trangThai != "Đã xuất vé") return (false, $"Vé đang ở trạng thái '{trangThai}', không thể Check-in tại quầy.");
            if ((gioBay - DateTime.Now).TotalHours is < 1 or > 24)
                return (false, "Check-in mở từ 24 giờ đến 60 phút trước giờ bay.");

            if (maGheMoi.HasValue && maGheMoi.Value > 0)
            {
                using var cmdSwap = new SqlCommand("sp_DoiGheSauDatVe", conn, tx);
                cmdSwap.CommandType = CommandType.StoredProcedure;
                cmdSwap.Parameters.AddWithValue("@MaVe", maVe);
                cmdSwap.Parameters.AddWithValue("@MaGheMoi", maGheMoi.Value);
                try { await cmdSwap.ExecuteNonQueryAsync(); }
                catch (SqlException ex) { return (false, ex.Message); }
            }

            using (var up = new SqlCommand(@"
                UPDATE v
                SET TrangThai = N'Đã Check-in', HanhLyKyGuiThucTeKg = @Kg, PhiQuaCuoc = @Phi,
                    MaNV_CheckIn = @NV, NgayCheckIn = GETDATE(), KenhCheckIn = N'QUẦY'
                FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                WHERE v.MaVe = @V AND v.TrangThai = N'Đã xuất vé'
                  AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh')
                  AND cb.NgayGioBay BETWEEN DATEADD(MINUTE, 60, GETDATE()) AND DATEADD(HOUR, 24, GETDATE());", conn, tx))
            {
                up.Parameters.AddWithValue("@Kg", Math.Max(0m, hanhLyKg));
                up.Parameters.AddWithValue("@Phi", Math.Max(0m, phiQuaCuoc));
                up.Parameters.AddWithValue("@NV", maNV);
                up.Parameters.AddWithValue("@V", maVe);
                if (await up.ExecuteNonQueryAsync() != 1)
                    return (false, "Vé không còn đủ điều kiện check-in.");
            }

            tx.Commit();
            await _notification.GuiAsync("KH", maKH!, "AIRPORT_CHECKIN",
                $"Đã làm thủ tục tại quầy sân bay — Vé {maVe}",
                $"Nhân viên sân bay {tenNV} ({maNV}) đã check-in chuyến {maCB}, hành lý ký gửi {hanhLyKg:0.#}kg" + (phiQuaCuoc > 0 ? $" (phí quá cước {phiQuaCuoc:N0}đ)." : "."),
                $"/CheckIn/BoardingPassPdf?maVe={maVe}", maVe);

            await _audit.LogAsync("NV", maNV, tenNV, "AIRPORT_COUNTER_CHECKIN", "VeMayBay", maVe,
                new { TrangThai = "Đã xuất vé" }, new { TrangThai = "Đã Check-in", hanhLyKg, phiQuaCuoc, maGheMoi }, ip);

            return (true, $"Check-in tại quầy thành công cho vé {maVe}! Có thể in Thẻ lên tàu (Boarding Pass PDF) ngay.");
        }
    }
}
