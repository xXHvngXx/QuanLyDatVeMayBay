using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;

namespace QL_DatVeMayBay.Services
{
    public class SeatHoldCleanupService : BackgroundService
    {
        private readonly string _connStr;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly ILogger<SeatHoldCleanupService> _logger;

        public SeatHoldCleanupService(
            IConfiguration config,
            IHubContext<SeatHub> hubContext,
            ILogger<SeatHoldCleanupService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(6), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ReleaseExpiredBookingsAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi trong SeatHoldCleanupService khi quét đơn giữ chỗ quá hạn.");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public async Task<int> ReleaseExpiredBookingsAsync(CancellationToken ct)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync(ct);

            var released = new List<(string MaCB, int MaGhe, string MaDatCho, string? MaGiaoDich)>();

            const string releaseExpired = """
                SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
                SET XACT_ABORT ON;
                SET NOCOUNT ON;
                SET LOCK_TIMEOUT 3000;
                DECLARE @ReleasedSeats TABLE (MaChuyenBay varchar(20), MaGhe int, MaDatCho varchar(15), MaGiaoDich varchar(100));
                DECLARE @MaDatCho varchar(15);
            
                DECLARE cur_DonHetHan CURSOR LOCAL FAST_FORWARD FOR
                    SELECT TOP (10) MaDatCho
                    FROM dbo.PhieuDatCho WITH (UPDLOCK, READPAST)
                    WHERE TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE()
                    ORDER BY HanThanhToan ASC;
            
                OPEN cur_DonHetHan;
                FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;
            
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    BEGIN TRANSACTION;
                    IF EXISTS (SELECT 1 FROM dbo.PhieuDatCho WITH (UPDLOCK, HOLDLOCK) WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE())
                    BEGIN
                        INSERT INTO @ReleasedSeats (MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich)
                        SELECT v.MaChuyenBay, v.MaGhe, @MaDatCho, (
                            SELECT TOP (1) g.MaGiaoDich FROM dbo.GiaoDichThanhToan g
                            WHERE g.MaDatCho = @MaDatCho AND g.LoaiGiaoDich = 'VE_MAY_BAY' AND g.TrangThai = N'Chờ thanh toán'
                            ORDER BY g.NgayTao DESC, g.MaGiaoDich DESC)
                        FROM dbo.VeMayBay v
                        WHERE v.MaDatCho = @MaDatCho AND v.MaGhe IS NOT NULL AND v.TrangThai = N'Đã đặt chỗ';
            
                        UPDATE dbo.PhieuDatCho SET TrangThai = N'Hết hạn giữ chỗ' WHERE MaDatCho = @MaDatCho;
                        UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã đặt chỗ';
                        UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Hết hạn', NgayCapNhat = GETDATE()
                        WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán';
            
                    END
                    COMMIT TRANSACTION;
            
                    FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;
                END;
            
                CLOSE cur_DonHetHan;
                DEALLOCATE cur_DonHetHan;
            
                BEGIN TRANSACTION;
                DECLARE @ExpiredExchange TABLE (MaGiaoDich varchar(100) PRIMARY KEY);
                UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Hết hạn', NgayCapNhat = GETDATE()
                OUTPUT inserted.MaGiaoDich INTO @ExpiredExchange
                WHERE LoaiGiaoDich = 'DOI_VE' AND TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE();
            
                DECLARE @ExpiredRequest TABLE (MaYeuCau int);
                UPDATE y SET TrangThai = N'Khách đã hủy yêu cầu', GhiChu = N'Hết hạn thanh toán phụ phí đổi vé'
                OUTPUT inserted.MaYeuCau INTO @ExpiredRequest
                FROM dbo.YeuCauHuyDoiVe y JOIN @ExpiredExchange e ON e.MaGiaoDich = y.MaGiaoDichThuThem
                WHERE y.TrangThai = N'Chờ thanh toán thêm';
            
                INSERT @ReleasedSeats (MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich)
                SELECT y.MaChuyenBayMoi, y.MaGheMoi, v.MaDatCho, y.MaGiaoDichThuThem
                FROM @ExpiredRequest e JOIN dbo.YeuCauHuyDoiVe y ON y.MaYeuCau = e.MaYeuCau
                JOIN dbo.VeMayBay v ON v.MaVe = y.MaVe
                WHERE y.MaGheMoi IS NOT NULL;
                COMMIT;
            
                SELECT MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich FROM @ReleasedSeats;
                """;
            using (var spCmd = new SqlCommand(releaseExpired, conn))
            {
                using var reader = await spCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    released.Add((reader.GetString(0), reader.GetInt32(1), reader.GetString(2),
                        reader.FieldCount > 3 && !reader.IsDBNull(3) ? reader.GetString(3) : null));
                }
            }

            if (released.Count == 0) return 0;

            _logger.LogInformation("Đã giải phóng {Count} ghế từ các giao dịch hết hạn: {PNRs}",
                released.Count,
                string.Join(", ", released.Select(x => x.MaDatCho).Distinct()));

            try
            {
                foreach (var group in released.GroupBy(x => x.MaCB))
                {
                    await _hubContext.Clients.Group($"FLIGHT_{group.Key}")
                        .SendAsync("SeatStatusChanged", new
                        {
                            maChuyenBay = group.Key,
                            seatIds = group.Select(x => x.MaGhe).ToList(),
                            isOccupied = false,
                            seatState = "available",
                            message = "Một số ghế quá hạn giữ chỗ đã trống trở lại."
                        }, ct);
                }

                foreach (var payment in released.Select(x => (x.MaDatCho, x.MaGiaoDich)).Distinct())
                {
                    await _hubContext.Clients.Group($"PAYMENT_{payment.MaDatCho}")
                        .SendAsync("PaymentStatusUpdated", new
                        {
                            maDatCho = payment.MaDatCho,
                            maGiaoDich = payment.MaGiaoDich,
                            status = "Hết hạn giữ chỗ",
                            message = "Giao dịch này đã hết hạn giữ chỗ."
                        }, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Không thể đẩy SignalR sau khi giải phóng ghế quá hạn.");
            }
            return released.Count;
        }
    }
}
