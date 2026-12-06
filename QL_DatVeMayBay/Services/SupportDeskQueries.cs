using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public sealed class SupportDeskQueries
    {
        public DataTable GetBookingSummary(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT TOP 10 MaDatCho, TrangThaiDonHang, NgayDat FROM dbo.vw_LichSuDatVeKhachHang WHERE MaKH = @KH ORDER BY NgayDat DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetQuickReplies() =>
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.MauTraLoiNhanh WHERE TrangThai = 1 ORDER BY MaMau;");

        public DataTable GetCustomer(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                        "SELECT MaKH, TenKH, SDT, Email, LoaiKhachHang, HangThanhVien, TongDiem FROM dbo.KhachHang WHERE MaKH = @KH;",
                        CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetCustomerBookings(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                        "SELECT TOP 6 MaDatCho, TrangThaiDonHang, TongTienSauGiam, NgayDat FROM dbo.vw_LichSuDatVeKhachHang WHERE MaKH = @KH ORDER BY NgayDat DESC;",
                        CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetSupportStats() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT nv.MaNV, nv.TenNV,
                       COUNT(p.MaPhong) AS SoPhongPhuTrach,
                       AVG(CAST(DATEDIFF(MINUTE, p.NgayTao, p.PhanHoiDauTienLuc) AS float)) AS PhutPhanHoiTB,
                       AVG(CAST(p.DanhGiaSao AS float)) AS DiemHaiLongTB
                FROM dbo.NhanVien nv
                LEFT JOIN dbo.PhongChat p ON p.MaNVPhuTrach = nv.MaNV
                WHERE nv.RoleID = 4
                GROUP BY nv.MaNV, nv.TenNV;");
    }
}
