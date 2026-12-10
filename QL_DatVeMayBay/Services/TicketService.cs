using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public interface ITicketService
    {
        Task<(bool Ok, string Message)> ChangeSeatAsync(string maVe, int maGheMoi, string actorType, string actorId, string actorName, string? ipAddress = null);
    }

    public class TicketService : ITicketService
    {
        private readonly string _connStr;
        private readonly ISeatService _seatService;
        private readonly IAuditService _audit;

        public TicketService(IConfiguration config, ISeatService seatService, IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _seatService = seatService;
            _audit = audit;
        }

        public async Task<(bool Ok, string Message)> ChangeSeatAsync(string maVe, int maGheMoi, string actorType, string actorId, string actorName, string? ipAddress = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            try
            {
                string maCB = "";
                int oldSeat = 0;
                using (var qOld = new SqlCommand("SELECT MaChuyenBay, ISNULL(MaGhe, 0) FROM VeMayBay WHERE MaVe = @Ve", conn))
                {
                    qOld.Parameters.AddWithValue("@Ve", maVe);
                    using var rd = await qOld.ExecuteReaderAsync();
                    if (await rd.ReadAsync())
                    {
                        maCB = rd.GetString(0);
                        oldSeat = rd.GetInt32(1);
                    }
                }

                using var cmd = new SqlCommand("sp_DoiGheSauDatVe", conn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@MaVe", maVe);
                cmd.Parameters.AddWithValue("@MaGheMoi", maGheMoi);
                await cmd.ExecuteNonQueryAsync();

                if (!string.IsNullOrEmpty(maCB))
                {
                    if (oldSeat > 0)
                        await _seatService.BroadcastSeatChangeAsync(maCB, new[] { oldSeat }, false, "available");
                    await _seatService.BroadcastSeatChangeAsync(maCB, new[] { maGheMoi }, true, "sold");
                }

                await _audit.LogAsync(actorType, actorId, actorName, "CHANGE_SEAT", "VeMayBay", maVe,
                    new { MaGheCu = oldSeat }, new { MaGheMoi = maGheMoi }, ipAddress);

                return (true, $"Đã đổi sang ghế mới cho vé {maVe}!");
            }
            catch (SqlException ex)
            {
                return (false, DatabaseHelper.ExtractUserSqlMessage(ex));
            }
        }
    }
}
