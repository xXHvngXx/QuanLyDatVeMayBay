using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public sealed class CustomerAccountService
    {
        public DataTable GetCustomer(string maKH) =>
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.KhachHang WHERE MaKH = @KH;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetSavedPassengers(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT * FROM dbo.HanhKhachLuuSan WHERE MaKH = @KH ORDER BY NgayTao DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetTicketRequests(string maKH) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT yc.*, v.MaDatCho, v.MaChuyenBay, v.TenHanhKhach, ISNULL(nv.TenNV, N'Đang phân công') AS TenNVXuLy
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                LEFT JOIN dbo.NhanVien nv ON yc.MaNVXuLy = nv.MaNV
                WHERE pdc.MaKH = @KH
                ORDER BY yc.NgayYeuCau DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetInfoEditRequests(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT * FROM dbo.YeuCauSuaThongTin WHERE MaKH = @KH ORDER BY NgayYeuCau DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetIncidents(string maKH) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT k.*, s.MaChuyenBay, s.LoaiSuCo, s.GioBayCu, s.GioBayMoi, s.LyDo
                FROM dbo.KhachBiAnhHuong k
                JOIN dbo.SuCoChuyenBay s ON k.MaSuCo = s.MaSuCo
                WHERE k.MaKH = @KH
                ORDER BY k.MaAnhHuong DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetPriceAlerts(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT * FROM dbo.TheoDoiGia WHERE MaKH = @KH ORDER BY NgayTao DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetPointHistory(string maKH) =>
            DatabaseHelper.ExecuteQuery(
                "SELECT TOP 20 * FROM dbo.DiemThuong WHERE MaKH = @KH ORDER BY NgayTao DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public DataTable GetAirports() =>
            DatabaseHelper.ExecuteQuery("SELECT MaSanBay, ThanhPho FROM dbo.SanBay WHERE TrangThai = 1 ORDER BY ThanhPho;");

        public void UpdateProfile(string maKH, string tenKH, string? diaChi, string? cccd, string? hoChieu, DateTime? hanHoChieu, string? quocTich) =>
            DatabaseHelper.ExecuteNonQuery(@"
                UPDATE dbo.KhachHang
                SET TenKH = @Ten, DiaChi = @DC,
                    CCCD = COALESCE(NULLIF(@CCCD, ''), CCCD),
                    HoChieu = COALESCE(NULLIF(@HC, ''), HoChieu),
                    HanHoChieu = COALESCE(@HanHC, HanHoChieu),
                    QuocTich = COALESCE(NULLIF(@QT, N''), QuocTich)
                WHERE MaKH = @KH;",
                CommandType.Text,
                new SqlParameter("@Ten", tenKH.Trim()),
                new SqlParameter("@DC", string.IsNullOrWhiteSpace(diaChi) ? DBNull.Value : diaChi.Trim()),
                new SqlParameter("@CCCD", string.IsNullOrWhiteSpace(cccd) ? DBNull.Value : cccd.Trim()),
                new SqlParameter("@HC", string.IsNullOrWhiteSpace(hoChieu) ? DBNull.Value : hoChieu.Trim().ToUpperInvariant()),
                new SqlParameter("@HanHC", hanHoChieu.HasValue ? hanHoChieu.Value.Date : DBNull.Value),
                new SqlParameter("@QT", string.IsNullOrWhiteSpace(quocTich) ? DBNull.Value : quocTich.Trim()),
                new SqlParameter("@KH", maKH));

        public void AddSavedPassenger(string maKH, string gioiTinh, string tenHanhKhach, string loaiHanhKhach, DateTime ngaySinh, string loaiGiayTo, string soGiayTo, DateTime? hanHoChieu, string? quocTich) =>
            DatabaseHelper.ExecuteNonQuery(@"
                INSERT INTO dbo.HanhKhachLuuSan (MaKH, GioiTinh, TenHanhKhach, LoaiHanhKhach, NgaySinh, LoaiGiayTo, SoGiayTo, HanHoChieu, QuocTich)
                VALUES (@KH, @GT, @Ten, @Loai, @NS, @LGT, @SGT, @Han, @QT);",
                CommandType.Text,
                new SqlParameter("@KH", maKH),
                new SqlParameter("@GT", gioiTinh),
                new SqlParameter("@Ten", tenHanhKhach.Trim().ToUpperInvariant()),
                new SqlParameter("@Loai", loaiHanhKhach),
                new SqlParameter("@NS", ngaySinh.Date),
                new SqlParameter("@LGT", loaiGiayTo),
                new SqlParameter("@SGT", soGiayTo.Trim().ToUpperInvariant()),
                new SqlParameter("@Han", hanHoChieu.HasValue ? hanHoChieu.Value.Date : DBNull.Value),
                new SqlParameter("@QT", string.IsNullOrWhiteSpace(quocTich) ? "Việt Nam" : quocTich.Trim()));

        public void DeleteSavedPassenger(string maKH, int id) =>
            DatabaseHelper.ExecuteNonQuery("DELETE FROM dbo.HanhKhachLuuSan WHERE MaHKLuu = @Id AND MaKH = @KH;",
                CommandType.Text, new SqlParameter("@Id", id), new SqlParameter("@KH", maKH));

        public DataTable GetSavedPassengersByName(string maKH) =>
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.HanhKhachLuuSan WHERE MaKH = @KH ORDER BY TenHanhKhach;",
                CommandType.Text, new SqlParameter("@KH", maKH));

        public void AddPriceAlert(string maKH, string maSanBayDi, string maSanBayDen, DateTime ngayBay, decimal giaMucTieu) =>
            DatabaseHelper.ExecuteNonQuery(@"
                INSERT INTO dbo.TheoDoiGia (MaKH, MaSanBayDi, MaSanBayDen, NgayBay, GiaMucTieu)
                VALUES (@KH, @Di, @Den, @Ngay, @Gia);",
                CommandType.Text,
                new SqlParameter("@KH", maKH),
                new SqlParameter("@Di", maSanBayDi.Trim().ToUpperInvariant()),
                new SqlParameter("@Den", maSanBayDen.Trim().ToUpperInvariant()),
                new SqlParameter("@Ngay", ngayBay.Date),
                new SqlParameter("@Gia", giaMucTieu));

        public DataTable GetCalendarLegs(string maDatCho) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT DISTINCT MaChuyenBay, MaSanBayDi, ThanhPhoDi, MaSanBayDen, ThanhPhoDen, NgayGioBay, NgayGioDenDK
                FROM dbo.vw_ChiTietVeVaHanhKhach
                WHERE MaDatCho = @PNR AND TrangThaiVe NOT IN (N'Đã hủy', N'Đã đổi');",
                CommandType.Text, new SqlParameter("@PNR", maDatCho.Trim().ToUpperInvariant()));
    }
}
