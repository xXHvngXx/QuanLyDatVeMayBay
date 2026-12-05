-- ====================================================================================================
-- MIGRATION V3_004 (WS5): HỆ THỐNG CHAT HỖ TRỢ TRỰC TUYẾN REALTIME (MỖI KHÁCH ĐÚNG 1 PHÒNG UNIQUE)
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. BẢNG PhongChat (UNIQUE(MaKH) ĐẢM BẢO MỖI KHÁCH ĐÚNG 1 HỘP CHAT RIÊNG)
IF OBJECT_ID('dbo.PhongChat', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PhongChat
    (
        MaPhong          int IDENTITY(1,1) NOT NULL,
        MaKH             varchar(10)       NOT NULL,
        TrangThai        nvarchar(30)      NOT NULL DEFAULT N'Mới'
                         CHECK (TrangThai IN (N'Mới', N'Đang xử lý', N'Chờ khách', N'Đã giải quyết')),
        MaNVPhuTrach     varchar(10)       NULL,
        ChuDe            nvarchar(80)      NULL,
        MaDatChoLienQuan varchar(15)       NULL,
        NgayTao          datetime          NOT NULL DEFAULT GETDATE(),
        TinNhanCuoiLuc   datetime          NULL,
        TinNhanCuoiNoiDung nvarchar(300)   NULL,
        SoChuaDocKH      int               NOT NULL DEFAULT 0,
        SoChuaDocNV      int               NOT NULL DEFAULT 0,
        DanhGiaSao       int               NULL CHECK (DanhGiaSao BETWEEN 1 AND 5),
        NhanXet          nvarchar(500)     NULL,
        PhanHoiDauTienLuc datetime         NULL,
        CONSTRAINT PK_PhongChat PRIMARY KEY (MaPhong),
        CONSTRAINT UQ_PhongChat_MaKH UNIQUE (MaKH),
        CONSTRAINT FK_PhongChat_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH),
        CONSTRAINT FK_PhongChat_NV FOREIGN KEY (MaNVPhuTrach) REFERENCES dbo.NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_PhongChat_Staff ON dbo.PhongChat (MaNVPhuTrach, TrangThai, TinNhanCuoiLuc DESC);
END
GO

-- 2. BẢNG TinNhanChat
IF OBJECT_ID('dbo.TinNhanChat', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TinNhanChat
    (
        MaTin         bigint IDENTITY(1,1) NOT NULL,
        MaPhong       int                  NOT NULL,
        NguoiGuiLoai  varchar(15)          NOT NULL CHECK (NguoiGuiLoai IN ('KH', 'NV', 'HE_THONG')),
        MaNguoiGui    varchar(20)          NULL,
        TenNguoiGui   nvarchar(100)        NULL,
        NoiDung       nvarchar(2000)       NOT NULL,
        TepDinhKemUrl nvarchar(300)        NULL,
        LoaiTep       varchar(30)          NULL,
        NgayGui       datetime             NOT NULL DEFAULT GETDATE(),
        DaXem         bit                  NOT NULL DEFAULT 0,
        NgayXem       datetime             NULL,
        DaThuHoi      bit                  NOT NULL DEFAULT 0,
        CONSTRAINT PK_TinNhanChat PRIMARY KEY (MaTin),
        CONSTRAINT FK_TinNhanChat_Phong FOREIGN KEY (MaPhong) REFERENCES dbo.PhongChat(MaPhong) ON DELETE CASCADE
    );
    CREATE NONCLUSTERED INDEX IX_TinNhanChat_Phong_Tin ON dbo.TinNhanChat (MaPhong, MaTin DESC);
END
GO

-- 3. BẢNG MauTraLoiNhanh (TIN NHẮN MẪU CSKH)
IF OBJECT_ID('dbo.MauTraLoiNhanh', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MauTraLoiNhanh
    (
        MaMau     int IDENTITY(1,1) NOT NULL,
        TieuDe    nvarchar(100)     NOT NULL,
        NoiDung   nvarchar(1000)    NOT NULL,
        MaVaiTro  int               NULL,
        TrangThai bit               NOT NULL DEFAULT 1,
        CONSTRAINT PK_MauTraLoiNhanh PRIMARY KEY (MaMau)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.MauTraLoiNhanh)
BEGIN
    INSERT INTO dbo.MauTraLoiNhanh (TieuDe, NoiDung, MaVaiTro, TrangThai) VALUES
    (N'Lời chào tiêu chuẩn',     N'Xin chào Quý khách! Em là chuyên viên CSKH SkyVN Air. Em đã tiếp nhận yêu cầu của mình và sẽ kiểm tra hỗ trợ ngay ạ.', 4, 1),
    (N'Hỏi mã PNR & giấy tờ',    N'Để em kiểm tra nhanh hồ sơ đặt chỗ, Quý khách vui lòng cung cấp giúp em Mã đặt chỗ (PNR) hoặc số điện thoại đặt vé ạ.', 4, 1),
    (N'Chính sách hủy vé 72h',   N'Theo quy định SkyVN Air: Hủy vé trước giờ bay >72 giờ được hoàn theo mức gói giá (mặc định 80%), từ 0–72 giờ hoàn 50%. Trường hợp chuyến bay bị hãng hoãn/hủy được hỗ trợ đổi/hoàn miễn phí 100%.', 4, 1),
    (N'Hướng dẫn xuất VAT 72h',  N'Quý khách có thể gửi yêu cầu xuất hóa đơn VAT trong vòng 72 giờ kể từ thời điểm thanh toán tại mục Tra cứu PNR → Xuất VAT Cá nhân/Doanh nghiệp.', 4, 1),
    (N'Kiểm tra minh chứng CK',  N'Em đã nhận được thông tin thanh toán của Quý khách và đã chuyển sang bộ phận Thu ngân kiểm tra đối soát ưu tiên. Kết quả sẽ có thông báo ngay khi hoàn tất ạ!', 4, 1),
    (N'Kết thúc phiên hỗ trợ',   N'Cảm ơn Quý khách đã liên hệ SkyVN Air! Nếu cần hỗ trợ thêm, Quý khách chỉ cần nhắn lại ngay tại hộp thư này. Kính chúc Quý khách có chuyến bay tốt đẹp!', 4, 1);
END
GO

-- 4. STORED PROCEDURE TẠO/LẤY PHÒNG CHAT IDEMPOTENT (CHỐNG TẠO TRÙNG KHI 2 TAB MỞ CÙNG LÚC)
CREATE OR ALTER PROCEDURE dbo.sp_GetOrCreatePhongChat
    @MaKH varchar(10),
    @ChuDe nvarchar(80) = NULL,
    @MaDatCho varchar(15) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @MaPhong int;
        DECLARE @IsNew bit = 0;

        SELECT @MaPhong = MaPhong
        FROM dbo.PhongChat WITH (UPDLOCK, HOLDLOCK)
        WHERE MaKH = @MaKH;

        IF @MaPhong IS NULL
        BEGIN
            INSERT INTO dbo.PhongChat (MaKH, TrangThai, ChuDe, MaDatChoLienQuan, NgayTao, TinNhanCuoiLuc)
            VALUES (@MaKH, N'Mới', @ChuDe, @MaDatCho, GETDATE(), GETDATE());
            SET @MaPhong = SCOPE_IDENTITY();
            SET @IsNew = 1;
        END
        ELSE
        BEGIN
            UPDATE dbo.PhongChat
            SET ChuDe = COALESCE(NULLIF(@ChuDe, N''), ChuDe),
                MaDatChoLienQuan = COALESCE(NULLIF(@MaDatCho, ''), MaDatChoLienQuan)
            WHERE MaPhong = @MaPhong;
        END

        COMMIT TRANSACTION;
        SELECT p.*, @IsNew AS IsNewRoom, ISNULL(nv.TenNV, N'') AS TenNVPhuTrach
        FROM dbo.PhongChat p
        LEFT JOIN dbo.NhanVien nv ON p.MaNVPhuTrach = nv.MaNV
        WHERE p.MaPhong = @MaPhong;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        -- Trường hợp race cực hiếm vẫn trả về phòng duy nhất
        SELECT p.*, CAST(0 AS bit) AS IsNewRoom, ISNULL(nv.TenNV, N'') AS TenNVPhuTrach
        FROM dbo.PhongChat p
        LEFT JOIN dbo.NhanVien nv ON p.MaNVPhuTrach = nv.MaNV
        WHERE p.MaKH = @MaKH;
    END CATCH
END;
GO

PRINT N'Migration V3_004 (WS5) hoàn tất thành công!';
GO
