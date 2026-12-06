using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public sealed class OnlineCheckInQueries
    {
        public DataTable Search(string pnr, bool isOwnerOrStaff, string? tenHanhKhach, string? soGiayTo)
        {
            string query = isOwnerOrStaff
                ? @"SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                    WHERE v.MaDatCho = @PNR
                      AND (@TenHK IS NULL OR UPPER(TenHanhKhach) LIKE N'%' + UPPER(@TenHK) + N'%')
                    ORDER BY HuongBay ASC, ThuTuChang ASC;"
                : @"SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                    WHERE v.MaDatCho = @PNR
                      AND UPPER(LTRIM(RTRIM(TenHanhKhach))) = UPPER(LTRIM(RTRIM(@TenHK)))
                      AND UPPER(LTRIM(RTRIM(SoGiayTo))) = UPPER(LTRIM(RTRIM(@SoGT)))
                    ORDER BY HuongBay ASC, ThuTuChang ASC;";

            return DatabaseHelper.ExecuteQuery(
                query,
                CommandType.Text,
                new SqlParameter("@PNR", pnr),
                new SqlParameter("@TenHK", string.IsNullOrWhiteSpace(tenHanhKhach) ? DBNull.Value : tenHanhKhach.Trim()),
                new SqlParameter("@SoGT", string.IsNullOrWhiteSpace(soGiayTo) ? DBNull.Value : soGiayTo.Trim())
            );
        }

        public DataTable GetTicketForCheckIn(string maVe, string pnr) =>
            DatabaseHelper.ExecuteQuery(
                    "SELECT v.*, pdc.MaKH, cb.TrangThai AS TinhTrangChuyen FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE v.MaVe = @MaVe AND v.MaDatCho = @PNR",
                    CommandType.Text,
                    new SqlParameter("@MaVe", maVe),
                    new SqlParameter("@PNR", pnr));

        public int MarkCheckedIn(string maVe) =>
            DatabaseHelper.ExecuteNonQuery(@"
                    UPDATE v SET TrangThai = N'Đã Check-in', KenhCheckIn = N'ONLINE'
                    FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                    WHERE v.MaVe = @MaVe AND v.TrangThai = N'Đã xuất vé'
                      AND cb.NgayGioBay BETWEEN DATEADD(MINUTE, 60, GETDATE()) AND DATEADD(HOUR, 24, GETDATE())
                      AND cb.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh', N'Đã đóng cửa', N'Đóng check-in');",
                    CommandType.Text, new SqlParameter("@MaVe", maVe));

        public DataTable GetBoardingPassTicket(string maVe) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT v.*, cb.TrangThai AS TinhTrangChuyen, cb.CongRaTau FROM dbo.vw_ChiTietVeVaHanhKhach v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay WHERE MaVe = @MaVe;",
                CommandType.Text,
                new SqlParameter("@MaVe", maVe.Trim()));
    }
}
