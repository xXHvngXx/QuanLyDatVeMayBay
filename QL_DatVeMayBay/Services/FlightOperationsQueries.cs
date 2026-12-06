using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;

namespace QL_DatVeMayBay.Services
{
    internal static class FlightOperationsQueries
    {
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

    }
}
