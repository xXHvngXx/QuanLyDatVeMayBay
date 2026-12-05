using Microsoft.Data.SqlClient;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public record FlightValidationResult(bool Ok, string? Error);
    public record IncidentCreateResult(bool Ok, int MaSuCo, int AffectedCount, string Message);

    public interface IFlightOperationService
    {
        Task<FlightValidationResult> ValidateFlightScheduleAsync(string? excludeMaCB, string maTuyenBay, string maMayBay, DateTime gioDi, DateTime gioDen, decimal giaCoBan);
        Task<(bool Ok, string Message)> CreateFlightAsync(string maCB, string maTuyenBay, string maMayBay, DateTime gioDi, DateTime gioDen, decimal giaCoBan, string nhaGaDi, string nhaGaDen, string? quayCheckIn, string? congRaTau, string actorId, string actorName, string? ip,
            IReadOnlyList<(string Airport, int Minutes)>? stops = null);
        Task<(bool Ok, string Message)> EditFlightAsync(string maCB, string maTuyenBay, string maMayBay, DateTime gioDi,
            DateTime gioDen, decimal giaCoBan, IReadOnlyList<(string Airport, int Minutes)> stops, string actorId, string actorName, string? ip);
        Task<(bool Ok, string Message)> DeleteUnusedFlightAsync(string maCB, string actorId, string actorName, string? ip);
        Task<(bool Ok, string Message)> CloneFlightWeeklyAsync(string sourceMaCB, int soTuan, string actorId, string actorName, string? ip);
        Task<(bool Ok, string Message)> UpdateOperationalStatusAsync(string maCB, string trangThaiMoi, string? lyDo, string? congRaTau, string? quayCheckIn, string? bangChuyen, string actorId, string actorName, string? ip, decimal? giaMoi = null);
        Task<(bool Ok, string Message)> SaveStopsAsync(string maCB, IReadOnlyList<(string Airport, int Minutes)> stops, string actorId, string actorName, string? ip);
        Task<IncidentCreateResult> CreateFlightIncidentAsync(string maCB, string loaiSuCo, DateTime? gioBayMoi, string lyDo, string actorId, string actorName, string? ip);
        Task<(bool Ok, string Message)> GenerateSeatMapAsync(string maMayBay, int soHang, string cauHinh, int soHangThuongGia, int hangThoatHiem, string actorId, string actorName, string? ip);
        Task<(bool Ok, string Message)> CustomerChooseIncidentOptionAsync(int maAnhHuong, string phuongAn, string maKH, string tenKH, string? ip);
    }

    public class FlightOperationService : IFlightOperationService
    {
        private readonly string _connStr;
        private readonly IPricingService _pricing;
        private readonly INotificationService _notification;
        private readonly IAssignmentService _assignment;
        private readonly IAuditService _audit;
        private readonly IRefundService _refundService;

        public FlightOperationService(
            IConfiguration config,
            IPricingService pricing,
            INotificationService notification,
            IAssignmentService assignment,
            IAuditService audit,
            IRefundService refundService)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _pricing = pricing;
            _notification = notification;
            _assignment = assignment;
            _audit = audit;
            _refundService = refundService;
        }

        public async Task<FlightValidationResult> ValidateFlightScheduleAsync(
            string? excludeMaCB, string maTuyenBay, string maMayBay, DateTime gioDi, DateTime gioDen, decimal giaCoBan)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            return await ValidateScheduleAsync(conn, null, excludeMaCB, maTuyenBay, maMayBay, gioDi, gioDen, giaCoBan);
        }

        private async Task<FlightValidationResult> ValidateScheduleAsync(SqlConnection conn, SqlTransaction? tx,
            string? excludeMaCB, string maTuyenBay, string maMayBay, DateTime gioDi, DateTime gioDen, decimal giaCoBan)
        {
            if (gioDi <= DateTime.Now || gioDen <= gioDi)
                return new FlightValidationResult(false, "Giờ khởi hành phải ở tương lai và giờ hạ cánh phải sau giờ khởi hành.");

            int turnaroundMins = await _pricing.GetSystemConfigIntAsync("QuayDauTauPhut", 45);
            decimal minDom = await _pricing.GetSystemConfigDecimalAsync("GiaMinNoiDia", FlightPricingHelper.DomesticMinBaseFare);
            decimal minIntl = await _pricing.GetSystemConfigDecimalAsync("GiaMinQuocTe", FlightPricingHelper.InternationalMinBaseFare);
            decimal maxFare = await _pricing.GetSystemConfigDecimalAsync("GiaMaxCoBan", FlightPricingHelper.MaxBaseFare);

            // 1. Kiểm tra trạng thái tàu bay (không dùng tàu Bảo trì)
            string? mbStatus = null;
            using (var cmdMb = new SqlCommand("SELECT TrangThai FROM dbo.MayBay WHERE MaMayBay = @MB;", conn, tx))
            {
                cmdMb.Parameters.AddWithValue("@MB", maMayBay);
                mbStatus = (await cmdMb.ExecuteScalarAsync())?.ToString();
            }
            if (mbStatus == null) return new FlightValidationResult(false, $"Tàu bay {maMayBay} không tồn tại.");
            if (mbStatus == "Bảo trì") return new FlightValidationResult(false, $"Tàu bay {maMayBay} hiện đang trong trạng thái Bảo trì, không thể lập lịch bay!");

            // 2. Kiểm tra tuyến bay & khung giá nội địa / quốc tế
            string? sbDi = null;
            bool isIntl = false;
            using (var cmdTb = new SqlCommand(@"
                SELECT tb.MaSanBayDi, CASE WHEN sb1.QuocGia <> N'Việt Nam' OR sb2.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END
                FROM dbo.TuyenBay tb
                JOIN dbo.SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay
                JOIN dbo.SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
                WHERE tb.MaTuyenBay = @TB;", conn, tx))
            {
                cmdTb.Parameters.AddWithValue("@TB", maTuyenBay);
                using var rd = await cmdTb.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return new FlightValidationResult(false, $"Tuyến bay {maTuyenBay} không tồn tại.");
                sbDi = rd.GetString(0);
                isIntl = rd.GetInt32(1) == 1;
            }

            decimal minFare = isIntl ? minIntl : minDom;
            if (giaCoBan < minFare || giaCoBan > maxFare)
                return new FlightValidationResult(false, $"Giá vé cơ bản tuyến {(isIntl ? "quốc tế" : "nội địa")} phải trong khung {minFare:N0}đ – {maxFare:N0}đ.");

            // 3. Kiểm tra trùng lịch tàu bay & thời gian quay đầu tối thiểu (turnaroundMins)
            using (var cmdConflict = new SqlCommand(@"
                SELECT TOP 1 MaChuyenBay, NgayGioBay, NgayGioDenDK
                FROM dbo.ChuyenBay
                WHERE MaMayBay = @MB
                  AND TrangThai <> N'Đã hủy'
                  AND (@Excl IS NULL OR MaChuyenBay <> @Excl)
                  AND DATEADD(MINUTE, -@Turn, NgayGioBay) < @GioDen
                  AND DATEADD(MINUTE, @Turn, NgayGioDenDK) > @GioDi;", conn, tx))
            {
                cmdConflict.Parameters.AddWithValue("@MB", maMayBay);
                cmdConflict.Parameters.AddWithValue("@Excl", (object?)excludeMaCB ?? DBNull.Value);
                cmdConflict.Parameters.AddWithValue("@Turn", turnaroundMins);
                cmdConflict.Parameters.AddWithValue("@GioDi", gioDi);
                cmdConflict.Parameters.AddWithValue("@GioDen", gioDen);
                using var rd = await cmdConflict.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    return new FlightValidationResult(false,
                        $"Xung đột lịch tàu bay {maMayBay}: trùng khung giờ hoặc không đủ {turnaroundMins} phút quay đầu với chuyến {rd.GetString(0)} ({rd.GetDateTime(1):HH:mm dd/MM} – {rd.GetDateTime(2):HH:mm dd/MM}).");
                }
            }

            // 4. Kiểm tra vị trí sân bay của tàu bay (chuyến liền trước trong cùng 12h phải hạ cánh tại sân bay đi)
            using (var cmdPrev = new SqlCommand(@"
                SELECT TOP 1 cb.MaChuyenBay, tb.MaSanBayDen, cb.NgayGioDenDK
                FROM dbo.ChuyenBay cb
                JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                WHERE cb.MaMayBay = @MB
                  AND cb.TrangThai <> N'Đã hủy'
                  AND (@Excl IS NULL OR cb.MaChuyenBay <> @Excl)
                  AND cb.NgayGioDenDK <= @GioDi
                  AND cb.NgayGioDenDK >= DATEADD(HOUR, -12, @GioDi)
                ORDER BY cb.NgayGioDenDK DESC;", conn, tx))
            {
                cmdPrev.Parameters.AddWithValue("@MB", maMayBay);
                cmdPrev.Parameters.AddWithValue("@Excl", (object?)excludeMaCB ?? DBNull.Value);
                cmdPrev.Parameters.AddWithValue("@GioDi", gioDi);
                using var rd = await cmdPrev.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    string prevDest = rd.GetString(1);
                    if (!string.Equals(prevDest, sbDi, StringComparison.OrdinalIgnoreCase))
                    {
                        return new FlightValidationResult(false,
                            $"Xung đột vị trí tàu bay {maMayBay}: chuyến liền trước {rd.GetString(0)} hạ cánh tại {prevDest} lúc {rd.GetDateTime(2):HH:mm dd/MM}, không khớp sân bay khởi hành {sbDi}!");
                    }
                }
            }

            return new FlightValidationResult(true, null);
        }

        public async Task<(bool Ok, string Message)> CreateFlightAsync(
            string maCB, string maTuyenBay, string maMayBay, DateTime gioDi, DateTime gioDen, decimal giaCoBan,
            string nhaGaDi, string nhaGaDen, string? quayCheckIn, string? congRaTau, string actorId, string actorName, string? ip, IReadOnlyList<(string Airport, int Minutes)>? stops = null)
        {
            string code = maCB.Trim().ToUpperInvariant();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);
            try
            {
                var check = await ValidateScheduleAsync(conn, tx, null, maTuyenBay, maMayBay, gioDi, gioDen, giaCoBan);
                if (!check.Ok) return (false, check.Error!);
                int tongGhe = await ActiveSeatCountAsync(conn, tx, maMayBay);
                if (tongGhe == 0) return (false, "Tàu bay chưa có sơ đồ ghế hoạt động.");
                int thoiGian = (int)(gioDen - gioDi).TotalMinutes;

                using var cmd = new SqlCommand(@"
                    INSERT INTO dbo.ChuyenBay
                    (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai, NhaGaDi, NhaGaDen, QuayCheckIn, CongRaTau)
                    VALUES
                    (@Ma, @TB, @MB, @Di, @Den, @TG, @Gia, @Ghe, N'Đang mở bán', @GaDi, @GaDen, @Quay, @Cong);", conn, tx);
                cmd.Parameters.AddWithValue("@Ma", code);
                cmd.Parameters.AddWithValue("@TB", maTuyenBay);
                cmd.Parameters.AddWithValue("@MB", maMayBay);
                cmd.Parameters.AddWithValue("@Di", gioDi);
                cmd.Parameters.AddWithValue("@Den", gioDen);
                cmd.Parameters.AddWithValue("@TG", thoiGian);
                cmd.Parameters.AddWithValue("@Gia", giaCoBan);
                cmd.Parameters.AddWithValue("@Ghe", tongGhe);
                cmd.Parameters.AddWithValue("@GaDi", string.IsNullOrWhiteSpace(nhaGaDi) ? "T1" : nhaGaDi.Trim());
                cmd.Parameters.AddWithValue("@GaDen", string.IsNullOrWhiteSpace(nhaGaDen) ? "T1" : nhaGaDen.Trim());
                cmd.Parameters.AddWithValue("@Quay", string.IsNullOrWhiteSpace(quayCheckIn) ? "C01–C06" : quayCheckIn.Trim());
                cmd.Parameters.AddWithValue("@Cong", string.IsNullOrWhiteSpace(congRaTau) ? "G12" : congRaTau.Trim());
                await cmd.ExecuteNonQueryAsync();
                var stopError = await ReplaceStopsAsync(conn, tx, code, stops ?? []);
                if (stopError != null) return (false, stopError);
                tx.Commit();

                await _audit.LogAsync("NV", actorId, actorName, "CREATE_FLIGHT", "ChuyenBay", code, null,
                    new { maTuyenBay, maMayBay, gioDi, gioDen, giaCoBan, nhaGaDi, congRaTau }, ip);
                return (true, $"Đã tạo chuyến bay {code} ({maTuyenBay}) thành công!");
            }
            catch (SqlException ex)
            {
                return (false, "Không thể tạo chuyến bay: " + ex.Message);
            }
        }

        public async Task<(bool Ok, string Message)> SaveStopsAsync(string maCB,
            IReadOnlyList<(string Airport, int Minutes)> stops, string actorId, string actorName, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);
            var error = await ReplaceStopsAsync(conn, tx, maCB, stops);
            if (error != null) return (false, error);
            tx.Commit();
            await _audit.LogAsync("NV", actorId, actorName, "SAVE_FLIGHT_STOPS", "ChuyenBay", maCB,
                null, stops.Select(s => new { s.Airport, s.Minutes }), ip);
            return (true, $"Đã lưu điểm dừng của chuyến {maCB}.");
        }

        private static async Task<string?> ReplaceStopsAsync(SqlConnection conn, SqlTransaction tx, string maCB,
            IReadOnlyList<(string Airport, int Minutes)> stops)
        {
            if (stops.Any(s => s.Minutes is < 45 or > 120 || s.Airport.Length != 3)
                || stops.Select(s => s.Airport).Distinct(StringComparer.OrdinalIgnoreCase).Count() != stops.Count)
                return "Mỗi điểm dừng phải dùng mã IATA khác nhau và dừng 45–120 phút.";

            string departure, arrival;
            int duration;
            using (var q = new SqlCommand("""
                SELECT t.MaSanBayDi, t.MaSanBayDen, DATEDIFF(MINUTE,c.NgayGioBay,c.NgayGioDenDK)
                FROM dbo.ChuyenBay c WITH (UPDLOCK,HOLDLOCK) JOIN dbo.TuyenBay t ON t.MaTuyenBay=c.MaTuyenBay
                WHERE c.MaChuyenBay=@Ma AND c.NgayGioBay>GETDATE() AND c.TrangThai=N'Đang mở bán'
                  AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay v WHERE v.MaChuyenBay=c.MaChuyenBay);
                """, conn, tx))
            {
                q.Parameters.AddWithValue("@Ma", maCB);
                using var r = await q.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return "Chỉ chỉnh điểm dừng cho chuyến đang mở bán và chưa phát sinh vé.";
                departure = r.GetString(0);
                arrival = r.GetString(1);
                duration = r.GetInt32(2);
            }
            if (stops.Any(s => s.Airport == departure || s.Airport == arrival) || stops.Sum(s => s.Minutes) >= duration)
                return "Điểm dừng phải khác hai đầu tuyến và tổng thời gian dừng phải nhỏ hơn thời lượng chuyến bay.";

            using (var clear = new SqlCommand("DELETE FROM dbo.ChiTietChuyenBay WHERE MaChuyenBay = @Ma;", conn, tx))
            {
                clear.Parameters.AddWithValue("@Ma", maCB);
                await clear.ExecuteNonQueryAsync();
            }
            for (int index = 0; index < stops.Count; index++)
            {
                using var add = new SqlCommand("""
                    INSERT INTO dbo.ChiTietChuyenBay (MaChuyenBay, MaSanBayTG, ThoiGianDung, ThuTuDung)
                    SELECT @Ma, MaSanBay, @Phut, @ThuTu FROM dbo.SanBay
                    WHERE MaSanBay = @SanBay AND TrangThai = 1;
                    """, conn, tx);
                add.Parameters.AddWithValue("@Ma", maCB);
                add.Parameters.AddWithValue("@SanBay", stops[index].Airport);
                add.Parameters.AddWithValue("@Phut", stops[index].Minutes);
                add.Parameters.AddWithValue("@ThuTu", index + 1);
                if (await add.ExecuteNonQueryAsync() != 1)
                    return $"Không tìm thấy sân bay hoạt động {stops[index].Airport}.";
            }

            return null;
        }

        private static async Task<int> ActiveSeatCountAsync(SqlConnection conn, SqlTransaction tx, string aircraft)
        {
            using var count = new SqlCommand("SELECT COUNT(*) FROM dbo.GheNgoi WHERE MaMayBay=@MB AND TrangThai=1;", conn, tx);
            count.Parameters.AddWithValue("@MB", aircraft);
            return (int)(await count.ExecuteScalarAsync())!;
        }

        public async Task<(bool Ok, string Message)> EditFlightAsync(string maCB, string maTuyenBay, string maMayBay,
            DateTime gioDi, DateTime gioDen, decimal giaCoBan, IReadOnlyList<(string Airport, int Minutes)> stops,
            string actorId, string actorName, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(System.Data.IsolationLevel.Serializable);
            try
            {
                var check = await ValidateScheduleAsync(conn, tx, maCB, maTuyenBay, maMayBay, gioDi, gioDen, giaCoBan);
                if (!check.Ok) return (false, check.Error!);
                int totalSeats = await ActiveSeatCountAsync(conn, tx, maMayBay);
                if (totalSeats == 0) return (false, "Tàu bay chưa có ghế hoạt động.");
                using var update = new SqlCommand("""
                    UPDATE c SET MaTuyenBay=@Tuyen,MaMayBay=@MB,NgayGioBay=@Di,NgayGioDenDK=@Den,
                        GiaVeCoBan=@Gia,ThoiGianBay=DATEDIFF(MINUTE,@Di,@Den),SoGheTrong=@SoGhe
                    FROM dbo.ChuyenBay c WITH (UPDLOCK,HOLDLOCK)
                    WHERE c.MaChuyenBay=@Ma AND c.TrangThai=N'Đang mở bán' AND c.NgayGioBay>GETDATE()
                      AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay v WHERE v.MaChuyenBay=c.MaChuyenBay)
                      AND NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaChuyenBayMoi=c.MaChuyenBay);
                    """, conn, tx);
                update.Parameters.AddWithValue("@Ma", maCB);
                update.Parameters.AddWithValue("@Tuyen", maTuyenBay);
                update.Parameters.AddWithValue("@MB", maMayBay);
                update.Parameters.AddWithValue("@Di", gioDi);
                update.Parameters.AddWithValue("@Den", gioDen);
                update.Parameters.AddWithValue("@Gia", giaCoBan);
                update.Parameters.AddWithValue("@SoGhe", totalSeats);
                if (await update.ExecuteNonQueryAsync() != 1)
                    return (false, "Lịch đã có vé hoặc yêu cầu đổi chuyến. Hãy dùng quy trình xử lý sự cố.");
                var error = await ReplaceStopsAsync(conn, tx, maCB, stops);
                if (error != null) return (false, error);
                tx.Commit();
            }
            catch (SqlException ex)
            {
                return (false, "Không thể cập nhật lịch bay: " + ex.Message);
            }
            await _audit.LogAsync("NV", actorId, actorName, "EDIT_FLIGHT", "ChuyenBay", maCB, null,
                new { maTuyenBay, maMayBay, gioDi, gioDen, giaCoBan, stops }, ip);
            return (true, $"Đã cập nhật lịch {maCB}.");
        }

        public async Task<(bool Ok, string Message)> DeleteUnusedFlightAsync(string maCB, string actorId, string actorName, string? ip)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                using var delete = new SqlCommand("""
                    DELETE FROM dbo.ChuyenBay WHERE MaChuyenBay=@Ma AND NgayGioBay>GETDATE() AND TrangThai=N'Đang mở bán'
                      AND NOT EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaChuyenBay=@Ma);
                    """, conn);
                delete.Parameters.AddWithValue("@Ma", maCB);
                if (await delete.ExecuteNonQueryAsync() != 1)
                    return (false, "Chỉ xóa được lịch tương lai đang mở bán và chưa phát sinh vé.");
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                return (false, "Lịch đã được tham chiếu trong hồ sơ nghiệp vụ. Hãy dùng quy trình xử lý sự cố.");
            }
            await _audit.LogAsync("NV", actorId, actorName, "DELETE_UNUSED_FLIGHT", "ChuyenBay", maCB, null, null, ip);
            return (true, $"Đã xóa lịch {maCB}.");
        }

        public async Task<(bool Ok, string Message)> CloneFlightWeeklyAsync(string sourceMaCB, int soTuan, string actorId, string actorName, string? ip)
        {
            soTuan = Math.Clamp(soTuan, 1, 8);
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            string? maTB = null, maMB = null, gaDi = "T1", gaDen = "T1", quay = null, cong = null;
            DateTime gioDi = DateTime.Now, gioDen = DateTime.Now;
            decimal gia = 0;

            using (var q = new SqlCommand("SELECT MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, GiaVeCoBan, NhaGaDi, NhaGaDen, QuayCheckIn, CongRaTau FROM dbo.ChuyenBay WHERE MaChuyenBay = @Ma;", conn))
            {
                q.Parameters.AddWithValue("@Ma", sourceMaCB);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy chuyến bay gốc.");
                maTB = rd.GetString(0); maMB = rd.GetString(1);
                gioDi = rd.GetDateTime(2); gioDen = rd.GetDateTime(3); gia = rd.GetDecimal(4);
                gaDi = rd.IsDBNull(5) ? "T1" : rd.GetString(5);
                gaDen = rd.IsDBNull(6) ? "T1" : rd.GetString(6);
                quay = rd.IsDBNull(7) ? null : rd.GetString(7);
                cong = rd.IsDBNull(8) ? null : rd.GetString(8);
            }

            string prefix = sourceMaCB.Split('-')[0];
            int created = 0, skipped = 0;
            for (int w = 1; w <= soTuan; w++)
            {
                DateTime nextDi = gioDi.AddDays(7 * w);
                DateTime nextDen = gioDen.AddDays(7 * w);
                string newCode = $"{prefix}-{nextDi:yyMMdd}";
                var res = await CreateFlightAsync(newCode, maTB!, maMB!, nextDi, nextDen, gia, gaDi, gaDen, quay, cong, actorId, actorName, ip);
                if (res.Ok) created++; else skipped++;
            }

            return (created > 0, $"Nhân bản lịch từ {sourceMaCB}: thành công {created} chuyến, bỏ qua {skipped} chuyến (trùng mã/xung đột lịch).");
        }

        public async Task<(bool Ok, string Message)> UpdateOperationalStatusAsync(
            string maCB, string trangThaiMoi, string? lyDo, string? congRaTau, string? quayCheckIn, string? bangChuyen,
            string actorId, string actorName, string? ip, decimal? giaMoi = null)
        {
            if (trangThaiMoi is not ("Đang mở bán" or "Mở check-in" or "Đóng check-in" or "Đang lên tàu"
                or "Đã đóng cửa" or "Đã cất cánh" or "Đã hạ cánh" or "Đã hủy" or "Hoãn chuyến"
                or "Hết vé" or "Đổi giờ"))
                return (false, "Trạng thái chuyến bay không hợp lệ.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            if (giaMoi.HasValue)
            {
                using var route = new SqlCommand("""
                    SELECT CASE WHEN d.QuocGia <> N'Việt Nam' OR a.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END
                    FROM dbo.ChuyenBay c JOIN dbo.TuyenBay t ON t.MaTuyenBay = c.MaTuyenBay
                    JOIN dbo.SanBay d ON d.MaSanBay = t.MaSanBayDi
                    JOIN dbo.SanBay a ON a.MaSanBay = t.MaSanBayDen
                    WHERE c.MaChuyenBay = @Ma;
                    """, conn);
                route.Parameters.AddWithValue("@Ma", maCB);
                bool international = Convert.ToInt32(await route.ExecuteScalarAsync()) == 1;
                decimal min = international ? FlightPricingHelper.InternationalMinBaseFare : FlightPricingHelper.DomesticMinBaseFare;
                if (giaMoi < min || giaMoi > FlightPricingHelper.MaxBaseFare)
                    return (false, $"Giá cơ bản phải từ {min:N0}đ đến {FlightPricingHelper.MaxBaseFare:N0}đ.");
            }

            string? oldStatus = null;
            using (var q = new SqlCommand("SELECT TrangThai FROM dbo.ChuyenBay WHERE MaChuyenBay = @Ma;", conn))
            {
                q.Parameters.AddWithValue("@Ma", maCB);
                oldStatus = (await q.ExecuteScalarAsync())?.ToString();
            }
            if (oldStatus == null) return (false, "Không tìm thấy chuyến bay.");
            if (trangThaiMoi is "Đã hủy" or "Đổi giờ" or "Hoãn chuyến")
            {
                using var affected = new SqlCommand("""
                    SELECT COUNT(*) FROM dbo.VeMayBay WHERE MaChuyenBay=@Ma
                        AND TrangThai IN (N'Đã đặt chỗ',N'Đã xuất vé',N'Đã Check-in');
                    """, conn);
                affected.Parameters.AddWithValue("@Ma", maCB);
                if (Convert.ToInt32(await affected.ExecuteScalarAsync()) > 0)
                    return (false, "Chuyến đã phát sinh vé. Vào mục Sự cố chuyến bay để đổi giờ, hoãn hoặc hủy.");
            }

            using (var up = new SqlCommand(@"
                UPDATE dbo.ChuyenBay
                SET TrangThai = @TT,
                    GiaVeCoBan = COALESCE(@GiaMoi, GiaVeCoBan),
                    CongRaTau = COALESCE(NULLIF(@Cong, N''), CongRaTau),
                    QuayCheckIn = COALESCE(NULLIF(@Quay, N''), QuayCheckIn),
                    BangChuyenHanhLy = COALESCE(NULLIF(@BC, N''), BangChuyenHanhLy),
                    GioCatCanhThucTe = CASE WHEN @TT = N'Đã cất cánh' AND GioCatCanhThucTe IS NULL THEN GETDATE() ELSE GioCatCanhThucTe END,
                    GioHaCanhThucTe = CASE WHEN @TT = N'Đã hạ cánh' AND GioHaCanhThucTe IS NULL THEN GETDATE() ELSE GioHaCanhThucTe END
                WHERE MaChuyenBay = @Ma;", conn))
            {
                up.Parameters.AddWithValue("@TT", trangThaiMoi);
                up.Parameters.Add("@GiaMoi", SqlDbType.Money).Value = (object?)giaMoi ?? DBNull.Value;
                up.Parameters.AddWithValue("@Cong", (object?)congRaTau ?? DBNull.Value);
                up.Parameters.AddWithValue("@Quay", (object?)quayCheckIn ?? DBNull.Value);
                up.Parameters.AddWithValue("@BC", (object?)bangChuyen ?? DBNull.Value);
                up.Parameters.AddWithValue("@Ma", maCB);
                await up.ExecuteNonQueryAsync();
            }

            using (var insHist = new SqlCommand(@"
                INSERT INTO dbo.LichSuTrangThaiChuyenBay (MaChuyenBay, TrangThaiCu, TrangThaiMoi, MaNVThucHien, LyDo, NgayCapNhat)
                VALUES (@Ma, @Cu, @Moi, @NV, @LyDo, GETDATE());", conn))
            {
                insHist.Parameters.AddWithValue("@Ma", maCB);
                insHist.Parameters.AddWithValue("@Cu", oldStatus);
                insHist.Parameters.AddWithValue("@Moi", trangThaiMoi);
                insHist.Parameters.AddWithValue("@NV", actorId);
                insHist.Parameters.AddWithValue("@LyDo", string.IsNullOrWhiteSpace(lyDo) ? $"Cập nhật vận hành bởi {actorName}" : lyDo.Trim());
                await insHist.ExecuteNonQueryAsync();
            }

            // Nếu chuyển sang Đã hạ cánh -> tự động tích điểm SkyMiles cho khách có vé hợp lệ!
            if (trangThaiMoi == "Đã hạ cánh")
            {
                await AwardSkyMilesForLandedFlightInternalAsync(conn, maCB);
            }

            // Thông báo cho hành khách khi Đang lên tàu hoặc đổi cổng
            if (trangThaiMoi is "Đang lên tàu" or "Mở check-in")
            {
                var paxKhs = new List<string>();
                using (var qPax = new SqlCommand(@"
                    SELECT DISTINCT pdc.MaKH
                    FROM dbo.VeMayBay v JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                    WHERE v.MaChuyenBay = @Ma AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in');", conn))
                {
                    qPax.Parameters.AddWithValue("@Ma", maCB);
                    using var rd = await qPax.ExecuteReaderAsync();
                    while (await rd.ReadAsync()) paxKhs.Add(rd.GetString(0));
                }
                foreach (var kh in paxKhs)
                {
                    await _notification.GuiAsync("KH", kh, "CAP_NHAT_CHUYEN_BAY",
                        $"Chuyến bay {maCB}: {trangThaiMoi}",
                        $"Chuyến bay {maCB} vừa chuyển trạng thái '{trangThaiMoi}'. Cổng ra tàu: {congRaTau ?? "xem bảng điện tử"}, Quầy: {quayCheckIn ?? "xem sân bay"}.",
                        $"/TrangThaiChuyenBay?maChuyenBay={maCB}", maCB, trangThaiMoi == "Đang lên tàu" ? "Cảnh báo" : "Thông tin");
                }
            }

            await _audit.LogAsync("NV", actorId, actorName, "UPDATE_FLIGHT_OPS_STATUS", "ChuyenBay", maCB,
                new { TrangThai = oldStatus }, new { TrangThai = trangThaiMoi, congRaTau, quayCheckIn, lyDo }, ip);

            return (true, $"Đã chuyển chuyến {maCB} sang trạng thái '{trangThaiMoi}'!");
        }

        public async Task<IncidentCreateResult> CreateFlightIncidentAsync(
            string maCB, string loaiSuCo, DateTime? gioBayMoi, string lyDo, string actorId, string actorName, string? ip)
        {
            if (string.IsNullOrWhiteSpace(lyDo))
                return new IncidentCreateResult(false, 0, 0, "Bắt buộc nhập lý do hoãn / hủy / đổi giờ chuyến bay.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            DateTime gioBayCu;
            int thoiGianBay = 90;
            string oldStatus = "";
            using (var q = new SqlCommand("SELECT NgayGioBay, ISNULL(ThoiGianBay, 90), TrangThai FROM dbo.ChuyenBay WHERE MaChuyenBay = @Ma;", conn))
            {
                q.Parameters.AddWithValue("@Ma", maCB);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return new IncidentCreateResult(false, 0, 0, $"Không tìm thấy chuyến bay {maCB}.");
                gioBayCu = rd.GetDateTime(0);
                thoiGianBay = rd.GetInt32(1);
                oldStatus = rd.GetString(2);
            }

            if (loaiSuCo != "Đã hủy" && !gioBayMoi.HasValue)
                return new IncidentCreateResult(false, 0, 0, "Vui lòng nhập giờ khởi hành mới khi Hoãn chuyến hoặc Đổi giờ.");

            int soPhutTre = gioBayMoi.HasValue ? Math.Max(0, (int)(gioBayMoi.Value - gioBayCu).TotalMinutes) : 0;

            int maSuCo;
            using (var insSC = new SqlCommand(@"
                INSERT INTO dbo.SuCoChuyenBay (MaChuyenBay, LoaiSuCo, GioBayCu, GioBayMoi, SoPhutTre, LyDo, MaNVTao, NgayTao, TrangThai)
                OUTPUT INSERTED.MaSuCo
                VALUES (@Ma, @Loai, @Cu, @Moi, @Tre, @LyDo, @NV, GETDATE(), N'Đã thông báo');", conn))
            {
                insSC.Parameters.AddWithValue("@Ma", maCB);
                insSC.Parameters.AddWithValue("@Loai", loaiSuCo);
                insSC.Parameters.AddWithValue("@Cu", gioBayCu);
                insSC.Parameters.AddWithValue("@Moi", gioBayMoi.HasValue ? gioBayMoi.Value : DBNull.Value);
                insSC.Parameters.AddWithValue("@Tre", soPhutTre);
                insSC.Parameters.AddWithValue("@LyDo", lyDo.Trim());
                insSC.Parameters.AddWithValue("@NV", actorId);
                maSuCo = Convert.ToInt32(await insSC.ExecuteScalarAsync());
            }

            // Cập nhật ChuyenBay & ghi lịch sử trạng thái
            using (var upCB = new SqlCommand(@"
                UPDATE dbo.ChuyenBay
                SET TrangThai = @Loai,
                    NgayGioBay = CASE WHEN @Moi IS NOT NULL THEN @Moi ELSE NgayGioBay END,
                    NgayGioDenDK = CASE WHEN @Moi IS NOT NULL THEN DATEADD(MINUTE, @TG, @Moi) ELSE NgayGioDenDK END,
                    SoPhutTre = @Tre,
                    LyDoHoanHuy = @LyDo,
                    ThongBaoCongKhai = N'[' + @Loai + N'] ' + @LyDo
                WHERE MaChuyenBay = @Ma;", conn))
            {
                upCB.Parameters.AddWithValue("@Loai", loaiSuCo);
                upCB.Parameters.AddWithValue("@Moi", gioBayMoi.HasValue ? gioBayMoi.Value : DBNull.Value);
                upCB.Parameters.AddWithValue("@TG", thoiGianBay);
                upCB.Parameters.AddWithValue("@Tre", soPhutTre);
                upCB.Parameters.AddWithValue("@LyDo", lyDo.Trim());
                upCB.Parameters.AddWithValue("@Ma", maCB);
                await upCB.ExecuteNonQueryAsync();
            }

            using (var insHist = new SqlCommand(@"
                INSERT INTO dbo.LichSuTrangThaiChuyenBay (MaChuyenBay, TrangThaiCu, TrangThaiMoi, MaNVThucHien, LyDo)
                VALUES (@Ma, @Cu, @Moi, @NV, @LyDo);", conn))
            {
                insHist.Parameters.AddWithValue("@Ma", maCB);
                insHist.Parameters.AddWithValue("@Cu", oldStatus);
                insHist.Parameters.AddWithValue("@Moi", loaiSuCo);
                insHist.Parameters.AddWithValue("@NV", actorId);
                insHist.Parameters.AddWithValue("@LyDo", lyDo.Trim());
                await insHist.ExecuteNonQueryAsync();
            }

            // Liệt kê tất cả khách bị ảnh hưởng
            var affected = new List<(string MaVe, string MaDatCho, string MaKH, string TenHK, string MaHangGhe, string HangTV)>();
            using (var qPax = new SqlCommand(@"
                SELECT v.MaVe, v.MaDatCho, pdc.MaKH, v.TenHanhKhach, v.MaHangGhe, ISNULL(kh.HangThanhVien, N'Thường')
                FROM dbo.VeMayBay v
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                WHERE v.MaChuyenBay = @Ma AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');", conn))
            {
                qPax.Parameters.AddWithValue("@Ma", maCB);
                using var rd = await qPax.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                    affected.Add((rd.GetString(0), rd.GetString(1), rd.GetString(2), rd.GetString(3), rd.GetString(4), rd.GetString(5)));
            }

            int vipCount = 0;
            foreach (var p in affected)
            {
                int maAH;
                using (var insAH = new SqlCommand(@"
                    INSERT INTO dbo.KhachBiAnhHuong (MaSuCo, MaVe, MaDatCho, MaKH, PhuongAnChon, TrangThai)
                    OUTPUT INSERTED.MaAnhHuong
                    VALUES (@SC, @Ve, @PNR, @KH, N'Chờ khách chọn', N'Đã thông báo');", conn))
                {
                    insAH.Parameters.AddWithValue("@SC", maSuCo);
                    insAH.Parameters.AddWithValue("@Ve", p.MaVe);
                    insAH.Parameters.AddWithValue("@PNR", p.MaDatCho);
                    insAH.Parameters.AddWithValue("@KH", p.MaKH);
                    maAH = Convert.ToInt32(await insAH.ExecuteScalarAsync());
                }

                string newTimeText = gioBayMoi.HasValue ? $" Giờ bay mới: {gioBayMoi.Value:HH:mm dd/MM/yyyy} (trễ {soPhutTre} phút)." : "";
                await _notification.GuiAsync("KH", p.MaKH, "SU_CO_CHUYEN_BAY",
                    $"[KHẨN] Chuyến bay {maCB} {loaiSuCo}",
                    $"Chuyến bay {maCB} (Vé {p.MaVe}) bị {loaiSuCo}. Lý do: {lyDo.Trim()}.{newTimeText} Quý khách được chọn miễn phí: Giữ giờ mới / Đổi chuyến miễn phí / Hoàn 100% không phí.",
                    $"/SuCo/ChonPhuongAn/{maAH}",
                    maSuCo.ToString(),
                    "Khẩn",
                    guiEmail: true);

                // Phân công CSKH chăm sóc riêng cho khách VIP (BUS/FIR/Vàng/Bạch kim) hoặc tạo ít nhất 1 phân công chung
                if (p.MaHangGhe is "BUS" or "FIR" || p.HangTV is "Vàng" or "Bạch kim")
                {
                    vipCount++;
                    var assignVip = await _assignment.PhanCongTuDongAsync(
                        "SU_CO_CHUYEN_BAY", $"{maSuCo}_{p.MaVe}", targetRoleId: 4,
                        $"Hỗ trợ khách VIP bị ảnh hưởng sự cố #{maSuCo} ({maCB})",
                        $"Gọi hỗ trợ khách {p.TenHK} (Hạng {p.MaHangGhe} / TV {p.HangTV}) vé {p.MaVe} do chuyến {maCB} {loaiSuCo}.",
                        $"/Admin/SuCo?maSuCo={maSuCo}", 120, actorId);
                    if (!string.IsNullOrEmpty(assignVip.MaNVDuocGiao))
                    {
                        using var upNV = new SqlCommand("UPDATE dbo.KhachBiAnhHuong SET MaNVHoTro = @NV WHERE MaAnhHuong = @Id;", conn);
                        upNV.Parameters.AddWithValue("@NV", assignVip.MaNVDuocGiao);
                        upNV.Parameters.AddWithValue("@Id", maAH);
                        await upNV.ExecuteNonQueryAsync();
                    }
                }
            }

            // Luôn tạo phân công tổng cho CSKH phụ trách sự cố chuyến bay + thông báo cả nhóm CSKH
            await _assignment.PhanCongTuDongAsync(
                "SU_CO_CHUYEN_BAY", maSuCo.ToString(), targetRoleId: 4,
                $"Xử lý sự cố chuyến bay #{maSuCo}: {maCB} ({loaiSuCo})",
                $"Chuyến {maCB} {loaiSuCo} ảnh hưởng {affected.Count} vé ({vipCount} khách ưu tiên). Lý do: {lyDo.Trim()}.",
                $"/Admin/SuCo?maSuCo={maSuCo}", 120, actorId);

            await _notification.GuiChoVaiTroAsync(4, "SU_CO_CHUYEN_BAY",
                $"Thông báo nhóm CSKH: Chuyến {maCB} {loaiSuCo}",
                $"Có {affected.Count} vé bị ảnh hưởng. CSKH vui lòng theo dõi và hỗ trợ đổi/hoàn miễn phí.",
                $"/Admin/SuCo?maSuCo={maSuCo}", maSuCo.ToString(), "Khẩn");

            await _audit.LogAsync("NV", actorId, actorName, "CREATE_FLIGHT_INCIDENT", "SuCoChuyenBay", maSuCo.ToString(),
                new { TrangThai = oldStatus, GioBay = gioBayCu },
                new { loaiSuCo, gioBayMoi, lyDo, AffectedCount = affected.Count }, ip);

            return new IncidentCreateResult(true, maSuCo, affected.Count,
                $"Đã tạo Sự cố #{maSuCo} ({loaiSuCo}) cho chuyến {maCB}: đã gửi thông báo cho {affected.Count} vé bị ảnh hưởng và phân công CSKH xử lý!");
        }

        public async Task<(bool Ok, string Message)> CustomerChooseIncidentOptionAsync(int maAnhHuong, string phuongAn, string maKH, string tenKH, string? ip)
        {
            if (phuongAn is not ("Giữ nguyên giờ mới" or "Đổi chuyến miễn phí" or "Hoàn 100% không phí"))
                return (false, "Phương án lựa chọn không hợp lệ.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            string? maVe = null, ownerKH = null, maCB = null, loaiSuCo = null;
            int maSuCo = 0;
            using (var q = new SqlCommand(@"
                SELECT k.MaSuCo, k.MaVe, k.MaKH, s.MaChuyenBay, s.LoaiSuCo
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.SuCoChuyenBay s ON k.MaSuCo = s.MaSuCo
                WHERE k.MaAnhHuong = @Id;", conn))
            {
                q.Parameters.AddWithValue("@Id", maAnhHuong);
                using var rd = await q.ExecuteReaderAsync();
                if (!await rd.ReadAsync()) return (false, "Không tìm thấy thông báo sự cố.");
                maSuCo = rd.GetInt32(0);
                maVe = rd.GetString(1);
                ownerKH = rd.GetString(2);
                maCB = rd.GetString(3);
                loaiSuCo = rd.GetString(4);
            }

            if (!string.Equals(ownerKH, maKH, StringComparison.OrdinalIgnoreCase))
                return (false, "Bạn không có quyền chọn phương án cho vé của khách hàng khác.");

            int? maYC = null;
            if (phuongAn == "Hoàn 100% không phí")
            {
                var res = await _refundService.SubmitCancelRequestAsync(
                    maVe!, $"Hoàn 100% miễn phí do chuyến {maCB} bị {loaiSuCo} (Sự cố #{maSuCo})",
                    null, maKH, tenKH, doSuCoChuyenBay: true, ipAddress: ip);
                if (!res.Success) return (false, res.Message);
                maYC = res.MaYeuCau;
            }

            using (var up = new SqlCommand(@"
                UPDATE dbo.KhachBiAnhHuong
                SET PhuongAnChon = @PA,
                    TrangThai = CASE WHEN @PA = N'Giữ nguyên giờ mới' THEN N'Đã xử lý' ELSE N'Đang hỗ trợ' END,
                    MaYeuCauLienQuan = @YC,
                    NgayChon = GETDATE()
                WHERE MaAnhHuong = @Id;", conn))
            {
                up.Parameters.AddWithValue("@PA", phuongAn);
                up.Parameters.AddWithValue("@YC", maYC.HasValue ? maYC.Value : DBNull.Value);
                up.Parameters.AddWithValue("@Id", maAnhHuong);
                await up.ExecuteNonQueryAsync();
            }

            await _audit.LogAsync("KH", maKH, tenKH, "CHOOSE_INCIDENT_OPTION", "KhachBiAnhHuong", maAnhHuong.ToString(),
                null, new { maSuCo, maVe, phuongAn, maYC }, ip);

            return (true, phuongAn == "Hoàn 100% không phí"
                ? $"Đã ghi nhận phương án Hoàn 100% không phí và tạo yêu cầu #{maYC} chuyển ưu tiên sang CSKH!"
                : $"Đã ghi nhận lựa chọn '{phuongAn}' cho vé {maVe}!");
        }

        public async Task<(bool Ok, string Message)> GenerateSeatMapAsync(
            string maMayBay, int soHang, string cauHinh, int soHangThuongGia, int hangThoatHiem,
            string actorId, string actorName, string? ip)
        {
            soHang = Math.Clamp(soHang, 4, 45);
            soHangThuongGia = Math.Clamp(soHangThuongGia, 0, Math.Min(6, soHang - 1));
            string[] cols = cauHinh == "2-2" ? new[] { "A", "C", "D", "F" } : new[] { "A", "B", "C", "D", "E", "F" };

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            // Không xóa ghế đã có vé đặt
            using (var checkUsed = new SqlCommand("SELECT COUNT(*) FROM dbo.VeMayBay v JOIN dbo.GheNgoi g ON v.MaGhe = g.MaGhe WHERE g.MaMayBay = @MB;", conn))
            {
                checkUsed.Parameters.AddWithValue("@MB", maMayBay);
                if (Convert.ToInt32(await checkUsed.ExecuteScalarAsync()) > 0)
                    return (false, $"Tàu bay {maMayBay} đã phát sinh vé đặt trên sơ đồ ghế cũ. Không thể tạo lại sơ đồ ghế (chỉ được thêm mới tàu bay khác).");
            }

            using var tx = conn.BeginTransaction();
            try
            {
                using (var del = new SqlCommand("DELETE FROM dbo.GheNgoi WHERE MaMayBay = @MB;", conn, tx))
                {
                    del.Parameters.AddWithValue("@MB", maMayBay);
                    await del.ExecuteNonQueryAsync();
                }

                int total = 0;
                for (int r = 1; r <= soHang; r++)
                {
                    bool isBus = r <= soHangThuongGia;
                    string[] rowCols = isBus ? new[] { "A", "C", "D", "F" } : cols;
                    foreach (var c in rowCols)
                    {
                        string soGhe = (r < 10 ? "0" + r : r.ToString()) + c;
                        string viTri = (c == "A" || c == "F") ? "Cửa sổ" : (c == "B" || c == "E") ? "Giữa" : "Lối đi";
                        decimal fee = isBus ? 0m
                            : (r == hangThoatHiem || r == soHangThuongGia + 1) ? 90000m
                            : (viTri == "Giữa" ? 0m : 30000m);
                        using var ins = new SqlCommand(@"
                            INSERT INTO dbo.GheNgoi (MaMayBay, SoGhe, MaHangGhe, ViTri, GiaChonGhe, TrangThai)
                            VALUES (@MB, @So, @Hang, @VT, @Phi, 1);", conn, tx);
                        ins.Parameters.AddWithValue("@MB", maMayBay);
                        ins.Parameters.AddWithValue("@So", soGhe);
                        ins.Parameters.AddWithValue("@Hang", isBus ? "BUS" : "ECO");
                        ins.Parameters.AddWithValue("@VT", viTri);
                        ins.Parameters.AddWithValue("@Phi", fee);
                        await ins.ExecuteNonQueryAsync();
                        total++;
                    }
                }

                using (var upMB = new SqlCommand("UPDATE dbo.MayBay SET TongSoGhe = @Tot WHERE MaMayBay = @MB;", conn, tx))
                {
                    upMB.Parameters.AddWithValue("@Tot", total);
                    upMB.Parameters.AddWithValue("@MB", maMayBay);
                    await upMB.ExecuteNonQueryAsync();
                }

                tx.Commit();
                await _audit.LogAsync("NV", actorId, actorName, "GENERATE_SEAT_MAP", "MayBay", maMayBay, null,
                    new { soHang, cauHinh, soHangThuongGia, hangThoatHiem, TongGhe = total }, ip);
                return (true, $"Đã sinh tự động {total} ghế ({cauHinh}, {soHang} hàng) cho tàu bay {maMayBay}!");
            }
            catch (Exception ex)
            {
                tx.Rollback();
                return (false, "Lỗi sinh sơ đồ ghế: " + ex.Message);
            }
        }

        private async Task AwardSkyMilesForLandedFlightInternalAsync(SqlConnection conn, string maCB)
        {
            // Tích 1 điểm cho mỗi 10.000đ giá vé (chỉ tích cho vé không hủy/đổi và chưa tích cho PNR+chuyến này)
            var eligible = new List<(string MaKH, string MaDatCho, int Diem)>();
            using (var q = new SqlCommand(@"
                SELECT pdc.MaKH, v.MaDatCho, CAST(FLOOR(SUM(CASE WHEN v.GiaVe > ISNULL(v.GiamPhanBo, 0) THEN v.GiaVe - ISNULL(v.GiamPhanBo, 0) ELSE 0 END) / 10000.0) AS int) AS Diem
                FROM dbo.VeMayBay v
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE v.MaChuyenBay = @Ma
                  AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                  AND pdc.TrangThai = N'Đã thanh toán'
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.DiemThuong dt
                      WHERE dt.MaKH = pdc.MaKH AND dt.MaDatCho = v.MaDatCho AND dt.MaChuyenBay = v.MaChuyenBay AND dt.Loai = N'Tích'
                  )
                GROUP BY pdc.MaKH, v.MaDatCho;", conn))
            {
                q.Parameters.AddWithValue("@Ma", maCB);
                using var rd = await q.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                {
                    int pts = rd.GetInt32(2);
                    if (pts > 0) eligible.Add((rd.GetString(0), rd.GetString(1), pts));
                }
            }

            foreach (var item in eligible)
            {
                using (var ins = new SqlCommand(@"
                    INSERT INTO dbo.DiemThuong (MaKH, MaDatCho, MaChuyenBay, Diem, Loai, LyDo, NgayTao, HanDung)
                    VALUES (@KH, @PNR, @CB, @Diem, N'Tích', @LyDo, GETDATE(), DATEADD(MONTH, 12, CAST(GETDATE() AS date)));", conn))
                {
                    ins.Parameters.AddWithValue("@KH", item.MaKH);
                    ins.Parameters.AddWithValue("@PNR", item.MaDatCho);
                    ins.Parameters.AddWithValue("@CB", maCB);
                    ins.Parameters.AddWithValue("@Diem", item.Diem);
                    ins.Parameters.AddWithValue("@LyDo", $"Tích điểm SkyMiles hoàn thành chuyến bay {maCB} (PNR {item.MaDatCho})");
                    await ins.ExecuteNonQueryAsync();
                }

                // Cập nhật tổng điểm & tự động nâng hạng thành viên theo điểm tích lũy 12 tháng
                using (var upKH = new SqlCommand(@"
                    UPDATE kh
                    SET kh.TongDiem = ISNULL((SELECT SUM(CASE WHEN Loai = N'Đổi' THEN -ABS(Diem) ELSE Diem END) FROM dbo.DiemThuong WHERE MaKH = @KH), 0),
                        kh.HangThanhVien = CASE
                            WHEN ISNULL((SELECT SUM(Diem) FROM dbo.DiemThuong WHERE MaKH = @KH AND Loai = N'Tích' AND NgayTao >= DATEADD(MONTH, -12, GETDATE())), 0) >= 20000 THEN N'Bạch kim'
                            WHEN ISNULL((SELECT SUM(Diem) FROM dbo.DiemThuong WHERE MaKH = @KH AND Loai = N'Tích' AND NgayTao >= DATEADD(MONTH, -12, GETDATE())), 0) >= 8000  THEN N'Vàng'
                            WHEN ISNULL((SELECT SUM(Diem) FROM dbo.DiemThuong WHERE MaKH = @KH AND Loai = N'Tích' AND NgayTao >= DATEADD(MONTH, -12, GETDATE())), 0) >= 2000  THEN N'Bạc'
                            ELSE N'Thường'
                        END
                    FROM dbo.KhachHang kh WHERE kh.MaKH = @KH;", conn))
                {
                    upKH.Parameters.AddWithValue("@KH", item.MaKH);
                    await upKH.ExecuteNonQueryAsync();
                }

                await _notification.GuiAsync("KH", item.MaKH, "TICH_DIEM_SKYMILES",
                    $"Cộng +{item.Diem:N0} điểm SkyMiles từ chuyến {maCB}",
                    $"Cảm ơn bạn đã bay cùng SkyVN Air! Hệ thống đã cộng {item.Diem:N0} điểm SkyMiles vào tài khoản từ đơn {item.MaDatCho}.",
                    "/TaiKhoan", item.MaDatCho);
            }
        }
    }
}
