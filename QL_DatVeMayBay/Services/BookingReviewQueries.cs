using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Services
{
    internal static class BookingReviewQueries
    {
        public static async Task<int> SubmitAsync(string connectionString, string customerId, string maDatCho, string maChuyenBay, int soSao, string? content)
        {
            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            using var cmd = new SqlCommand(@"
                INSERT INTO dbo.DanhGiaChuyenBay (MaKH, MaChuyenBay, MaVe, SoSao, NoiDung)
                SELECT TOP (1) @MaKH, cb.MaChuyenBay, v.MaVe, @Sao, @ND
                FROM dbo.PhieuDatCho p
                JOIN dbo.VeMayBay v ON v.MaDatCho = p.MaDatCho
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                WHERE p.MaKH = @MaKH AND p.MaDatCho = @PNR AND cb.MaChuyenBay = @MaCB
                  AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
                  AND cb.TrangThai <> N'Đã hủy'
                  AND (cb.NgayGioDenDK < GETDATE() OR cb.TrangThai = N'Đã hạ cánh')
                  AND NOT EXISTS (
                    SELECT 1 FROM dbo.DanhGiaChuyenBay WITH (UPDLOCK, HOLDLOCK)
                    WHERE MaKH = @MaKH AND MaChuyenBay = @MaCB
                  )
                ORDER BY v.MaVe;", conn, tx);
            cmd.Parameters.AddWithValue("@MaKH", customerId);
            cmd.Parameters.AddWithValue("@PNR", maDatCho);
            cmd.Parameters.AddWithValue("@MaCB", maChuyenBay);
            cmd.Parameters.AddWithValue("@Sao", soSao);
            cmd.Parameters.AddWithValue("@ND", (object?)content ?? DBNull.Value);
            int inserted = await cmd.ExecuteNonQueryAsync();
            tx.Commit();

            return inserted;
        }

        public static async Task<List<FlightReviewOption>> LoadReviewOptionsAsync(SqlConnection conn, string maKH, string? pnr)
        {
            using var cmd = new SqlCommand(@"
                SELECT cb.MaChuyenBay, MIN(p.MaDatCho), tb.MaSanBayDi, tb.MaSanBayDen
                FROM dbo.PhieuDatCho p
                JOIN dbo.VeMayBay v ON v.MaDatCho = p.MaDatCho
                JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                JOIN dbo.TuyenBay tb ON tb.MaTuyenBay = cb.MaTuyenBay
                WHERE p.MaKH = @KH AND (@PNR IS NULL OR p.MaDatCho = @PNR)
                  AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in') AND cb.TrangThai <> N'Đã hủy'
                      AND (cb.NgayGioDenDK < GETDATE() OR cb.TrangThai = N'Đã hạ cánh')
                  AND NOT EXISTS (SELECT 1 FROM dbo.DanhGiaChuyenBay d WHERE d.MaKH = @KH AND d.MaChuyenBay = cb.MaChuyenBay)
                GROUP BY cb.MaChuyenBay, tb.MaSanBayDi, tb.MaSanBayDen;", conn);
            cmd.Parameters.AddWithValue("@KH", maKH);
            cmd.Parameters.AddWithValue("@PNR", (object?)pnr ?? DBNull.Value);

            var options = new List<FlightReviewOption>();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                options.Add(new FlightReviewOption(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            return options;
        }
    }
}
