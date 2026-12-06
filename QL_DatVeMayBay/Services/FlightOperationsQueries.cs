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

        public static (DataTable Rows, int Total) GetAdminFlightsPaged(
            DateTime? ngay, string? maTuyen, string? trangThai, int page, int pageSize)
        {
            const string whereSql = @"
                WHERE (@Ngay IS NULL OR CAST(cb.NgayGioBay AS date) = @Ngay)
                  AND (@Tuyen IS NULL OR cb.MaTuyenBay = @Tuyen)
                  AND (@TT IS NULL OR cb.TrangThai = @TT)";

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
                ORDER BY cb.NgayGioBay DESC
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

        public static async Task<(bool Ok, string Message)> UpdateFlightStatusAsync(
            string connStr, IAuditService audit, INotificationService notif,
            string maChuyenBay, string trangThaiMoi, string? lyDo,
            string maNV, string tenNV, string ip)
        {
            string ma = (maChuyenBay ?? "").Trim().ToUpperInvariant();
            if (!AllowedStatuses.Contains(trangThaiMoi))
                return (false, "Trạng thái chuyến bay không hợp lệ.");

            using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            string? oldStatus;
            using (var q = new SqlCommand("SELECT TrangThai FROM dbo.ChuyenBay WHERE MaChuyenBay = @Ma;", conn))
            {
                q.Parameters.AddWithValue("@Ma", ma);
                oldStatus = (await q.ExecuteScalarAsync())?.ToString();
                if (string.IsNullOrEmpty(oldStatus))
                    return (false, $"Không tìm thấy chuyến bay {ma}.");
            }

            using (var up = new SqlCommand(@"
                UPDATE dbo.ChuyenBay
                SET TrangThai = @TT,
                    LyDoHoanHuy = CASE WHEN @TT = N'Đã hủy' THEN COALESCE(NULLIF(@LyDo, N''), N'Hủy chuyến theo kế hoạch vận hành') ELSE LyDoHoanHuy END
                WHERE MaChuyenBay = @Ma;", conn))
            {
                up.Parameters.AddWithValue("@TT", trangThaiMoi);
                up.Parameters.AddWithValue("@LyDo", (object?)lyDo?.Trim() ?? DBNull.Value);
                up.Parameters.AddWithValue("@Ma", ma);
                await up.ExecuteNonQueryAsync();
            }

            await audit.LogAsync("NV", maNV, tenNV,
                trangThaiMoi == "Đã hủy" ? "CANCEL_FLIGHT" : "UPDATE_FLIGHT_STATUS",
                "ChuyenBay", ma, new { TrangThai = oldStatus }, new { TrangThai = trangThaiMoi, lyDo }, ip);

            if (trangThaiMoi != "Đã hủy")
                return (true, $"Đã đổi trạng thái chuyến {ma} sang '{trangThaiMoi}'.");

            // Khi hủy chuyến: đếm vé bị ảnh hưởng & gửi thông báo tới khách hàng qua NotificationService có sẵn
            var affectedCustomers = new List<string>();
            int affectedTickets = 0;
            using (var qAff = new SqlCommand(@"
                SELECT COUNT(*) FROM dbo.VeMayBay
                WHERE MaChuyenBay = @Ma AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');", conn))
            {
                qAff.Parameters.AddWithValue("@Ma", ma);
                affectedTickets = Convert.ToInt32(await qAff.ExecuteScalarAsync());
            }

            if (affectedTickets > 0)
            {
                using var qKh = new SqlCommand(@"
                    SELECT DISTINCT p.MaKH
                    FROM dbo.VeMayBay v
                    JOIN dbo.PhieuDatCho p ON v.MaDatCho = p.MaDatCho
                    WHERE v.MaChuyenBay = @Ma AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');", conn);
                qKh.Parameters.AddWithValue("@Ma", ma);
                using var rd = await qKh.ExecuteReaderAsync();
                while (await rd.ReadAsync()) affectedCustomers.Add(rd.GetString(0));
            }

            foreach (var maKH in affectedCustomers)
            {
                await notif.GuiAsync("KH", maKH, "HUY_CHUYEN_BAY",
                    $"Thông báo hủy chuyến bay {ma}",
                    $"Chuyến bay {ma} đã bị hủy{(string.IsNullOrWhiteSpace(lyDo) ? "" : $" ({lyDo.Trim()})")}. Quý khách vui lòng vào Chuyến bay của tôi để gửi yêu cầu hoàn/đổi vé hoặc liên hệ CSKH.",
                    "/Booking/MyBookings", ma, "Khẩn", guiEmail: true);
            }

            return (true, affectedTickets > 0
                ? $"Đã hủy chuyến {ma} và gửi thông báo tới {affectedCustomers.Count} khách hàng. Có {affectedTickets} vé bị ảnh hưởng, xử lý hoàn tiền ở mục Yêu cầu."
                : $"Đã hủy chuyến {ma} (không có vé bị ảnh hưởng).");
        }
    }
}
