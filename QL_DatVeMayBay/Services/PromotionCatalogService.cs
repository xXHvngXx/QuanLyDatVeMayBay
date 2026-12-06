using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Services
{
    public sealed class PromotionCatalogService
    {
        public DataTable GetAvailablePromotions(string? maKH) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT * FROM dbo.KhuyenMai
                WHERE TrangThai = 1 AND SoLuong > 0 AND NgayKetThuc >= CAST(GETDATE() AS date)
                  AND (MaKHApDung IS NULL OR MaKHApDung = @KH)
                ORDER BY CASE WHEN LoaiKM = 'FLASH_SALE' THEN 0 ELSE 1 END, NgayKetThuc ASC;",
                CommandType.Text, new SqlParameter("@KH", SqlDbType.VarChar, 10) { Value = (object?)maKH ?? DBNull.Value });

        public DataTable GetMembership(string maKH) =>
            DatabaseHelper.ExecuteQuery("SELECT HangThanhVien, TongDiem FROM dbo.KhachHang WHERE MaKH = @KH;",
                    CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetPointHistory(string maKH) =>
            DatabaseHelper.ExecuteQuery("SELECT TOP 20 * FROM dbo.DiemThuong WHERE MaKH = @KH ORDER BY NgayTao DESC;",
                    CommandType.Text, new SqlParameter("@KH", maKH));

        public DataRow? FindPromotion(string sua) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT * FROM dbo.KhuyenMai WHERE MaKM=@Ma;", CommandType.Text, new SqlParameter("@Ma", sua))
                .AsEnumerable().FirstOrDefault();

        public PagedResult GetAdminPromotions(string? q, int page, int pageSize, string? sort = null)
        {
            string orderBy = StaffQueueService.NormalizeSort(sort) switch
            {
                "newest" => "km.NgayBatDau DESC, km.MaKM DESC",
                "oldest" => "km.NgayBatDau ASC, km.MaKM ASC",
                _ => "km.TrangThai DESC, km.NgayKetThuc DESC, km.MaKM DESC"
            };
            return DatabaseHelper.QueryPage($@"
                SELECT km.*,
                       ISNULL((SELECT SUM(ls.SoTienGiam) FROM dbo.LichSuDungKhuyenMai ls WHERE ls.MaKM = km.MaKM AND ls.TrangThai = N'Đã dùng'), 0) AS TongTienDaGiam,
                       ISNULL((SELECT SUM(pdc.TongTienSauGiam) FROM dbo.PhieuDatCho pdc WHERE pdc.MaKM = km.MaKM AND pdc.TrangThai = N'Đã thanh toán'), 0) AS DoanhThuPhatSinh
                FROM dbo.KhuyenMai km
                 WHERE @Q IS NULL OR km.MaKM LIKE @Q OR km.TenKM LIKE @Q
                ORDER BY {orderBy}", page, pageSize, new SqlParameter("@Q", SqlDbType.NVarChar, 130) { Value = string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%" });
        }

        public void SavePromotion(string code, string tenKM, string loaiKM, decimal phanTramGiam, decimal giaTriGiam, decimal giamToiDa, decimal donHangToiThieu, int soLuong, int gioiHanMoiKhach, DateTime ngayBatDau, DateTime ngayKetThuc, string? apDungChoTuyen, string? apDungChoHang, string? doiTuong, string? moTa) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.KhuyenMai WITH (HOLDLOCK) AS t USING (SELECT @Ma AS Ma) AS s ON t.MaKM = s.Ma
                WHEN MATCHED THEN UPDATE SET TenKM=@Ten, LoaiKM=@Loai, PhanTramGiam=@PT, GiaTriGiam=@GT, GiamToiDa=@Max, DonHangToiThieu=@Min,
                    SoLuong=@SL, GioiHanMoiKhach=@GH, NgayBatDau=@BD, NgayKetThuc=@KT, ApDungChoTuyen=@Tuyen, ApDungChoHang=@Hang, DoiTuong=@DT, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, SoLuong, GioiHanMoiKhach, NgayBatDau, NgayKetThuc, ApDungChoTuyen, ApDungChoHang, DoiTuong, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @Loai, @PT, @GT, @Max, @Min, @SL, @GH, @BD, @KT, @Tuyen, @Hang, @DT, @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenKM.Trim()), new SqlParameter("@Loai", loaiKM),
                new SqlParameter("@PT", phanTramGiam), new SqlParameter("@GT", giaTriGiam), new SqlParameter("@Max", giamToiDa),
                new SqlParameter("@Min", donHangToiThieu), new SqlParameter("@SL", soLuong), new SqlParameter("@GH", Math.Max(1, gioiHanMoiKhach)),
                new SqlParameter("@BD", ngayBatDau.Date), new SqlParameter("@KT", ngayKetThuc.Date),
                new SqlParameter("@Tuyen", string.IsNullOrWhiteSpace(apDungChoTuyen) ? DBNull.Value : apDungChoTuyen.Trim().ToUpperInvariant()),
                new SqlParameter("@Hang", string.IsNullOrWhiteSpace(apDungChoHang) ? DBNull.Value : apDungChoHang.Trim().ToUpperInvariant()),
                new SqlParameter("@DT", string.IsNullOrWhiteSpace(doiTuong) ? "Tất cả" : doiTuong),
                new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));

        public void TogglePromotion(string maKM) =>
            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.KhuyenMai SET TrangThai = CASE WHEN TrangThai = 1 THEN 0 ELSE 1 END WHERE MaKM = @Ma;",
                CommandType.Text, new SqlParameter("@Ma", maKM));

        public int DeleteUnusedPromotion(string maKM) =>
            DatabaseHelper.ExecuteNonQuery("""
                    DELETE FROM dbo.KhuyenMai WHERE MaKM=@Ma
                        AND NOT EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaKM=@Ma)
                        AND NOT EXISTS (SELECT 1 FROM dbo.LichSuDungKhuyenMai WHERE MaKM=@Ma);
                    """, CommandType.Text, new SqlParameter("@Ma", maKM));
    }
}
