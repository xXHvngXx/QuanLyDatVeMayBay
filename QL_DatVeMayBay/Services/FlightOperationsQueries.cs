using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;

namespace QL_DatVeMayBay.Services
{
    internal static class FlightOperationsQueries
    {
        public static readonly string[] AllowedStatuses =
            ["Đang mở bán", "Hết vé", "Đã cất cánh", "Đã hủy"];

        public static DataTable GetFlightStatus(string? maChuyenBay, DateTime filterDate, string? sanBayDi, string? sanBayDen) =>
            DatabaseHelper.ExecuteQuery(@"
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

        public static DataTable GetAirports() =>
            DatabaseHelper.ExecuteQuery("SELECT MaSanBay, ThanhPho FROM dbo.SanBay WHERE TrangThai = 1 ORDER BY ThanhPho;");

        public static DataTable GetAirportsFull() =>
            DatabaseHelper.ExecuteQuery("SELECT MaSanBay, TenSanBay, ThanhPho, QuocGia, TrangThai FROM dbo.SanBay ORDER BY QuocGia, MaSanBay;");

        public static DataTable GetAirlines() =>
            DatabaseHelper.ExecuteQuery("SELECT MaHang, TenHang FROM dbo.HangHangKhong ORDER BY MaHang;");

        public static DataTable GetRoutes() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT tb.MaTuyenBay, tb.MaSanBayDi, sb1.ThanhPho AS ThanhPhoDi,
                       tb.MaSanBayDen, sb2.ThanhPho AS ThanhPhoDen, tb.KhoangCachKm
                FROM dbo.TuyenBay tb
                JOIN dbo.SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay
                JOIN dbo.SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
                ORDER BY tb.MaSanBayDi, tb.MaSanBayDen;");

        public static DataTable GetAircraft() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT mb.MaMayBay, mb.TenMayBay, mb.MaHang, h.TenHang, mb.TongSoGhe, mb.TrangThai
                FROM dbo.MayBay mb
                JOIN dbo.HangHangKhong h ON mb.MaHang = h.MaHang
                ORDER BY mb.MaHang, mb.MaMayBay;");

        public static DataTable GetPendingAirlineCancelFlights() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT v.MaChuyenBay, COUNT(*) AS SoYeuCauCho, SUM(yc.SoTienHoan) AS TongTienHoan
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe
                WHERE yc.DoSuCoChuyenBay = 1
                  AND yc.LoaiYeuCau = N'Hủy vé'
                  AND yc.TrangThai IN (N'Chờ tiếp nhận', N'Đang thẩm định', N'Chờ duyệt', N'Chờ chi hoàn')
                GROUP BY v.MaChuyenBay
                ORDER BY MAX(yc.NgayYeuCau) DESC, v.MaChuyenBay DESC;");

        public static (DataTable Rows, int Total) GetAdminFlightsPaged(
            DateTime? ngay, string? maTuyen, string? trangThai, string sort, int page, int pageSize)
        {
            const string whereSql = @"
                WHERE (@Ngay IS NULL OR CAST(cb.NgayGioBay AS date) = @Ngay)
                  AND (@Tuyen IS NULL OR cb.MaTuyenBay = @Tuyen)
                  AND (@TT IS NULL OR cb.TrangThai = @TT)";

            string orderBySql = sort switch
            {
                "newest" => "cb.NgayGioBay DESC, cb.MaChuyenBay DESC",
                "oldest" => "cb.NgayGioBay ASC, cb.MaChuyenBay ASC",
                _ => @"CASE WHEN cb.NgayGioBay > GETDATE() AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh') THEN 0 ELSE 1 END,
                       CASE WHEN cb.NgayGioBay > GETDATE() AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh') THEN cb.NgayGioBay END ASC,
                       cb.NgayGioBay DESC, cb.MaChuyenBay DESC"
            };

            SqlParameter[] MakeParams() =>
            [
                new SqlParameter("@Ngay", ngay.HasValue ? ngay.Value.Date : DBNull.Value),
                new SqlParameter("@Tuyen", string.IsNullOrWhiteSpace(maTuyen) ? DBNull.Value : maTuyen.Trim()),
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai.Trim())
            ];

            int total = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                $"SELECT COUNT(*) FROM dbo.ChuyenBay cb {whereSql};", CommandType.Text, MakeParams()));

