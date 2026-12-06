using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Services;

public sealed record AdminDashboard(decimal TongDoanhThu, int TongVeDaBan, int SoChuyenMoBan, int TongKhachHang, int PendingPaymentsCount, int OverdueSlaCount, DataTable DoanhThuTheoHang, DataTable TopTuyenBay);

public sealed class AdminReportingService
{
    public AdminDashboard GetDashboard() => new(
        Convert.ToDecimal(DatabaseHelper.ExecuteScalar(
                "SELECT ISNULL(SUM(TongTien), 0) FROM HoaDon WHERE TrangThai = N'Đã thanh toán'")),
        Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM VeMayBay WHERE TrangThai IN (N'Đã xuất vé', N'Đã Check-in')")),
        Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM ChuyenBay WHERE TrangThai = N'Đang mở bán' AND NgayGioBay > GETDATE()")),
        Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM KhachHang")),
        Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM GiaoDichThanhToan WHERE TrangThai = N'Chờ duyệt'")),
        Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE TrangThai = N'Quá hạn'")),
        DatabaseHelper.ExecuteQuery("SELECT * FROM vw_BaoCaoDoanhThuTheoHang ORDER BY TongDoanhThuVe DESC"),
        DatabaseHelper.ExecuteQuery("SELECT * FROM vw_TopTuyenBayDatNhieuNhat"));

    public PagedResult GetAuditLog(string? hanhDong, string? bang, string? tuKhoa, int page, int pageSize)
    {
        return DatabaseHelper.QueryPage(@"
                SELECT *
                FROM dbo.NhatKyHeThong
                WHERE (@HD IS NULL OR @HD = '' OR HanhDong LIKE '%' + @HD + '%')
                  AND (@Bang IS NULL OR @Bang = '' OR BangTacDong = @Bang)
                  AND (@TK IS NULL OR @TK = '' OR MaNguoiThucHien LIKE '%' + @TK + '%' OR KhoaBanGhi LIKE '%' + @TK + '%' OR TenNguoiThucHien LIKE N'%' + @TK + N'%')
                ORDER BY NgayTao DESC, MaNhatKy DESC", page, pageSize,
                new SqlParameter("@HD", string.IsNullOrWhiteSpace(hanhDong) ? DBNull.Value : hanhDong.Trim()),
                new SqlParameter("@Bang", string.IsNullOrWhiteSpace(bang) ? DBNull.Value : bang.Trim()),
                new SqlParameter("@TK", string.IsNullOrWhiteSpace(tuKhoa) ? DBNull.Value : tuKhoa.Trim()));
    }

    public DataTable GetEmailQueue() => DatabaseHelper.ExecuteQuery(
        "SELECT TOP 100 * FROM dbo.HangDoiEmail ORDER BY NgayTao DESC;");
}
