using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public sealed record FlightCatalog(
        DataTable SanBays,
        DataTable TuyenBays,
        DataTable Hangs,
        DataTable MayBays,
        DataTable HangGhes,
        DataTable GoiGias,
        DataTable DichVus,
        DataTable ThuePhis,
        DataTable CauHinhs);

    public sealed class FlightCatalogService
    {
        public FlightCatalog GetCatalog() => new(
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.SanBay ORDER BY MaSanBay;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.TuyenBay ORDER BY MaTuyenBay;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.HangHangKhong ORDER BY MaHang;"),
            DatabaseHelper.ExecuteQuery("SELECT mb.*, h.TenHang FROM dbo.MayBay mb JOIN dbo.HangHangKhong h ON mb.MaHang = h.MaHang ORDER BY mb.MaHang, mb.MaMayBay;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.HangGhe ORDER BY HeSoGia;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.GoiGia ORDER BY HeSoGia;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.DichVuBoSung ORDER BY LoaiDV, DonGia;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.CauHinhThuePhi ORDER BY Loai, DoiTuong;"),
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.CauHinhHeThong ORDER BY MaCauHinh;"));

        public void SaveSanBay(string code, string tenSanBay, string thanhPho, string quocGia, string khuVuc, string? moTaDiemDen) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.SanBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaSanBay = s.Ma
                WHEN MATCHED THEN UPDATE SET TenSanBay=@Ten, ThanhPho=@TP, QuocGia=@QG, KhuVuc=@KV, MoTaDiemDen=@MT
                WHEN NOT MATCHED THEN INSERT (MaSanBay, TenSanBay, ThanhPho, QuocGia, KhuVuc, HinhAnhUrl, MoTaDiemDen, TrangThai)
                VALUES (@Ma, @Ten, @TP, @QG, @KV, '/images/destinations/default.svg', @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code),
                new SqlParameter("@Ten", tenSanBay.Trim()),
                new SqlParameter("@TP", thanhPho.Trim()),
                new SqlParameter("@QG", quocGia.Trim()),
                new SqlParameter("@KV", khuVuc.Trim()),
                new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTaDiemDen) ? DBNull.Value : moTaDiemDen.Trim()));

        public void SaveTuyenBay(string maTB, string di, string den, decimal khoangCachKm) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.TuyenBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaTuyenBay = s.Ma
                WHEN MATCHED THEN UPDATE SET KhoangCachKm = @KM
                WHEN NOT MATCHED THEN INSERT (MaTuyenBay, MaSanBayDi, MaSanBayDen, KhoangCachKm) VALUES (@Ma, @Di, @Den, @KM);",
                CommandType.Text, new SqlParameter("@Ma", maTB), new SqlParameter("@Di", di), new SqlParameter("@Den", den), new SqlParameter("@KM", khoangCachKm));

        public void SaveMayBay(string code, string tenMayBay, string maHang, string trangThai) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.MayBay AS t USING (SELECT @Ma AS Ma) AS s ON t.MaMayBay = s.Ma
                WHEN MATCHED THEN UPDATE SET TenMayBay=@Ten, MaHang=@Hang, TrangThai=@TT
                WHEN NOT MATCHED THEN INSERT (MaMayBay, TenMayBay, MaHang, TongSoGhe, TrangThai) VALUES (@Ma, @Ten, @Hang, 60, @TT);",
                CommandType.Text, new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenMayBay.Trim()), new SqlParameter("@Hang", maHang), new SqlParameter("@TT", trangThai));

        public void SaveHeSoHangGhe(string maHangGhe, decimal factor) =>
            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.HangGhe SET HeSoGia = @HeSo WHERE MaHangGhe = @Hang;",
                CommandType.Text, new SqlParameter("@HeSo", factor), new SqlParameter("@Hang", maHangGhe));

        public void SaveGoiGia(string code, string tenGoi, string maHangGhe, int hanhLyXachTayKg, int hanhLyKyGuiKg, bool choPhepDoi, bool choPhepHoan, decimal phanTramHoanToiDa, decimal heSoGia, string? moTa, decimal phiDoi) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.GoiGia AS t USING (SELECT @Ma AS Ma) AS s ON t.MaGoi = s.Ma
                WHEN MATCHED THEN UPDATE SET TenGoi=@Ten, MaHangGhe=@HG, HanhLyXachTayKg=@XT, HanhLyKyGuiKg=@KG, ChoPhepDoi=@Doi, PhiDoi=@PD, ChoPhepHoan=@Hoan, PhanTramHoanToiDa=@PT, HeSoGia=@HS, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaGoi, TenGoi, MaHangGhe, HanhLyXachTayKg, HanhLyKyGuiKg, ChoPhepDoi, PhiDoi, ChoPhepHoan, PhanTramHoanToiDa, HeSoGia, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @HG, @XT, @KG, @Doi, @PD, @Hoan, @PT, @HS, @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenGoi.Trim()), new SqlParameter("@HG", maHangGhe),
                new SqlParameter("@XT", hanhLyXachTayKg), new SqlParameter("@KG", hanhLyKyGuiKg), new SqlParameter("@Doi", choPhepDoi),
                new SqlParameter("@PD", phiDoi), new SqlParameter("@Hoan", choPhepHoan), new SqlParameter("@PT", phanTramHoanToiDa),
                new SqlParameter("@HS", heSoGia), new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));

        public void SaveThuePhi(int maCauHinh, decimal soTien, string? ghiChu) =>
            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.CauHinhThuePhi SET SoTien = @Tien, GhiChu = @GC WHERE MaCauHinh = @Id;",
                CommandType.Text, new SqlParameter("@Tien", soTien), new SqlParameter("@GC", (object?)ghiChu ?? DBNull.Value), new SqlParameter("@Id", maCauHinh));

        public void SaveDichVu(string code, string tenDV, string loaiDV, decimal donGia, int gioiHanGio, string? moTa) =>
            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.DichVuBoSung AS t USING (SELECT @Ma AS Ma) AS s ON t.MaDV = s.Ma
                WHEN MATCHED THEN UPDATE SET TenDV=@Ten, LoaiDV=@Loai, DonGia=@Gia, GioiHanGioTruocBay=@Gio, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaDV, TenDV, LoaiDV, DonGia, GioiHanGioTruocBay, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @Loai, @Gia, @Gio, @MT, 1);",
                CommandType.Text, new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenDV.Trim()), new SqlParameter("@Loai", loaiDV),
                new SqlParameter("@Gia", donGia), new SqlParameter("@Gio", gioiHanGio), new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));
    }
}