            int offset = Math.Max(0, (page - 1) * pageSize);
            var listParams = MakeParams().Concat([
                new SqlParameter("@Off", offset),
                new SqlParameter("@Take", pageSize)
            ]).ToArray();

            var dt = DatabaseHelper.ExecuteQuery($@"
                SELECT cb.MaChuyenBay, cb.MaTuyenBay, tb.MaSanBayDi, sb1.ThanhPho AS ThanhPhoDi,
                       tb.MaSanBayDen, sb2.ThanhPho AS ThanhPhoDen,
                       mb.MaHang, h.TenHang AS TenHangHangKhong, mb.MaMayBay, mb.TenMayBay, mb.TongSoGhe,
                       cb.NgayGioBay, cb.NgayGioDenDK, cb.GiaVeCoBan, cb.SoGheTrong, cb.TrangThai,
                       dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, 'ECO') AS GiaECO,
                       dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, 'BUS') AS GiaBUS,
                       dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, 'FIR') AS GiaFIR,
                       (SELECT COUNT(*) FROM dbo.VeMayBay v
                        WHERE v.MaChuyenBay = cb.MaChuyenBay
                          AND v.TrangThai NOT IN (N'Đã hủy', N'Đã đổi')) AS SoVeDaDat
                FROM dbo.ChuyenBay cb
                JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                JOIN dbo.SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay
                JOIN dbo.SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
                JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
                JOIN dbo.HangHangKhong h ON mb.MaHang = h.MaHang
                {whereSql}
                ORDER BY {orderBySql}
                OFFSET @Off ROWS FETCH NEXT @Take ROWS ONLY;",
                CommandType.Text, listParams);

            return (dt, total);
        }

        public static async Task<(bool Ok, string Message)> CreateFlightAsync(
            string connStr, IAuditService audit,
            string maChuyenBay, string maTuyenBay, string maMayBay,
            DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan,
            string maNV, string tenNV, string ip)
        {
            string ma = (maChuyenBay ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(ma) || ma.Length > 20)
                return (false, "Mã chuyến bay không hợp lệ (1–20 ký tự).");
            if (giaVeCoBan <= 0)
                return (false, "Giá vé cơ bản phải lớn hơn 0 VNĐ.");
            if (ngayGioBay <= DateTime.Now)
                return (false, "Giờ khởi hành phải nằm trong tương lai.");
            if (ngayGioDenDK <= ngayGioBay)
                return (false, "Giờ đến dự kiến phải sau giờ khởi hành.");

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            using (var dup = new SqlCommand("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE MaChuyenBay = @Ma;", conn))
            {
                dup.Parameters.AddWithValue("@Ma", ma);
                if (Convert.ToInt32(await dup.ExecuteScalarAsync()) > 0)
                    return (false, $"Mã chuyến bay {ma} đã tồn tại.");
            }

            int soGhe;
            using (var mbCmd = new SqlCommand(@"
                SELECT TOP 1 CASE WHEN EXISTS (SELECT 1 FROM dbo.GheNgoi g WHERE g.MaMayBay = m.MaMayBay AND g.TrangThai = 1)
                                  THEN (SELECT COUNT(*) FROM dbo.GheNgoi g WHERE g.MaMayBay = m.MaMayBay AND g.TrangThai = 1)
                                  ELSE m.TongSoGhe END
                FROM dbo.MayBay m WHERE m.MaMayBay = @MB AND m.TrangThai <> N'Bảo trì';", conn))
            {
                mbCmd.Parameters.AddWithValue("@MB", maMayBay);
                object? obj = await mbCmd.ExecuteScalarAsync();
                if (obj == null || obj == DBNull.Value)
                    return (false, "Máy bay không tồn tại hoặc đang bảo trì.");
                soGhe = Convert.ToInt32(obj);
            }

            using (var overlap = new SqlCommand(@"
                SELECT TOP 1 MaChuyenBay FROM dbo.ChuyenBay
                WHERE MaMayBay = @MB AND TrangThai <> N'Đã hủy'
                  AND NgayGioBay < DATEADD(MINUTE, 45, @Den)
                  AND NgayGioDenDK > DATEADD(MINUTE, -45, @Di);", conn))
            {
                overlap.Parameters.AddWithValue("@MB", maMayBay);
                overlap.Parameters.AddWithValue("@Di", ngayGioBay);
                overlap.Parameters.AddWithValue("@Den", ngayGioDenDK);
                if (await overlap.ExecuteScalarAsync() is string conflict)
                    return (false, $"Máy bay {maMayBay} bị trùng lịch với chuyến {conflict} (cần cách nhau tối thiểu 45 phút).");
            }

            int durationMin = Math.Max(15, (int)Math.Round((ngayGioDenDK - ngayGioBay).TotalMinutes));
            using (var ins = new SqlCommand(@"
                INSERT INTO dbo.ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
                VALUES (@Ma, @Tuyen, @MB, @Di, @Den, @Phut, @Gia, @Ghe, N'Đang mở bán');", conn))
            {
                ins.Parameters.AddWithValue("@Ma", ma);
                ins.Parameters.AddWithValue("@Tuyen", maTuyenBay);
                ins.Parameters.AddWithValue("@MB", maMayBay);
                ins.Parameters.AddWithValue("@Di", ngayGioBay);
                ins.Parameters.AddWithValue("@Den", ngayGioDenDK);
                ins.Parameters.AddWithValue("@Phut", durationMin);
                ins.Parameters.AddWithValue("@Gia", giaVeCoBan);
                ins.Parameters.AddWithValue("@Ghe", soGhe);
                await ins.ExecuteNonQueryAsync();
            }

            await audit.LogAsync("NV", maNV, tenNV, "CREATE_FLIGHT", "ChuyenBay", ma,
                null, new { maTuyenBay, maMayBay, ngayGioBay, ngayGioDenDK, giaVeCoBan, soGhe }, ip);
            return (true, $"Đã tạo chuyến bay {ma} thành công ({soGhe} ghế mở bán).");
        }

        public static async Task<(bool Ok, string Message)> EditFlightAsync(
            string connStr, IAuditService audit,
            string maChuyenBay, DateTime ngayGioBay, DateTime ngayGioDenDK, decimal giaVeCoBan,
            string maNV, string tenNV, string ip)
        {
            string ma = (maChuyenBay ?? "").Trim().ToUpperInvariant();
            if (giaVeCoBan <= 0) return (false, "Giá vé cơ bản phải lớn hơn 0 VNĐ.");
            if (ngayGioBay <= DateTime.Now) return (false, "Giờ khởi hành mới phải nằm trong tương lai.");
            if (ngayGioDenDK <= ngayGioBay) return (false, "Giờ đến dự kiến phải sau giờ khởi hành.");

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            string? maMayBay = null;
            int bookedCount = 0;
            using (var q = new SqlCommand(@"
                SELECT cb.MaMayBay,
                       (SELECT COUNT(*) FROM dbo.VeMayBay v WHERE v.MaChuyenBay = cb.MaChuyenBay AND v.TrangThai NOT IN (N'Đã hủy', N'Đã đổi'))
                FROM dbo.ChuyenBay cb WHERE cb.MaChuyenBay = @Ma;", conn))
            {
                q.Parameters.AddWithValue("@Ma", ma);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, $"Không tìm thấy chuyến bay {ma}.");
                maMayBay = rd.GetString(0);
                bookedCount = rd.GetInt32(1);
            }

            if (bookedCount > 0)
                return (false, $"Chuyến bay {ma} đã có {bookedCount} vé đặt, không thể sửa giờ/giá (chỉ được đổi trạng thái).");

            using (var overlap = new SqlCommand(@"
                SELECT TOP 1 MaChuyenBay FROM dbo.ChuyenBay
                WHERE MaMayBay = @MB AND MaChuyenBay <> @Ma AND TrangThai <> N'Đã hủy'
                  AND NgayGioBay < DATEADD(MINUTE, 45, @Den)
                  AND NgayGioDenDK > DATEADD(MINUTE, -45, @Di);", conn))
            {
                overlap.Parameters.AddWithValue("@MB", maMayBay!);
                overlap.Parameters.AddWithValue("@Ma", ma);
                overlap.Parameters.AddWithValue("@Di", ngayGioBay);
                overlap.Parameters.AddWithValue("@Den", ngayGioDenDK);
                if (await overlap.ExecuteScalarAsync() is string conflict)
                    return (false, $"Giờ bay mới bị trùng lịch tàu bay {maMayBay} với chuyến {conflict}.");
            }

            int durationMin = Math.Max(15, (int)Math.Round((ngayGioDenDK - ngayGioBay).TotalMinutes));
            using (var up = new SqlCommand(@"
                UPDATE dbo.ChuyenBay
                SET NgayGioBay = @Di, NgayGioDenDK = @Den, ThoiGianBay = @Phut, GiaVeCoBan = @Gia
                WHERE MaChuyenBay = @Ma;", conn))
            {
                up.Parameters.AddWithValue("@Di", ngayGioBay);
                up.Parameters.AddWithValue("@Den", ngayGioDenDK);
                up.Parameters.AddWithValue("@Phut", durationMin);
                up.Parameters.AddWithValue("@Gia", giaVeCoBan);
                up.Parameters.AddWithValue("@Ma", ma);
                await up.ExecuteNonQueryAsync();
            }

            await audit.LogAsync("NV", maNV, tenNV, "UPDATE_FLIGHT", "ChuyenBay", ma,
                null, new { ngayGioBay, ngayGioDenDK, giaVeCoBan }, ip);
            return (true, $"Đã cập nhật giờ và giá chuyến bay {ma}.");
        }

        public static async Task<(bool Ok, string Message, int CreatedRefundCount)> UpdateFlightStatusAsync(
            string connStr, IAuditService audit, INotificationService notif, ISeatService seatService, ITimelineService timeline,
            string maChuyenBay, string trangThaiMoi, string? lyDo,
            string maNV, string tenNV, string ip)
        {
            string ma = (maChuyenBay ?? "").Trim().ToUpperInvariant();
            if (!AllowedStatuses.Contains(trangThaiMoi))
                return (false, "Trạng thái chuyến bay không hợp lệ.", 0);

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            string? oldStatus = null;
            DateTime gioBay = DateTime.MinValue;
            using (var q = new SqlCommand("SELECT TrangThai, NgayGioBay FROM dbo.ChuyenBay WITH (UPDLOCK, HOLDLOCK) WHERE MaChuyenBay = @Ma;", conn, tx))
            {
                q.Parameters.AddWithValue("@Ma", ma);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync())
                {
                    DatabaseHelper.SafeRollback(tx);
                    return (false, $"Không tìm thấy chuyến bay {ma}.", 0);
                }
                oldStatus = rd.GetString(0);
                gioBay = rd.GetDateTime(1);
            }

            if (trangThaiMoi == "Đã hủy" && (gioBay <= DateTime.Now || oldStatus is "Đã cất cánh" or "Đã hạ cánh"))
            {
                DatabaseHelper.SafeRollback(tx);
                return (false, $"Chuyến bay {ma} đã khởi hành hoặc hạ cánh, không thể hủy chuyến.", 0);
            }

            string lyDoFull = string.IsNullOrWhiteSpace(lyDo)
                ? $"Hãng huỷ chuyến {ma}"
                : $"Hãng huỷ chuyến {ma}: {lyDo.Trim()}";

            using (var up = new SqlCommand(@"
                UPDATE dbo.ChuyenBay
                SET TrangThai = @TT,
                    LyDoHoanHuy = CASE WHEN @TT = N'Đã hủy' THEN @LyDo ELSE LyDoHoanHuy END
                WHERE MaChuyenBay = @Ma;", conn, tx))
            {
                up.Parameters.AddWithValue("@TT", trangThaiMoi);
                up.Parameters.AddWithValue("@LyDo", lyDoFull);
                up.Parameters.AddWithValue("@Ma", ma);
                await up.ExecuteNonQueryAsync();
            }

            if (trangThaiMoi != "Đã hủy")
            {
                tx.Commit();
                await audit.LogAsync("NV", maNV, tenNV, "UPDATE_FLIGHT_STATUS", "ChuyenBay", ma,
                    new { TrangThai = oldStatus }, new { TrangThai = trangThaiMoi }, ip);
                return (true, $"Đã đổi trạng thái chuyến {ma} sang '{trangThaiMoi}'.", 0);
            }

            // HỦY CHUYẾN: trong CÙNG transaction, tự tạo yêu cầu hoàn tiền 100% cho mọi vé hợp lệ (chống trùng) và nhả ghế
            var activeTickets = new List<(string MaVe, string MaDatCho, string MaKH, decimal GiaVe, int? MaGhe)>();
            using (var qVe = new SqlCommand(@"
                SELECT v.MaVe, v.MaDatCho, p.MaKH, v.GiaVe, v.MaGhe
                FROM dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
                JOIN dbo.PhieuDatCho p WITH (UPDLOCK, HOLDLOCK) ON v.MaDatCho = p.MaDatCho
                WHERE v.MaChuyenBay = @Ma
                  AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                  AND p.TrangThai = N'Đã thanh toán';", conn, tx))
            {
                qVe.Parameters.AddWithValue("@Ma", ma);
                using var rd = await qVe.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    activeTickets.Add((
                        rd.GetString(0),
                        rd.GetString(1),
                        rd.GetString(2),
                        rd.GetDecimal(3),
                        rd.IsDBNull(4) ? null : rd.GetInt32(4)));
                }
            }

            // Tính thêm dịch vụ đã thanh toán theo từng PNR để hoàn 100% (giá vé + thuế phí + dịch vụ đã mua)
            var pnrAddonMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var pnr in activeTickets.Select(t => t.MaDatCho).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var qDv = new SqlCommand(@"
                    SELECT ISNULL(SUM(ThanhTien), 0)
                    FROM dbo.ChiTietDichVuDatVe
                    WHERE MaDatCho = @PNR AND TrangThaiThanhToan = N'Đã thanh toán';", conn, tx);
                qDv.Parameters.AddWithValue("@PNR", pnr);
                pnrAddonMap[pnr] = Convert.ToDecimal(await qDv.ExecuteScalarAsync());
            }

            var createdList = new List<(int MaYC, string MaVe, string MaDatCho, string MaKH, decimal SoTienHoan)>();
            var releasedSeats = new List<int>();

            foreach (var grp in activeTickets.GroupBy(t => t.MaDatCho, StringComparer.OrdinalIgnoreCase))
            {
                var list = grp.ToList();
                decimal totalAddon = pnrAddonMap.GetValueOrDefault(grp.Key, 0m);
                decimal perTicketAddon = list.Count > 0 ? Math.Floor(totalAddon / list.Count) : 0m;
                decimal remainderAddon = totalAddon - perTicketAddon * list.Count;

                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i];
                    decimal addonShare = perTicketAddon + (i == list.Count - 1 ? remainderAddon : 0m);
                    decimal refundAmount = t.GiaVe + addonShare;

                    // Chống tạo trùng nếu bấm hủy nhiều lần hoặc đổi trạng thái qua lại
                    using (var chkDup = new SqlCommand(@"
                        SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe
                        WHERE MaVe = @Ve AND LoaiYeuCau = N'Hủy vé' AND DoSuCoChuyenBay = 1
                          AND TrangThai NOT IN (N'Bị từ chối', N'Khách đã hủy yêu cầu');", conn, tx))
                    {
                        chkDup.Parameters.AddWithValue("@Ve", t.MaVe);
                        if (Convert.ToInt32(await chkDup.ExecuteScalarAsync()) > 0)
                            continue;
                    }

                    int maYC;
                    using (var insYc = new SqlCommand(@"
                        INSERT INTO dbo.YeuCauHuyDoiVe
                        (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, DoSuCoChuyenBay, PhanTramHoan, SoTienGoc, PhiPhat, SoTienHoan, TrangThai, MaNVXuLy, GhiChu)
                        OUTPUT INSERTED.MaYeuCau
                        VALUES
                        (@Ve, N'Hủy vé', GETDATE(), @LyDo, 1, 100, @Tien, 0, @Tien, N'Chờ tiếp nhận', @NV, N'[HÃNG HỦY CHUYẾN] Tự động tạo yêu cầu hoàn 100%');", conn, tx))
                    {
                        insYc.Parameters.AddWithValue("@Ve", t.MaVe);
                        insYc.Parameters.AddWithValue("@LyDo", lyDoFull);
                        insYc.Parameters.AddWithValue("@Tien", refundAmount);
                        insYc.Parameters.AddWithValue("@NV", maNV);
                        maYC = Convert.ToInt32(await insYc.ExecuteScalarAsync());
                    }

                    // Nhả ghế & đồng bộ trạng thái vé/PNR bằng trigger có sẵn (trg_CapNhatGheTrong & trg_CapNhatTongTienPhieuDatCho)
                    using (var upVe = new SqlCommand("UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaVe = @Ve;", conn, tx))
                    {
                        upVe.Parameters.AddWithValue("@Ve", t.MaVe);
                        await upVe.ExecuteNonQueryAsync();
                    }

                    if (t.MaGhe.HasValue) releasedSeats.Add(t.MaGhe.Value);
                    createdList.Add((maYC, t.MaVe, t.MaDatCho, t.MaKH, refundAmount));
                }
            }

            tx.Commit();

            if (releasedSeats.Count > 0)
                await seatService.BroadcastSeatChangeAsync(ma, releasedSeats, false, "available", $"Giải phóng {releasedSeats.Count} ghế do hủy chuyến {ma}.");

            await audit.LogAsync("NV", maNV, tenNV, "CANCEL_FLIGHT", "ChuyenBay", ma,
                new { TrangThai = oldStatus }, new { TrangThai = "Đã hủy", lyDo = lyDoFull, SoYeuCauHoan = createdList.Count }, ip);

            foreach (var c in createdList)
            {
                await timeline.AddAsync("HUY_DOI_VE", c.MaYC.ToString(), "NV", maNV, tenNV,
                    $"Tự động tạo yêu cầu hoàn 100% do hãng hủy chuyến {ma}", "Chờ tiếp nhận",
                    $"Số tiền hoàn: {c.SoTienHoan:N0}đ (Phí hủy: 0đ).", true);

                await notif.GuiAsync("KH", c.MaKH, "HUY_CHUYEN_BAY",
                    $"Chuyến bay {ma} bị hủy — Hoàn tiền 100% (#YC{c.MaYC})",
                    $"Chuyến bay {ma} đã bị hủy. Hệ thống đã tự tạo yêu cầu hoàn 100% ({c.SoTienHoan:N0}đ, mã #{c.MaYC}) cho vé {c.MaVe}. Thời gian xử lý dự kiến trong vòng 24 giờ.",
                    "/Booking/MyBookings", c.MaYC.ToString(), "Khẩn", guiEmail: true);
            }

            return (true, createdList.Count > 0
                ? $"Đã hủy chuyến {ma} và tạo {createdList.Count} yêu cầu hoàn tiền 100%."
                : $"Đã hủy chuyến {ma} (không phát sinh yêu cầu hoàn tiền mới).", createdList.Count);
        }

        public static async Task<(bool Ok, string Message)> BatchApproveAirlineCancelAsync(
            string connStr, IAuditService audit, INotificationService notif, ITimelineService timeline,
            string maChuyenBay, string maNV, string tenNV, string ip)
        {
            string ma = (maChuyenBay ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(ma))
                return (false, "Thiếu mã chuyến bay để duyệt hàng loạt.");

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);

            var pending = new List<(int MaYC, string MaVe, string MaDatCho, string MaKH, decimal SoTienHoan, string? TaiKhoan)>();
            using (var q = new SqlCommand(@"
                SELECT yc.MaYeuCau, yc.MaVe, v.MaDatCho, p.MaKH, yc.SoTienHoan, yc.TaiKhoanNhanHoan
                FROM dbo.YeuCauHuyDoiVe yc WITH (UPDLOCK, HOLDLOCK)
                JOIN dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK) ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho p WITH (UPDLOCK, HOLDLOCK) ON v.MaDatCho = p.MaDatCho
                WHERE v.MaChuyenBay = @Ma
                  AND yc.DoSuCoChuyenBay = 1
                  AND yc.LoaiYeuCau = N'Hủy vé'
                  AND yc.TrangThai IN (N'Chờ tiếp nhận', N'Đang thẩm định', N'Chờ duyệt', N'Chờ chi hoàn');", conn, tx))
            {
                q.Parameters.AddWithValue("@Ma", ma);
                using var rd = await q.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    pending.Add((
                        rd.GetInt32(0),
                        rd.GetString(1),
                        rd.GetString(2),
                        rd.GetString(3),
                        rd.GetDecimal(4),
                        rd.IsDBNull(5) ? null : rd.GetString(5)));
                }
            }

            if (pending.Count == 0)
            {
                DatabaseHelper.SafeRollback(tx);
                return (false, $"Không có yêu cầu hoàn tiền nào đang chờ duyệt cho chuyến {ma}.");
            }

            foreach (var item in pending)
            {
                // Đảm bảo vé đã ở trạng thái Hủy (kích hoạt trigger đồng bộ PNR nếu cần)
                using (var upVe = new SqlCommand("UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaVe = @Ve AND TrangThai <> N'Đã hủy';", conn, tx))
                {
                    upVe.Parameters.AddWithValue("@Ve", item.MaVe);
                    await upVe.ExecuteNonQueryAsync();
                }

                // Duyệt gọn yêu cầu hoàn do hãng hủy chuyến -> Đã hoàn tất
                using (var upYc = new SqlCommand(@"
                    UPDATE dbo.YeuCauHuyDoiVe
                    SET TrangThai = N'Đã hoàn tất',
                        MaNVTiepNhan = ISNULL(MaNVTiepNhan, @NV),
                        NgayTiepNhan = ISNULL(NgayTiepNhan, GETDATE()),
                        MaNVDuyet = @NV, NgayDuyet = GETDATE(), NgayXuLy = GETDATE(),
                        GhiChu = ISNULL(GhiChu, N'') + N' | Duyệt & chi hoàn hàng loạt (Hãng hủy chuyến)'
                    WHERE MaYeuCau = @Id;", conn, tx))
                {
                    upYc.Parameters.AddWithValue("@NV", maNV);
                    upYc.Parameters.AddWithValue("@Id", item.MaYC);
                    await upYc.ExecuteNonQueryAsync();
                }

                // Ghi giao dịch hoàn tiền vào HoanTien (chống trùng)
                using var chkHt = new SqlCommand("SELECT COUNT(*) FROM dbo.HoanTien WHERE MaYeuCau = @Id;", conn, tx);
                chkHt.Parameters.AddWithValue("@Id", item.MaYC);
                if (Convert.ToInt32(await chkHt.ExecuteScalarAsync()) == 0)
                {
                    using var insHt = new SqlCommand(@"
                        INSERT INTO dbo.HoanTien
                        (MaYeuCau, MaDatCho, MaVe, SoTienHoan, TaiKhoanNhan, TrangThai, PhuongThucHoan, MaGiaoDichChi, MaNVChi, NgayTao, NgayChi, GhiChu)
                        VALUES
                        (@Id, @PNR, @Ve, @Tien, @TK, N'Đã chi', N'Hoàn tự động (Hãng hủy chuyến)', @MaGD, @NV, GETDATE(), GETDATE(), N'Duyệt hàng loạt do hãng hủy chuyến');", conn, tx);
                    insHt.Parameters.AddWithValue("@Id", item.MaYC);
                    insHt.Parameters.AddWithValue("@PNR", item.MaDatCho);
                    insHt.Parameters.AddWithValue("@Ve", item.MaVe);
                    insHt.Parameters.AddWithValue("@Tien", item.SoTienHoan);
                    insHt.Parameters.AddWithValue("@TK", (object?)item.TaiKhoan ?? DBNull.Value);
                    insHt.Parameters.AddWithValue("@MaGD", $"REF_{ma}_{item.MaYC}");
                    insHt.Parameters.AddWithValue("@NV", maNV);
                    await insHt.ExecuteNonQueryAsync();
                }
                else
                {
                    using var upHt = new SqlCommand(@"
                        UPDATE dbo.HoanTien
                        SET TrangThai = N'Đã chi', PhuongThucHoan = N'Hoàn tự động (Hãng hủy chuyến)',
                            MaGiaoDichChi = ISNULL(MaGiaoDichChi, @MaGD), MaNVChi = @NV, NgayChi = GETDATE()
                        WHERE MaYeuCau = @Id AND TrangThai <> N'Đã chi';", conn, tx);
                    upHt.Parameters.AddWithValue("@MaGD", $"REF_{ma}_{item.MaYC}");
                    upHt.Parameters.AddWithValue("@NV", maNV);
                    upHt.Parameters.AddWithValue("@Id", item.MaYC);
                    await upHt.ExecuteNonQueryAsync();
                }
            }

            tx.Commit();

            decimal tongTien = pending.Sum(x => x.SoTienHoan);
            await audit.LogAsync("NV", maNV, tenNV, "BATCH_APPROVE_AIRLINE_CANCEL", "ChuyenBay", ma,
                null, new { SoYeuCau = pending.Count, TongTienHoan = tongTien }, ip);

            foreach (var item in pending)
            {
                await timeline.AddAsync("HUY_DOI_VE", item.MaYC.ToString(), "NV", maNV, tenNV,
                    $"Duyệt & chi hoàn 100% hàng loạt cho chuyến hủy {ma}", "Đã hoàn tất",
                    $"Đã chi hoàn {item.SoTienHoan:N0}đ (Mã GD: REF_{ma}_{item.MaYC}).", true);

                await notif.GuiAsync("KH", item.MaKH, "HOAN_TIEN_THANH_CONG",
                    $"Đã hoàn tiền 100% vé {item.MaVe} (Chuyến {ma})",
                    $"Yêu cầu hoàn tiền #{item.MaYC} do hủy chuyến {ma} đã hoàn tất. Số tiền {item.SoTienHoan:N0}đ đã được chi hoàn.",
                    "/Booking/MyBookings", item.MaYC.ToString(), "Thông tin", guiEmail: true);
            }

            return (true, $"Đã duyệt và chi hoàn hàng loạt {pending.Count} yêu cầu của chuyến {ma} (tổng {tongTien:N0}đ).");
        }
    }
}
