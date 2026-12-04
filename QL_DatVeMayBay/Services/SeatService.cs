using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;

namespace QL_DatVeMayBay.Services
{
    public interface ISeatService
    {
        Task<List<Dictionary<string, object>>> GetSeatsForFlightAsync(string maCB);
        Task<List<object>> GetAvailableSeatsAsync(string maCB);
        Task<List<int>> ResolveSeatSelectionAsync(SqlConnection conn, string maCB, string preferredClass, List<int>? userSelected, int needed);
        Task BroadcastPaymentSeatsAsync(string bookingCode, string transactionId, string transactionType);
        Task BroadcastSeatChangeAsync(string maChuyenBay, IEnumerable<int> seatIds, bool isOccupied, string seatState, string? message = null);
    }

    public class SeatService : ISeatService
    {
        private readonly string _connStr;
        private readonly IHubContext<SeatHub> _hubContext;

        public SeatService(IConfiguration config, IHubContext<SeatHub> hubContext)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _hubContext = hubContext;
        }

        public async Task<List<Dictionary<string, object>>> GetSeatsForFlightAsync(string maCB)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT g.MaGhe, g.SoGhe, g.MaHangGhe, hg.TenHangGhe, hg.HeSoGia, g.ViTri, g.GiaChonGhe,
                       dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, g.MaHangGhe) AS GiaVeSauHang,
                       CASE
                           WHEN g.TrangThai = 0 THEN 'broken'
                           WHEN EXISTS (SELECT 1 FROM VeMayBay v WHERE v.MaChuyenBay = @MaCB AND v.MaGhe = g.MaGhe AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')) THEN 'sold'
                           WHEN EXISTS (SELECT 1 FROM VeMayBay v WHERE v.MaChuyenBay = @MaCB AND v.MaGhe = g.MaGhe AND v.TrangThai = N'Đã đặt chỗ') THEN 'held'
                            WHEN EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x WHERE x.MaChuyenBayMoi = @MaCB AND x.MaGheMoi = g.MaGhe) THEN 'held'
                           ELSE 'available'
                       END AS SeatState
                FROM GheNgoi g
                JOIN HangGhe hg ON g.MaHangGhe = hg.MaHangGhe
                JOIN ChuyenBay cb ON g.MaMayBay = cb.MaMayBay
                WHERE cb.MaChuyenBay = @MaCB
                ORDER BY g.SoGhe ASC;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@MaCB", maCB);
            var list = new List<Dictionary<string, object>>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                var r = new Dictionary<string, object>();
                for (int i = 0; i < rd.FieldCount; i++) r[rd.GetName(i)] = rd.GetValue(i);
                r["DaBiDat"] = r["SeatState"].ToString() != "available" ? 1 : 0;
                list.Add(r);
            }
            return list;
        }

        public async Task<List<object>> GetAvailableSeatsAsync(string maCB)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT g.MaGhe, g.SoGhe, g.MaHangGhe, hg.TenHangGhe,
                       dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, g.MaHangGhe) AS GiaThucTe
                FROM GheNgoi g
                JOIN HangGhe hg ON g.MaHangGhe = hg.MaHangGhe
                JOIN ChuyenBay cb ON g.MaMayBay = cb.MaMayBay
                WHERE cb.MaChuyenBay = @MaCB AND g.TrangThai = 1
                  AND NOT EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x WHERE x.MaChuyenBayMoi = @MaCB AND x.MaGheMoi = g.MaGhe)
                  AND NOT EXISTS (
                      SELECT 1 FROM VeMayBay v
                      WHERE v.MaChuyenBay = @MaCB AND v.MaGhe = g.MaGhe
                        AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
                  )
                ORDER BY g.SoGhe;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@MaCB", maCB);
            var list = new List<object>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                list.Add(new
                {
                    maGhe = rd.GetInt32(0),
                    soGhe = rd.GetString(1),
                    maHangGhe = rd.GetString(2),
                    tenHangGhe = rd.GetString(3),
                    giaThucTe = rd.GetDecimal(4)
                });
            }
            return list;
        }

        public async Task<List<int>> ResolveSeatSelectionAsync(SqlConnection conn, string maCB, string preferredClass, List<int>? userSelected, int needed)
        {
            if (needed <= 0) return new List<int>();
            var ids = userSelected?.Distinct().ToList() ?? new List<int>();
            if (ids.Count == needed) return ids;

            string cls = string.IsNullOrWhiteSpace(preferredClass) ? "ECO" : preferredClass;
            const string sql = @"
                SELECT TOP (@Take) g.MaGhe
                FROM GheNgoi g
                JOIN ChuyenBay cb ON g.MaMayBay = cb.MaMayBay
                WHERE cb.MaChuyenBay = @MaCB AND g.TrangThai = 1 AND (g.MaHangGhe = @Cls OR (@Cls IN ('BUS','FIR') AND g.MaHangGhe IN ('BUS','FIR')))
                  AND g.MaGhe NOT IN (SELECT TRY_CONVERT(int, value) FROM STRING_SPLIT(@Selected, ','))
                  AND NOT EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x WHERE x.MaChuyenBayMoi = @MaCB AND x.MaGheMoi = g.MaGhe)
                  AND NOT EXISTS (
                      SELECT 1 FROM VeMayBay v
                      WHERE v.MaChuyenBay = @MaCB AND v.MaGhe = g.MaGhe
                        AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
                  )
                ORDER BY g.GiaChonGhe ASC, g.SoGhe ASC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Take", Math.Max(0, needed - ids.Count));
            cmd.Parameters.AddWithValue("@MaCB", maCB);
            cmd.Parameters.AddWithValue("@Cls", cls);
            cmd.Parameters.AddWithValue("@Selected", string.Join(",", ids));
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync()) ids.Add(rd.GetInt32(0));
            return ids;
        }

        public async Task BroadcastPaymentSeatsAsync(string bookingCode, string transactionId, string transactionType)
        {
            if (transactionType == "DICH_VU") return;

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT v.MaChuyenBay, v.MaGhe, CAST(1 AS bit) AS Occupied
                FROM dbo.VeMayBay v WHERE @Loai = 'VE_MAY_BAY' AND v.MaDatCho = @Ma
                  AND v.MaGhe IS NOT NULL AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                UNION ALL
                SELECT v.MaChuyenBay, v.MaGhe, CAST(CASE WHEN y.MaVeMoi = v.MaVe THEN 1 ELSE 0 END AS bit)
                FROM dbo.YeuCauHuyDoiVe y JOIN dbo.VeMayBay v ON v.MaVe IN (y.MaVe, y.MaVeMoi)
                WHERE @Loai = 'DOI_VE' AND y.MaGiaoDichThuThem = @GD AND y.TrangThai = N'Đã hoàn tất'
                  AND v.MaGhe IS NOT NULL AND (
                    y.MaVeMoi = v.MaVe OR NOT EXISTS (
                        SELECT 1 FROM dbo.VeMayBay currentTicket
                        WHERE currentTicket.MaChuyenBay = v.MaChuyenBay AND currentTicket.MaGhe = v.MaGhe
                          AND currentTicket.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
                    )
                  );";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Ma", bookingCode);
            cmd.Parameters.AddWithValue("@Loai", transactionType);
            cmd.Parameters.AddWithValue("@GD", transactionId);
            var seats = new List<(string Flight, int Seat, bool Occupied)>();
            using (var reader = await cmd.ExecuteReaderAsync())
                while (await reader.ReadAsync())
                    seats.Add((reader.GetString(0), reader.GetInt32(1), reader.GetBoolean(2)));

            foreach (var group in seats.GroupBy(seat => (seat.Flight, seat.Occupied)))
                await BroadcastSeatChangeAsync(group.Key.Flight, group.Select(seat => seat.Seat),
                    group.Key.Occupied, group.Key.Occupied ? "sold" : "available");
        }

        public async Task BroadcastSeatChangeAsync(string maChuyenBay, IEnumerable<int> seatIds, bool isOccupied, string seatState, string? message = null)
        {
            var ids = seatIds.ToList();
            if (ids.Count == 0 || string.IsNullOrWhiteSpace(maChuyenBay)) return;

            await _hubContext.Clients.Group($"FLIGHT_{maChuyenBay.Trim().ToUpperInvariant()}")
                .SendAsync("SeatStatusChanged", new
                {
                    maChuyenBay = maChuyenBay.Trim().ToUpperInvariant(),
                    seatIds = ids,
                    isOccupied,
                    seatState,
                    message = message ?? ""
                });
        }
    }
}
