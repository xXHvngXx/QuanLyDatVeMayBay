using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Models;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public sealed class StaffQueueService
    {
        public static string NormalizeSort(string? sort) =>
            sort is "newest" or "oldest" ? sort : "default";

        public int CountPendingTicketRequests() =>
            Convert.ToInt32(DatabaseHelper.ExecuteScalar(@"
                SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe
                WHERE TrangThai IN (N'Chờ tiếp nhận', N'Chờ duyệt', N'Đang chờ duyệt', N'Đang thẩm định', N'Chờ khách bổ sung');"));

        public int CountPendingRefunds() =>
            Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.HoanTien WHERE TrangThai = N'Chờ chi';"));

        public PagedResult GetTicketRequests(string? trangThai, int page, int pageSize, string? chuyenBay = null, string? sort = null)
        {
            string orderBy = NormalizeSort(sort) switch
            {
                "newest" => "yc.NgayYeuCau DESC, yc.MaYeuCau DESC",
                "oldest" => "yc.NgayYeuCau ASC, yc.MaYeuCau ASC",
                _ => @"CASE
                           WHEN yc.TrangThai IN (N'Chờ tiếp nhận', N'Chờ duyệt', N'Đang chờ duyệt') THEN 0
                           WHEN yc.TrangThai IN (N'Đang thẩm định', N'Chờ khách bổ sung', N'Chờ chi hoàn') THEN 1
                           WHEN yc.TrangThai = N'Đã hoàn tất' THEN 2
                           ELSE 3
                       END, yc.NgayYeuCau DESC, yc.MaYeuCau DESC"
            };

            return DatabaseHelper.QueryPage($@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.MaChuyenBay, v.NgayGioBay, v.SoGhe, v.TenHangGhe,
                       ISNULL(nvXL.TenNV, N'Chưa giao') AS TenNVXuLy,
                       ISNULL(nvD.TenNV, N'—') AS TenNVDuyet
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                WHERE (@TT IS NULL OR @TT = '' OR yc.TrangThai = @TT)
                  AND (@CB IS NULL OR @CB = '' OR v.MaChuyenBay = @CB)
                ORDER BY {orderBy}", page, pageSize,
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai),
                new SqlParameter("@CB", string.IsNullOrWhiteSpace(chuyenBay) ? DBNull.Value : chuyenBay.Trim().ToUpperInvariant()));
        }

        public PagedResult GetInfoRequests(string? trangThai, int page, int pageSize, string? sort = null)
        {
            string orderBy = NormalizeSort(sort) switch
            {
                "newest" => "s.NgayYeuCau DESC, s.MaYeuCauSua DESC",
                "oldest" => "s.NgayYeuCau ASC, s.MaYeuCauSua ASC",
                _ => @"CASE
                           WHEN s.TrangThai = N'Chờ tiếp nhận' THEN 0
                           WHEN s.TrangThai = N'Đã tiếp nhận' THEN 1
                           WHEN s.TrangThai = N'Đã duyệt' THEN 2
                           ELSE 3
                       END, s.NgayYeuCau DESC, s.MaYeuCauSua DESC"
            };

            return DatabaseHelper.QueryPage($@"
                SELECT s.*, kh.TenKH, ISNULL(nv.TenNV, N'Chưa giao') AS TenNVXuLy
                FROM dbo.YeuCauSuaThongTin s
                JOIN dbo.KhachHang kh ON s.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nv ON s.MaNVXuLy = nv.MaNV
                WHERE (@TT IS NULL OR s.TrangThai = @TT)
                ORDER BY {orderBy}", page, pageSize,
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai));
        }

        public PagedResult GetCustomers(string? q, int page, int pageSize, string? sort = null)
        {
            string orderBy = NormalizeSort(sort) switch
            {
                "oldest" => "kh.NgayDangKy ASC, kh.MaKH ASC",
                _ => "kh.NgayDangKy DESC, kh.MaKH DESC"
            };

            return DatabaseHelper.QueryPage($@"
                SELECT kh.*,
                       (SELECT COUNT(*) FROM dbo.PhieuDatCho p WHERE p.MaKH = kh.MaKH) AS SoDonDat
                FROM dbo.KhachHang kh
                WHERE (@Q IS NULL OR @Q = '' OR kh.TenKH LIKE N'%' + @Q + N'%' OR kh.SDT LIKE '%' + @Q + '%' OR kh.Email LIKE '%' + @Q + '%' OR kh.MaKH LIKE '%' + @Q + '%')
                ORDER BY {orderBy}", page, pageSize,
                new SqlParameter("@Q", string.IsNullOrWhiteSpace(q) ? DBNull.Value : q.Trim()));
        }

        public PagedResult GetStaff(string? q, int page, int pageSize, string? sort = null)
        {
            string orderBy = NormalizeSort(sort) switch
            {
                "newest" => "nv.MaNV DESC",
                "oldest" => "nv.MaNV ASC",
                _ => "nv.RoleID ASC, nv.MaNV DESC"
            };

            return DatabaseHelper.QueryPage($@"
                SELECT nv.*, vt.TenRole
                FROM dbo.NhanVien nv
                JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID
                WHERE (@Q IS NULL OR nv.MaNV LIKE @Q OR nv.TenNV LIKE @Q OR nv.TaiKhoan LIKE @Q)
                ORDER BY {orderBy}", page, pageSize,
                new SqlParameter("@Q", string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%"));
        }

        public PagedResult GetRefundQueue(string? q, string? trangThai, DateTime? tuNgay, DateTime? denNgay, int page, int pageSize, string? sort = null)
        {
            string orderBy = NormalizeSort(sort) switch
            {
                "newest" => "ht.NgayTao DESC, ht.MaHoanTien DESC",
                "oldest" => "ht.NgayTao ASC, ht.MaHoanTien ASC",
                _ => @"CASE
                           WHEN ht.TrangThai = N'Chờ chi' THEN 0
                           WHEN ht.TrangThai = N'Đang xử lý' THEN 1
                           WHEN ht.TrangThai = N'Đã chi' THEN 2
                           ELSE 3
                       END, ht.NgayTao DESC, ht.MaHoanTien DESC"
            };

            string sql = $@"
                    SELECT ht.*, v.TenHanhKhach, kh.SDT, ISNULL(nvC.TenNV, N'Chưa chi') AS TenNVChi
                    FROM dbo.HoanTien ht
                    JOIN dbo.VeMayBay v ON ht.MaVe = v.MaVe
                    JOIN dbo.PhieuDatCho pdc ON ht.MaDatCho = pdc.MaDatCho
                    JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                    LEFT JOIN dbo.NhanVien nvC ON ht.MaNVChi = nvC.MaNV
                    WHERE (@Tim IS NULL OR ht.MaDatCho LIKE @Tim OR ht.MaVe LIKE @Tim OR CONVERT(varchar, ht.MaHoanTien) LIKE @Tim)
                      AND (@TT IS NULL OR ht.TrangThai = @TT)
                      AND (@Tu IS NULL OR ht.NgayTao >= @Tu) AND (@Den IS NULL OR ht.NgayTao < @Den)
                    ORDER BY {orderBy}";

            return DatabaseHelper.QueryPage(sql, page, pageSize,
                new SqlParameter("@Tim", string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%"),
                new SqlParameter("@TT", string.IsNullOrWhiteSpace(trangThai) ? DBNull.Value : trangThai),
                new SqlParameter("@Tu", (object?)tuNgay?.Date ?? DBNull.Value),
                new SqlParameter("@Den", (object?)(denNgay?.Date < DateTime.MaxValue.Date ? denNgay?.Date.AddDays(1) : null) ?? DBNull.Value));
        }
    }
}
