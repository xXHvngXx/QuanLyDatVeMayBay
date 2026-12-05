-- ====================================================================================================
-- MIGRATION V3_006 (WS6): TRẢI NGHIỆM KHÁCH HÀNG (HÀNH KHÁCH LƯU SẴN, CẢNH BÁO GIÁ, PHẢN HỒI ĐÁNH GIÁ)
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. BẢNG HanhKhachLuuSan (HÀNH KHÁCH THƯỜNG ĐI CỦA TÀI KHOẢN)
IF OBJECT_ID('dbo.HanhKhachLuuSan', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.HanhKhachLuuSan
    (
        MaHKLuu        int IDENTITY(1,1) NOT NULL,
        MaKH           varchar(10)       NOT NULL,
        GioiTinh       nvarchar(10)      NOT NULL DEFAULT N'Nam',
        TenHanhKhach   nvarchar(60)      NOT NULL,
        LoaiHanhKhach  nvarchar(20)      NOT NULL DEFAULT N'Người lớn',
        NgaySinh       date              NOT NULL,
        LoaiGiayTo     nvarchar(30)      NOT NULL DEFAULT N'CCCD',
        SoGiayTo       varchar(30)       NOT NULL,
        HanHoChieu     date              NULL,
        QuocTich       nvarchar(50)      NOT NULL DEFAULT N'Việt Nam',
        NgayTao        datetime          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_HanhKhachLuuSan PRIMARY KEY (MaHKLuu),
        CONSTRAINT FK_HKLS_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH) ON DELETE CASCADE
    );
    CREATE NONCLUSTERED INDEX IX_HKLS_KH ON dbo.HanhKhachLuuSan (MaKH);
END
GO

-- 2. BẢNG TheoDoiGia (CẢNH BÁO GIÁ TUYẾN - NGÀY)
IF OBJECT_ID('dbo.TheoDoiGia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TheoDoiGia
    (
        MaTheoDoi    int IDENTITY(1,1) NOT NULL,
        MaKH         varchar(10)       NOT NULL,
        MaSanBayDi   varchar(10)       NOT NULL,
        MaSanBayDen  varchar(10)       NOT NULL,
        NgayBay      date              NOT NULL,
        GiaMucTieu   money             NOT NULL,
        GiaGanNhat   money             NULL,
        DaThongBao   bit               NOT NULL DEFAULT 0,
        NgayTao      datetime          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_TheoDoiGia PRIMARY KEY (MaTheoDoi),
        CONSTRAINT FK_TDG_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH) ON DELETE CASCADE
    );
END
GO

-- 3. MỞ RỘNG DanhGiaChuyenBay (CHỐNG ĐÁNH GIÁ TRÙNG MỖI VÉ + PHẢN HỒI/ẨN TỪ ADMIN)
IF COL_LENGTH('DanhGiaChuyenBay', 'MaVe') IS NULL          ALTER TABLE dbo.DanhGiaChuyenBay ADD MaVe varchar(25) NULL;
IF COL_LENGTH('DanhGiaChuyenBay', 'PhanHoiAdmin') IS NULL  ALTER TABLE dbo.DanhGiaChuyenBay ADD PhanHoiAdmin nvarchar(500) NULL;
IF COL_LENGTH('DanhGiaChuyenBay', 'MaNVPhanHoi') IS NULL   ALTER TABLE dbo.DanhGiaChuyenBay ADD MaNVPhanHoi varchar(10) NULL;
IF COL_LENGTH('DanhGiaChuyenBay', 'TrangThaiHienThi') IS NULL ALTER TABLE dbo.DanhGiaChuyenBay ADD TrangThaiHienThi bit NOT NULL CONSTRAINT DF_DG_HienThi DEFAULT 1;
GO

-- 4. BẢNG NhacNhoChuyenBayDaGui (TRÁNH GỬI TRÙNG NHẮC LỊCH 24H / 3H)
IF OBJECT_ID('dbo.NhacNhoChuyenBayDaGui', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.NhacNhoChuyenBayDaGui
    (
        MaVe        varchar(25) NOT NULL,
        LoaiNhac    varchar(20) NOT NULL, -- '24H' | '3H'
        NgayGui     datetime    NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_NhacNhoDaGui PRIMARY KEY (MaVe, LoaiNhac)
    );
END
GO

PRINT N'Migration V3_006 (WS6) hoàn tất thành công!';
GO
