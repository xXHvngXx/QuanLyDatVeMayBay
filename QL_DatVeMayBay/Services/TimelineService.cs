using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public record TimelineEntry(
        long MaLichSu,
        string LoaiNguoiThucHien,
        string? MaNguoiThucHien,
        string TenNguoiThucHien,
        string HanhDong,
        string? TrangThaiMoi,
        string? GhiChu,
        bool CongKhaiChoKhach,
        DateTime NgayTao);

    public interface ITimelineService
    {
        Task AddAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string tenNguoiThucHien,
            string hanhDong,
            string? trangThaiMoi = null,
            string? ghiChu = null,
            bool congKhaiChoKhach = true);

        Task<List<TimelineEntry>> GetAsync(string loaiDoiTuong, string maDoiTuong, bool chiCongKhai = false);
    }

    public class TimelineService : ITimelineService
    {
        private readonly string _connStr;

        public TimelineService(IConfiguration config)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        public async Task AddAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string loaiNguoiThucHien,
            string? maNguoiThucHien,
            string tenNguoiThucHien,
            string hanhDong,
            string? trangThaiMoi = null,
            string? ghiChu = null,
            bool congKhaiChoKhach = true)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                INSERT INTO dbo.LichSuXuLyYeuCau
                (LoaiDoiTuong, MaDoiTuong, LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, TrangThaiMoi, GhiChu, CongKhaiChoKhach, NgayTao)
                VALUES
                (@LoaiDT, @MaDT, @LoaiNT, @MaNT, @TenNT, @HanhDong, @TrangThai, @GhiChu, @CongKhai, GETDATE());";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@LoaiDT", loaiDoiTuong);
            cmd.Parameters.AddWithValue("@MaDT", maDoiTuong);
            cmd.Parameters.AddWithValue("@LoaiNT", loaiNguoiThucHien);
            cmd.Parameters.AddWithValue("@MaNT", (object?)maNguoiThucHien ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@TenNT", tenNguoiThucHien);
            cmd.Parameters.AddWithValue("@HanhDong", hanhDong);
            cmd.Parameters.AddWithValue("@TrangThai", (object?)trangThaiMoi ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@GhiChu", (object?)ghiChu ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CongKhai", congKhaiChoKhach);
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<List<TimelineEntry>> GetAsync(string loaiDoiTuong, string maDoiTuong, bool chiCongKhai = false)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT MaLichSu, LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, TrangThaiMoi, GhiChu, CongKhaiChoKhach, NgayTao
                FROM dbo.LichSuXuLyYeuCau
                WHERE LoaiDoiTuong = @LoaiDT AND MaDoiTuong = @MaDT
                  AND (@ChiCongKhai = 0 OR CongKhaiChoKhach = 1)
                ORDER BY NgayTao ASC, MaLichSu ASC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@LoaiDT", loaiDoiTuong);
            cmd.Parameters.AddWithValue("@MaDT", maDoiTuong);
            cmd.Parameters.AddWithValue("@ChiCongKhai", chiCongKhai ? 1 : 0);

            var list = new List<TimelineEntry>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                list.Add(new TimelineEntry(
                    rd.GetInt64(0),
                    rd.GetString(1),
                    rd.IsDBNull(2) ? null : rd.GetString(2),
                    rd.GetString(3),
                    rd.GetString(4),
                    rd.IsDBNull(5) ? null : rd.GetString(5),
                    rd.IsDBNull(6) ? null : rd.GetString(6),
                    rd.GetBoolean(7),
                    rd.GetDateTime(8)));
            }
            return list;
        }
    }
}
