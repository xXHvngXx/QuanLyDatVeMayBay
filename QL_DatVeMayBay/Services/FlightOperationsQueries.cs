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

        public static DataTable GetCustomerIncident(int id, string maKH) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT k.*, s.MaChuyenBay, s.LoaiSuCo, s.GioBayCu, s.GioBayMoi, s.SoPhutTre, s.LyDo, s.NgayTao AS NgayBaoSuCo,
                       v.TenHanhKhach, v.SoGhe, v.TenHangGhe, v.MaSanBayDi, v.MaSanBayDen, v.ThanhPhoDi, v.ThanhPhoDen, v.GiaVe
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.SuCoChuyenBay s ON k.MaSuCo = s.MaSuCo
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                WHERE k.MaAnhHuong = @Id AND k.MaKH = @KH;",
                CommandType.Text,
                new SqlParameter("@Id", id),
                new SqlParameter("@KH", maKH));

        public static DataTable GetOperationsFlights(DateTime date, string? maMayBay) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT f.*, CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.VeMayBay v WHERE v.MaChuyenBay=f.MaChuyenBay)
                    OR EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe y WHERE y.MaChuyenBayMoi=f.MaChuyenBay) THEN 1 ELSE 0 END AS bit) AS CoVe
                FROM dbo.vw_DanhSachChuyenBayChiTiet f
                WHERE CAST(NgayGioBay AS date) = @Ngay
                  AND (@MB IS NULL OR @MB = '' OR MaMayBay = @MB)
                ORDER BY MaMayBay, NgayGioBay;",
                CommandType.Text,
                new SqlParameter("@Ngay", date),
                new SqlParameter("@MB", string.IsNullOrWhiteSpace(maMayBay) ? DBNull.Value : maMayBay.Trim()));

        public static DataTable GetStops(DateTime date) =>
            DatabaseHelper.ExecuteQuery("""
                SELECT s.MaChuyenBay, s.MaSanBayTG, s.ThoiGianDung
                FROM dbo.ChiTietChuyenBay s JOIN dbo.ChuyenBay c ON c.MaChuyenBay = s.MaChuyenBay
                WHERE c.NgayGioBay >= @Ngay AND c.NgayGioBay < DATEADD(DAY, 1, @Ngay)
                ORDER BY s.MaChuyenBay, s.ThuTuDung;
                """, CommandType.Text, new SqlParameter("@Ngay", date));

        public static DataTable GetRoutes() =>
            DatabaseHelper.ExecuteQuery("SELECT MaTuyenBay, MaSanBayDi, MaSanBayDen FROM dbo.TuyenBay ORDER BY MaTuyenBay;");

        public static DataTable GetAircraft() =>
            DatabaseHelper.ExecuteQuery("SELECT MaMayBay, TenMayBay, MaHang, TrangThai, TongSoGhe FROM dbo.MayBay ORDER BY MaHang, MaMayBay;");

        public static DataTable GetRecentHistory() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 20 ls.*, ISNULL(nv.TenNV, N'Hệ thống') AS TenNV
                FROM dbo.LichSuTrangThaiChuyenBay ls
                LEFT JOIN dbo.NhanVien nv ON ls.MaNVThucHien = nv.MaNV
                ORDER BY ls.NgayCapNhat DESC;");

        public static DataTable GetIncidents() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 50 s.*, nv.TenNV,
                       (SELECT COUNT(*) FROM dbo.KhachBiAnhHuong k WHERE k.MaSuCo = s.MaSuCo) AS SoKhachAnhHuong
                FROM dbo.SuCoChuyenBay s
                JOIN dbo.NhanVien nv ON s.MaNVTao = nv.MaNV
                ORDER BY s.NgayTao DESC;");

        public static DataTable GetIncidentFlights() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 100 MaChuyenBay, MaTuyenBay, NgayGioBay, TrangThai
                FROM dbo.ChuyenBay
                WHERE NgayGioBay >= DATEADD(DAY, -1, GETDATE()) AND TrangThai <> N'Đã hạ cánh'
                ORDER BY NgayGioBay ASC;");

        public static DataTable GetAffectedCustomers(int maSuCo) =>
            DatabaseHelper.ExecuteQuery(@"
                    SELECT k.*, v.TenHanhKhach, v.SoGhe, v.TenHangGhe, kh.SDT, kh.HangThanhVien, ISNULL(nv.TenNV, N'Chưa giao') AS TenNVHoTro
                    FROM dbo.KhachBiAnhHuong k
                    JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                    JOIN dbo.KhachHang kh ON k.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nv ON k.MaNVHoTro = nv.MaNV
                    WHERE k.MaSuCo = @SC
                    ORDER BY k.MaAnhHuong;",
                    CommandType.Text, new SqlParameter("@SC", maSuCo));

        public static DataTable GetIncidentNotice(int maSuCo) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT s.*, nv.TenNV, cb.MaTuyenBay
                FROM dbo.SuCoChuyenBay s
                JOIN dbo.NhanVien nv ON s.MaNVTao = nv.MaNV
                JOIN dbo.ChuyenBay cb ON s.MaChuyenBay = cb.MaChuyenBay
                WHERE s.MaSuCo = @Id;", CommandType.Text, new SqlParameter("@Id", maSuCo));

        public static DataTable GetNoticePassengers(int maSuCo) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT k.MaVe, k.MaDatCho, v.TenHanhKhach, v.TenHangGhe, k.PhuongAnChon, k.TrangThai
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON k.MaVe = v.MaVe
                WHERE k.MaSuCo = @Id;", CommandType.Text, new SqlParameter("@Id", maSuCo));
    }
}
