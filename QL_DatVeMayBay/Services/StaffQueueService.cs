using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Services
{
    public sealed class StaffQueueService
    {
        public PagedResult GetTicketRequests(string? trangThai, int page, int pageSize)
        {
            return DatabaseHelper.QueryPage(@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.MaChuyenBay, v.NgayGioBay, v.SoGhe, v.TenHangGhe,
                       ISNULL(nvXL.TenNV, N'Chưa giao') AS TenNVXuLy,
                       ISNULL(nvD.TenNV, N'—') AS TenNVDuyet
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                WHERE (@TT IS NULL OR @TT = '' OR yc.TrangThai = @TT)
                ORDER BY CASE WHEN yc.TrangThai IN (N'Chờ duyệt', N'Chờ tiếp nhận', N'Đang chờ duyệt') THEN 0 ELSE 1 END, yc.NgayYeuCau DESC, yc.MaYeuCau DESC", page, pageSize,
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai));
        }

        public PagedResult GetInfoRequests(string? trangThai, int page, int pageSize)
        {
            return DatabaseHelper.QueryPage(@"
                SELECT s.*, kh.TenKH, ISNULL(nv.TenNV, N'Chưa giao') AS TenNVXuLy
                FROM dbo.YeuCauSuaThongTin s
                JOIN dbo.KhachHang kh ON s.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nv ON s.MaNVXuLy = nv.MaNV
                WHERE (@TT IS NULL OR s.TrangThai = @TT)
                ORDER BY CASE WHEN s.TrangThai = N'Chờ tiếp nhận' THEN 0 ELSE 1 END, s.NgayYeuCau DESC, s.MaYeuCauSua DESC", page, pageSize, new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai));
        }

        public PagedResult GetCustomers(string? q, int page, int pageSize)
        {
            return DatabaseHelper.QueryPage(@"
                SELECT kh.*,
                       (SELECT COUNT(*) FROM dbo.PhieuDatCho p WHERE p.MaKH = kh.MaKH) AS SoDonDat
                FROM dbo.KhachHang kh
                WHERE (@Q IS NULL OR @Q = '' OR kh.TenKH LIKE N'%' + @Q + N'%' OR kh.SDT LIKE '%' + @Q + '%' OR kh.Email LIKE '%' + @Q + '%' OR kh.MaKH LIKE '%' + @Q + '%')
                ORDER BY kh.NgayDangKy DESC, kh.MaKH", page, pageSize,
                new SqlParameter("@Q", string.IsNullOrWhiteSpace(q) ? DBNull.Value : q.Trim()));
        }

        public PagedResult GetStaff(string? q, int page, int pageSize)
        {
            return DatabaseHelper.QueryPage("SELECT nv.*, vt.TenRole FROM dbo.NhanVien nv JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID WHERE (@Q IS NULL OR nv.MaNV LIKE @Q OR nv.TenNV LIKE @Q OR nv.TaiKhoan LIKE @Q) ORDER BY nv.RoleID, nv.MaNV", page, pageSize, new SqlParameter("@Q", string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%"));
        }

        public PagedResult GetCashierQueue(string tab, string? q, string? trangThai, DateTime? tuNgay, DateTime? denNgay, int page, int pageSize)
        {
            string sql = tab switch
            {
                "hoantien" => @"
                    SELECT ht.*, v.TenHanhKhach, kh.SDT, ISNULL(nvC.TenNV, N'Chưa chi') AS TenNVChi
                    FROM dbo.HoanTien ht
                    JOIN dbo.VeMayBay v ON ht.MaVe = v.MaVe
                    JOIN dbo.PhieuDatCho pdc ON ht.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nvC ON ht.MaNVChi = nvC.MaNV
                    WHERE (@Tim IS NULL OR ht.MaDatCho LIKE @Tim OR ht.MaVe LIKE @Tim OR CONVERT(varchar, ht.MaHoanTien) LIKE @Tim)
                      AND (@TT IS NULL OR ht.TrangThai = @TT)
                      AND (@Tu IS NULL OR ht.NgayTao >= @Tu) AND (@Den IS NULL OR ht.NgayTao < @Den)
                    ORDER BY CASE WHEN ht.TrangThai = N'Chờ chi' THEN 0 ELSE 1 END, ht.NgayTao DESC, ht.MaHoanTien DESC",
                "vat" => @"
                    SELECT hd.*, kh.TenKH, ISNULL(nv.TenNV, N'—') AS TenNVXuatVAT
                    FROM dbo.HoaDon hd
                    JOIN dbo.PhieuDatCho pdc ON hd.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nv ON hd.MaNV_XuatVAT = nv.MaNV
                    WHERE (@Tim IS NULL OR hd.MaHD LIKE @Tim OR hd.MaDatCho LIKE @Tim OR hd.SoHoaDonVAT LIKE @Tim)
                      AND (@TT IS NULL OR hd.TrangThaiVAT = @TT)
                      AND (@Tu IS NULL OR hd.NgayThanhToan >= @Tu) AND (@Den IS NULL OR hd.NgayThanhToan < @Den)
                    ORDER BY hd.NgayThanhToan DESC, hd.MaHD DESC",
                _ => @"
                    SELECT g.*, pdc.NguoiLienHe, kh.TenKH, kh.SDT,
                           ISNULL(nvL.TenNV, N'') AS TenNVDangXuLy, ISNULL(nvD.TenNV, N'') AS TenNVDuyet
                    FROM dbo.GiaoDichThanhToan g
                    JOIN dbo.PhieuDatCho pdc ON g.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nvL ON g.MaNV_DangXuLy = nvL.MaNV
                    LEFT JOIN dbo.NhanVien nvD ON g.MaNV_Duyet = nvD.MaNV
                    WHERE (@Tim IS NULL OR g.MaDatCho LIKE @Tim OR g.MaGiaoDich LIKE @Tim)
                      AND (@TT IS NULL OR g.TrangThai = @TT)
                      AND (@Tu IS NULL OR g.NgayTao >= @Tu) AND (@Den IS NULL OR g.NgayTao < @Den)
                    ORDER BY CASE WHEN g.TrangThai = N'Chờ duyệt' THEN 0 ELSE 1 END,
                             ISNULL(g.NgayGuiMinhChung, g.NgayTao) DESC, g.MaGiaoDich DESC"
            };

            return DatabaseHelper.QueryPage(sql, page, pageSize,
                new SqlParameter("@Tim", string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%"),
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai),
                new SqlParameter("@Tu", (object?)tuNgay?.Date ?? DBNull.Value),
                new SqlParameter("@Den", (object?)(denNgay?.Date < DateTime.MaxValue.Date ? denNgay?.Date.AddDays(1) : null) ?? DBNull.Value));
        }

    }
}
