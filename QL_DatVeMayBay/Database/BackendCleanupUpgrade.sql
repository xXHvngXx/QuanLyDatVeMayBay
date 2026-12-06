-- Chạy trên CSDL QL_DatVeMayBay hiện hữu để áp dụng cấu hình thuế phí và chặn đổi ghế sau khởi hành.
USE QL_DatVeMayBay;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CauHinhHeThong WHERE MaCauHinh = 'PHI_DOI_VE')
    INSERT dbo.CauHinhHeThong (MaCauHinh, GiaTri, MoTa)
    VALUES ('PHI_DOI_VE', N'150000', N'Phí đổi vé cố định mọi hạng (VNĐ)');
GO

CREATE OR ALTER FUNCTION dbo.fn_LayThuePhi(@LoaiHanhKhach nvarchar(30), @QuocTe bit)
RETURNS money
AS
BEGIN
    RETURN (SELECT TOP (1) SoTien FROM dbo.CauHinhThuePhi
        WHERE Loai = CASE WHEN @QuocTe = 1 THEN 'QUOC_TE' ELSE 'NOI_DIA' END
          AND DoiTuong = @LoaiHanhKhach AND TrangThai = 1
          AND TuNgay <= CAST(GETDATE() AS date) AND (DenNgay IS NULL OR DenNgay >= CAST(GETDATE() AS date))
        ORDER BY TuNgay DESC, MaCauHinh DESC);
END;
GO

CREATE OR ALTER VIEW dbo.vw_DanhSachChuyenBayChiTiet AS
SELECT
    cb.MaChuyenBay,
    hhk.MaHang,
    hhk.TenHang AS TenHangHangKhong,
    hhk.Logo,
    mb.MaMayBay,
    mb.TenMayBay,
    tb.MaTuyenBay,
    sbDi.MaSanBay  AS MaSanBayDi,
    sbDi.TenSanBay AS TenSanBayDi,
    sbDi.ThanhPho  AS ThanhPhoDi,
    sbDi.QuocGia   AS QuocGiaDi,
    sbDen.MaSanBay  AS MaSanBayDen,
    sbDen.TenSanBay AS TenSanBayDen,
    sbDen.ThanhPho  AS ThanhPhoDen,
    sbDen.QuocGia   AS QuocGiaDen,
    CAST(CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS bit) AS LaTuyenQuocTe,
    sbDen.HinhAnhUrl AS HinhAnhDiemDen,
    ISNULL(sbDen.HinhAnhBannerUrl, sbDen.HinhAnhUrl) AS HinhAnhBannerUrl,
    sbDen.MoTaDiemDen,
    cb.NgayGioBay,
    cb.NgayGioDenDK,
    cb.ThoiGianBay,
    cb.GiaVeCoBan,
    CAST(cb.GiaVeCoBan + dbo.fn_LayThuePhi(N'Người lớn',
        CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END) AS money) AS GiaHienThiTu,
    cb.SoGheTrong,
    mb.TongSoGhe,
    cb.TrangThai AS TrangThaiChuyenBay,
    cb.NhaGaDi,
    cb.NhaGaDen,
    cb.QuayCheckIn,
    cb.CongRaTau,
    cb.BangChuyenHanhLy,
    cb.GioCatCanhThucTe,
    cb.GioHaCanhThucTe,
    cb.SoPhutTre,
    cb.LyDoHoanHuy,
    cb.ThongBaoCongKhai,
    cb.DongBanTruocPhut,
    cb.HanhLyXachTayKg,
    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.ChiTietChuyenBay ct WHERE ct.MaChuyenBay = cb.MaChuyenBay) THEN 1 ELSE 0 END AS int) AS LaChuyenQuaCanh,
    ISNULL((
        SELECT STRING_AGG(CONVERT(nvarchar(max), sbTG.ThanhPho + N' (' + sbTG.MaSanBay + N' - dừng ' +
            CONVERT(nvarchar(10), ct.ThoiGianDung) + N' phút)'), N' · ') WITHIN GROUP (ORDER BY ct.ThuTuDung)
        FROM dbo.ChiTietChuyenBay ct
        JOIN dbo.SanBay sbTG ON ct.MaSanBayTG = sbTG.MaSanBay
        WHERE ct.MaChuyenBay = cb.MaChuyenBay
    ), N'Bay thẳng') AS ThongTinQuaCanh
FROM dbo.ChuyenBay cb
JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
JOIN dbo.SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
JOIN dbo.SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay
JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
JOIN dbo.HangHangKhong hhk ON mb.MaHang = hhk.MaHang;
GO

CREATE OR ALTER PROCEDURE dbo.sp_DoiGheSauDatVe
    @MaVe varchar(25),
    @MaGheMoi int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        IF EXISTS (SELECT 1 FROM dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
            JOIN dbo.ChuyenBay cb WITH (UPDLOCK, HOLDLOCK) ON cb.MaChuyenBay = v.MaChuyenBay
            WHERE v.MaVe = @MaVe AND (cb.NgayGioBay <= GETDATE() OR cb.TrangThai IN (N'Đã cất cánh', N'Đã hạ cánh')))
            THROW 51021, N'Chuyến bay đã khởi hành', 1;
        DECLARE @MaChuyenBay varchar(20), @MaGheCu int, @MaHang varchar(10), @MaMayBay varchar(15);
        SELECT @MaChuyenBay = v.MaChuyenBay, @MaGheCu = v.MaGhe, @MaHang = v.MaHangGhe, @MaMayBay = cb.MaMayBay
        FROM dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
        JOIN dbo.ChuyenBay cb WITH (UPDLOCK, HOLDLOCK) ON cb.MaChuyenBay = v.MaChuyenBay
        WHERE v.MaVe = @MaVe AND v.TrangThai = N'Đã xuất vé' AND v.LoaiHanhKhach <> N'Em bé'
          AND cb.NgayGioBay > GETDATE()
          AND cb.TrangThai NOT IN (N'Đã đóng cửa',N'Đã cất cánh',N'Đã hạ cánh',N'Đã hủy');
        IF @MaChuyenBay IS NULL
            THROW 51021, N'Vé không còn đủ điều kiện đổi ghế trước check-in.', 1;
        IF @MaGheCu = @MaGheMoi
            THROW 51022, N'Vui lòng chọn ghế khác ghế hiện tại.', 1;
        IF NOT EXISTS (SELECT 1 FROM dbo.GheNgoi WHERE MaGhe = @MaGheMoi AND MaMayBay = @MaMayBay
            AND TrangThai = 1 AND (MaHangGhe = @MaHang OR (@MaHang IN ('BUS','FIR') AND MaHangGhe IN ('BUS','FIR'))))
            THROW 51023, N'Ghế mới phải thuộc cùng khoang trên tàu bay này.', 1;
        IF EXISTS (SELECT 1 FROM dbo.VeMayBay WITH (UPDLOCK, HOLDLOCK)
            WHERE MaChuyenBay = @MaChuyenBay AND MaGhe = @MaGheMoi
              AND TrangThai IN (N'Đã đặt chỗ',N'Đã xuất vé',N'Đã Check-in'))
           OR EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe WHERE MaChuyenBayMoi = @MaChuyenBay AND MaGheMoi = @MaGheMoi)
            THROW 51024, N'Ghế vừa được giữ hoặc bán. Vui lòng chọn ghế khác.', 1;
        UPDATE dbo.VeMayBay SET MaGhe = @MaGheMoi WHERE MaVe = @MaVe;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH
END;
GO
