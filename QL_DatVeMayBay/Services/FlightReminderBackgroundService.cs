using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public class FlightReminderBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly IConfiguration _config;
        private readonly ILogger<FlightReminderBackgroundService> _logger;

        public FlightReminderBackgroundService(IServiceProvider services, IConfiguration config, ILogger<FlightReminderBackgroundService> logger)
        {
            _services = services;
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessFlightRemindersAsync(stoppingToken);
                    await ProcessPriceAlertsAsync(stoppingToken);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi trong FlightReminderBackgroundService.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                }
                catch (OperationCanceledException) { break; }
            }
        }

        private async Task ProcessFlightRemindersAsync(CancellationToken ct)
        {
            string? connStr = _config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connStr)) return;

            var due = new List<(string MaVe, string MaDatCho, string MaKH, string MaCB, DateTime GioBay, string Cong, string NhaGa, string LoaiNhac)>();
            using (var conn = new SqlConnection(connStr))
            {
                await conn.OpenAsync(ct);
                // Quét nhắc trước 24h (mở check-in) và trước 3h (cổng/giờ lên tàu)
                const string sql = @"
                    SELECT TOP 50 v.MaVe, v.MaDatCho, pdc.MaKH, v.MaChuyenBay, cb.NgayGioBay,
                           ISNULL(cb.CongRaTau, N'G12'), ISNULL(cb.NhaGaDi, N'T1'),
                           CASE WHEN DATEDIFF(MINUTE, GETDATE(), cb.NgayGioBay) <= 180 THEN '3H' ELSE '24H' END AS LoaiNhac
                    FROM dbo.VeMayBay v
                    JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                    JOIN dbo.ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                    WHERE v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                      AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã hạ cánh')
                      AND cb.NgayGioBay > DATEADD(MINUTE, 30, GETDATE())
                      AND cb.NgayGioBay <= DATEADD(HOUR, 24, GETDATE())
                      AND NOT EXISTS (
                          SELECT 1 FROM dbo.NhacNhoChuyenBayDaGui g
                          WHERE g.MaVe = v.MaVe
                            AND g.LoaiNhac = CASE WHEN DATEDIFF(MINUTE, GETDATE(), cb.NgayGioBay) <= 180 THEN '3H' ELSE '24H' END
                      );";
                using (var cmd = new SqlCommand(sql, conn))
                using (var rd = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await rd.ReadAsync(ct))
                    {
                        due.Add((rd.GetString(0), rd.GetString(1), rd.GetString(2), rd.GetString(3),
                                 rd.GetDateTime(4), rd.GetString(5), rd.GetString(6), rd.GetString(7)));
                    }
                }

                foreach (var d in due)
                {
                    using var ins = new SqlCommand("INSERT INTO dbo.NhacNhoChuyenBayDaGui (MaVe, LoaiNhac) VALUES (@V, @L);", conn);
                    ins.Parameters.AddWithValue("@V", d.MaVe);
                    ins.Parameters.AddWithValue("@L", d.LoaiNhac);
                    try { await ins.ExecuteNonQueryAsync(ct); } catch { continue; }
                }
            }

            if (due.Count == 0) return;

            using var scope = _services.CreateScope();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            foreach (var d in due)
            {
                if (d.LoaiNhac == "24H")
                {
                    await notif.GuiAsync("KH", d.MaKH, "NHAC_CHUYEN_BAY_24H",
                        $"Nhắc lịch bay: Chuyến {d.MaCB} khởi hành sau 24 giờ",
                        $"Chuyến bay {d.MaCB} khởi hành lúc {d.GioBay:HH:mm dd/MM/yyyy} (Nhà ga {d.NhaGa}). Quý khách vui lòng chuẩn bị bản gốc CCCD/Hộ chiếu và có mặt tại quầy thủ tục sân bay trước giờ bay 90 phút.",
                        $"/Booking/MyBookings", d.MaVe, "Thông tin", guiEmail: true);
                }
                else
                {
                    await notif.GuiAsync("KH", d.MaKH, "NHAC_CHUYEN_BAY_3H",
                        $"Sắp đến giờ bay {d.MaCB} — Cổng {d.Cong}, Nhà ga {d.NhaGa}",
                        $"Chuyến bay {d.MaCB} khởi hành lúc {d.GioBay:HH:mm}. Vui lòng có mặt tại sân bay trước giờ bay ít nhất 90 phút và đến cổng {d.Cong} trước 35 phút.",
                        $"/TrangThaiChuyenBay?maChuyenBay={d.MaCB}", d.MaVe, "Cảnh báo", guiEmail: true);
                }
            }
        }

        private async Task ProcessPriceAlertsAsync(CancellationToken ct)
        {
            string? connStr = _config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connStr)) return;

            var matched = new List<(int Id, string MaKH, string Di, string Den, DateTime Ngay, decimal GiaMin)>();
            using (var conn = new SqlConnection(connStr))
            {
                await conn.OpenAsync(ct);
                const string sql = @"
                    SELECT t.MaTheoDoi, t.MaKH, t.MaSanBayDi, t.MaSanBayDen, t.NgayBay, MIN(cb.GiaVeCoBan) AS GiaMin
                    FROM dbo.TheoDoiGia t
                    JOIN dbo.TuyenBay tb ON tb.MaSanBayDi = t.MaSanBayDi AND tb.MaSanBayDen = t.MaSanBayDen
                    JOIN dbo.ChuyenBay cb ON cb.MaTuyenBay = tb.MaTuyenBay
                    WHERE t.DaThongBao = 0 AND t.NgayBay >= CAST(GETDATE() AS date)
                      AND CAST(cb.NgayGioBay AS date) = t.NgayBay
                      AND cb.TrangThai = N'Đang mở bán' AND cb.SoGheTrong > 0
                    GROUP BY t.MaTheoDoi, t.MaKH, t.MaSanBayDi, t.MaSanBayDen, t.NgayBay, t.GiaMucTieu
                    HAVING MIN(cb.GiaVeCoBan) <= t.GiaMucTieu;";
                using (var cmd = new SqlCommand(sql, conn))
                using (var rd = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await rd.ReadAsync(ct))
                        matched.Add((rd.GetInt32(0), rd.GetString(1), rd.GetString(2), rd.GetString(3), rd.GetDateTime(4), rd.GetDecimal(5)));
                }

                foreach (var m in matched)
                {
                    using var up = new SqlCommand("UPDATE dbo.TheoDoiGia SET DaThongBao = 1, GiaGanNhat = @G WHERE MaTheoDoi = @Id;", conn);
                    up.Parameters.AddWithValue("@G", m.GiaMin);
                    up.Parameters.AddWithValue("@Id", m.Id);
                    await up.ExecuteNonQueryAsync(ct);
                }
            }

            if (matched.Count == 0) return;

            using var scope = _services.CreateScope();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            foreach (var m in matched)
            {
                await notif.GuiAsync("KH", m.MaKH, "CANH_BAO_GIA_RE",
                    $"Giá vé {m.Di} → {m.Den} ngày {m.Ngay:dd/MM} đã chạm mức {m.GiaMin:N0}đ!",
                    $"Chuyến bay bạn theo dõi ({m.Di} → {m.Den}, {m.Ngay:dd/MM/yyyy}) hiện có giá chỉ từ {m.GiaMin:N0}đ. Đặt ngay kẻo hết chỗ!",
                    $"/?maSanBayDi={m.Di}&maSanBayDen={m.Den}&ngayDi={m.Ngay:yyyy-MM-dd}", m.Id.ToString(), "Thông tin", guiEmail: true);
            }
        }
    }
}
