-- ============================================================================
-- Patch_02_HoanVe72h.sql (Idempotent)
-- Cập nhật hàm dbo.fn_TinhTienHoanTaiThoiDiem để mốc đúng 72 giờ trước giờ bay
-- (DATEADD(HOUR, 72, @Now)) được hoàn 80% (>= 72h), khớp 100% với Word, README
-- và trang Chính sách hoàn hủy (/ChinhSach/HoanHuy).
-- KHÔNG thay đổi bất kỳ bảng, cột, khóa, view hay stored procedure nào.
-- ============================================================================
USE QL_DatVeMayBay;
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER FUNCTION dbo.fn_TinhTienHoanTaiThoiDiem (@MaVe varchar(25), @Now datetime)
RETURNS @KetQua TABLE
(
    GiaVeGoc     money,
    GioConLai    decimal(10,2),
    PhanTramHoan decimal(5,2),
    SoTienHoan   money,
    PhiPhat      money
)
AS
BEGIN
    DECLARE @GiaVe money, @NgayGioBay datetime, @MaGoi varchar(20), @ChoHoan bit = 1, @MaxHoan decimal(5,2) = 80.00;
    SELECT @GiaVe = v.GiaVe, @NgayGioBay = cb.NgayGioBay, @MaGoi = v.MaGoiGia
    FROM dbo.VeMayBay v
    JOIN dbo.ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
    WHERE v.MaVe = @MaVe;

    IF @MaGoi IS NOT NULL
    BEGIN
        SELECT @ChoHoan = ChoPhepHoan, @MaxHoan = PhanTramHoanToiDa
        FROM dbo.GoiGia WHERE MaGoi = @MaGoi;
    END

    IF @GiaVe IS NOT NULL
    BEGIN
        DECLARE @GioConLai decimal(10,2) = DATEDIFF(SECOND, @Now, @NgayGioBay) / 3600.0;
        DECLARE @MucChuan decimal(5,2) = CASE
            WHEN @ChoHoan = 0 THEN 0.00
            WHEN @NgayGioBay >= DATEADD(HOUR, 72, @Now) THEN 80.00
            WHEN @NgayGioBay >= DATEADD(HOUR, 24, @Now) THEN 50.00
            ELSE 0.00
        END;
        DECLARE @PhanTram decimal(5,2) = CASE WHEN @MucChuan > @MaxHoan THEN @MaxHoan ELSE @MucChuan END;
        DECLARE @TienHoan money = ROUND(@GiaVe * (@PhanTram / 100.0), -3);
        DECLARE @Phat money = @GiaVe - @TienHoan;
        INSERT INTO @KetQua VALUES (@GiaVe, @GioConLai, @PhanTram, @TienHoan, @Phat);
    END
    RETURN;
END;
GO
PRINT N'Đã cập nhật dbo.fn_TinhTienHoanTaiThoiDiem (mốc >= 72 giờ hoàn 80%).';
GO
