using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public class SeatHoldCleanupService : BackgroundService
    {
        private readonly string _connStr;
        private readonly IHubContext<SeatHub> _hubContext;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<SeatHoldCleanupService> _logger;

        public SeatHoldCleanupService(
            IConfiguration config,
            IHubContext<SeatHub> hubContext,
            IServiceScopeFactory scopeFactory,
            ILogger<SeatHoldCleanupService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _hubContext = hubContext;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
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

                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }

        public async Task<int> ReleaseExpiredBookingsAsync(CancellationToken ct)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync(ct);

            var released = new List<(string MaCB, int MaGhe, string MaDatCho, string? MaGiaoDich)>();

            // SP thực hiện atomic UPDATE trong transaction và trả về đúng tập ghế vừa được nhả
            using (var spCmd = new SqlCommand("sp_TuDongHuyDonGiuChoHetHan_Cursor", conn))
            {
                spCmd.CommandType = CommandType.StoredProcedure;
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

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
                foreach (var pnrGroup in released.GroupBy(x => x.MaDatCho))
                {
                    await audit.LogAsync("SYSTEM", "CLEANUP_JOB", "SeatHoldCleanupService",
                        "AUTO_EXPIRE_HOLD", "PhieuDatCho", pnrGroup.Key,
                        null,
                        new
                        {
                            ReleasedSeats = pnrGroup.Select(s => s.MaGhe).ToList(),
                            MaGiaoDich = pnrGroup.Select(s => s.MaGiaoDich).FirstOrDefault(g => !string.IsNullOrEmpty(g))
                        },
                        "127.0.0.1");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không ghi được AuditLog khi dọn giữ chỗ hết hạn.");
            }

            return released.Count;
        }
    }
}
