-- ====================================================================================================
-- MIGRATION V3_002 (WS2): QUẢN LÝ CHUYẾN BAY, VẬN HÀNH, GÓI GIÁ (FARE FAMILY), SỰ CỐ CHUYẾN BAY
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. MỞ RỘNG BẢNG ChuyenBay VỚI THUỘC TÍNH VẬN HÀNH THỰC TẾ
IF COL_LENGTH('ChuyenBay', 'NhaGaDi') IS NULL          ALTER TABLE dbo.ChuyenBay ADD NhaGaDi nvarchar(20) NOT NULL CONSTRAINT DF_CB_NhaGaDi DEFAULT N'T1';
IF COL_LENGTH('ChuyenBay', 'NhaGaDen') IS NULL         ALTER TABLE dbo.ChuyenBay ADD NhaGaDen nvarchar(20) NOT NULL CONSTRAINT DF_CB_NhaGaDen DEFAULT N'T1';
IF COL_LENGTH('ChuyenBay', 'QuayCheckIn') IS NULL      ALTER TABLE dbo.ChuyenBay ADD QuayCheckIn nvarchar(30) NULL;
IF COL_LENGTH('ChuyenBay', 'CongRaTau') IS NULL        ALTER TABLE dbo.ChuyenBay ADD CongRaTau nvarchar(20) NULL;
IF COL_LENGTH('ChuyenBay', 'BangChuyenHanhLy') IS NULL ALTER TABLE dbo.ChuyenBay ADD BangChuyenHanhLy nvarchar(20) NULL;
IF COL_LENGTH('ChuyenBay', 'GioCatCanhThucTe') IS NULL ALTER TABLE dbo.ChuyenBay ADD GioCatCanhThucTe datetime NULL;
IF COL_LENGTH('ChuyenBay', 'GioHaCanhThucTe') IS NULL  ALTER TABLE dbo.ChuyenBay ADD GioHaCanhThucTe datetime NULL;
IF COL_LENGTH('ChuyenBay', 'SoPhutTre') IS NULL        ALTER TABLE dbo.ChuyenBay ADD SoPhutTre int NOT NULL CONSTRAINT DF_CB_SoPhutTre DEFAULT 0;
IF COL_LENGTH('ChuyenBay', 'LyDoHoanHuy') IS NULL      ALTER TABLE dbo.ChuyenBay ADD LyDoHoanHuy nvarchar(300) NULL;
IF COL_LENGTH('ChuyenBay', 'ThongBaoCongKhai') IS NULL ALTER TABLE dbo.ChuyenBay ADD ThongBaoCongKhai nvarchar(500) NULL;
IF COL_LENGTH('ChuyenBay', 'DongBanTruocPhut') IS NULL ALTER TABLE dbo.ChuyenBay ADD DongBanTruocPhut int NOT NULL CONSTRAINT DF_CB_DongBan DEFAULT 60;
IF COL_LENGTH('ChuyenBay', 'HanhLyXachTayKg') IS NULL  ALTER TABLE dbo.ChuyenBay ADD HanhLyXachTayKg int NOT NULL CONSTRAINT DF_CB_HLXT DEFAULT 7;
GO

-- Nới lỏng CHECK constraint TrangThai trên ChuyenBay để hỗ trợ đủ vòng đời vận hành
DECLARE @chkName nvarchar(128);
SELECT @chkName = cc.name
FROM sys.check_constraints cc
JOIN sys.columns col ON cc.parent_object_id = col.object_id AND cc.parent_column_id = col.column_id
WHERE cc.parent_object_id = OBJECT_ID('dbo.ChuyenBay') AND col.name = 'TrangThai';

IF @chkName IS NOT NULL
BEGIN
    EXEC('ALTER TABLE dbo.ChuyenBay DROP CONSTRAINT [' + @chkName + ']');
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CHK_ChuyenBay_TrangThai_V3')
BEGIN
    ALTER TABLE dbo.ChuyenBay ADD CONSTRAINT CHK_ChuyenBay_TrangThai_V3
    CHECK (TrangThai IN (
        N'Đang mở bán', N'Hết vé', N'Mở check-in', N'Đóng check-in',
        N'Đang lên tàu', N'Đã đóng cửa', N'Đã cất cánh', N'Đã hạ cánh',
        N'Hoãn chuyến', N'Đã hủy', N'Đổi giờ'
    ));
END
GO

-- Điền dữ liệu nhà ga/quầy/cổng mặc định cho chuyến chưa có
UPDATE dbo.ChuyenBay
SET QuayCheckIn = ISNULL(QuayCheckIn, N'C01–C06'),
    CongRaTau = ISNULL(CongRaTau, N'G' + CAST(10 + (ABS(CHECKSUM(MaChuyenBay)) % 15) AS nvarchar(5))),
    BangChuyenHanhLy = ISNULL(BangChuyenHanhLy, N'B' + CAST(1 + (ABS(CHECKSUM(MaChuyenBay)) % 6) AS nvarchar(5)))
WHERE QuayCheckIn IS NULL OR CongRaTau IS NULL;
GO

-- 2. BẢNG LichSuTrangThaiChuyenBay
IF OBJECT_ID('dbo.LichSuTrangThaiChuyenBay', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.LichSuTrangThaiChuyenBay
    (
        MaLichSu      int IDENTITY(1,1) NOT NULL,
        MaChuyenBay   varchar(20)       NOT NULL,
        TrangThaiCu   nvarchar(30)      NULL,
        TrangThaiMoi  nvarchar(30)      NOT NULL,
        MaNVThucHien  varchar(10)       NULL,
        LyDo          nvarchar(400)     NULL,
        NgayCapNhat   datetime          NOT NULL DEFAULT GETDATE(),
        CONSTRAINT PK_LichSuTrangThaiCB PRIMARY KEY (MaLichSu),
        CONSTRAINT FK_LSTTCB_CB FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay),
        CONSTRAINT FK_LSTTCB_NV FOREIGN KEY (MaNVThucHien) REFERENCES dbo.NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_LSTTCB_CB ON dbo.LichSuTrangThaiChuyenBay (MaChuyenBay, NgayCapNhat DESC);
END
GO

-- 3. BẢNG GoiGia (FARE FAMILY)
IF OBJECT_ID('dbo.GoiGia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.GoiGia
    (
        MaGoi              varchar(20)   NOT NULL,
        TenGoi             nvarchar(80)  NOT NULL,
        MaHangGhe          varchar(10)   NOT NULL,
        HanhLyXachTayKg    int           NOT NULL DEFAULT 7,
        HanhLyKyGuiKg      int           NOT NULL DEFAULT 0,
        ChoPhepDoi         bit           NOT NULL DEFAULT 1,
        PhiDoi             money         NOT NULL DEFAULT 350000,
        ChoPhepHoan        bit           NOT NULL DEFAULT 1,
        PhanTramHoanToiDa  decimal(5,2)  NOT NULL DEFAULT 80.00,
        DuocChonGheMienPhi bit           NOT NULL DEFAULT 0,
        DuocUuTienCheckIn  bit           NOT NULL DEFAULT 0,
        HeSoGia            decimal(4,2)  NOT NULL DEFAULT 1.00,
        MoTa               nvarchar(300) NULL,
        TrangThai          bit           NOT NULL DEFAULT 1,
        CONSTRAINT PK_GoiGia PRIMARY KEY (MaGoi),
        CONSTRAINT FK_GoiGia_HangGhe FOREIGN KEY (MaHangGhe) REFERENCES dbo.HangGhe(MaHangGhe)
    );
END
GO

MERGE dbo.GoiGia AS t
USING (VALUES
    ('ECO_SAVER', N'Phổ thông Tiết kiệm',  'ECO', 7,  0,  1, 450000, 0,  0.00, 0, 0, 1.00, N'Giá siêu tiết kiệm, hành lý xách tay 7kg, đổi chuyến có phí, không hoàn vé (trừ sự cố hãng).'),
    ('ECO_STD',   N'Phổ thông Tiêu chuẩn', 'ECO', 7,  20, 1, 350000, 1, 80.00, 0, 0, 1.18, N'Gồm 20kg ký gửi, đổi chuyến phí 350k, hoàn đến 80% khi báo trước >72h.'),
    ('ECO_FLEX',  N'Phổ thông Linh hoạt',  'ECO', 10, 30, 1, 0,      1, 90.00, 1, 1, 1.40, N'Miễn phí đổi chuyến, miễn phí chọn ghế, 30kg ký gửi, hoàn đến 90% trước >72h.'),
    ('BUS_STD',   N'Thương gia Tiêu chuẩn','BUS', 12, 32, 1, 0,      1, 95.00, 1, 1, 2.00, N'Khoang Thương gia, phòng chờ VIP Lotus, ưu tiên check-in, 32kg ký gửi, miễn phí đổi.'),
    ('FIR_VIP',   N'Hạng Nhất Đẳng cấp',   'FIR', 14, 40, 1, 0,      1, 100.00,1, 1, 3.50, N'Khoang riêng cao cấp, 40kg ký gửi, xe đưa đón sân đỗ, hoàn/đổi linh hoạt miễn phí.')
) AS s(MaGoi, TenGoi, MaHangGhe, HLXT, HLKG, Doi, PhiDoi, Hoan, PTHoan, ChonGhe, UuTien, HeSo, MoTa)
ON t.MaGoi = s.MaGoi
WHEN NOT MATCHED THEN
    INSERT (MaGoi, TenGoi, MaHangGhe, HanhLyXachTayKg, HanhLyKyGuiKg, ChoPhepDoi, PhiDoi, ChoPhepHoan, PhanTramHoanToiDa, DuocChonGheMienPhi, DuocUuTienCheckIn, HeSoGia, MoTa, TrangThai)
    VALUES (s.MaGoi, s.TenGoi, s.MaHangGhe, s.HLXT, s.HLKG, s.Doi, s.PhiDoi, s.Hoan, s.PTHoan, s.ChonGhe, s.UuTien, s.HeSo, s.MoTa, 1);
GO

IF COL_LENGTH('VeMayBay', 'MaGoiGia') IS NULL
BEGIN
    ALTER TABLE dbo.VeMayBay ADD MaGoiGia varchar(20) NULL;
    ALTER TABLE dbo.VeMayBay ADD CONSTRAINT FK_VeMayBay_GoiGia FOREIGN KEY (MaGoiGia) REFERENCES dbo.GoiGia(MaGoi);
END
GO

-- Cập nhật hàm fn_TinhTienHoanTraHuyVe đọc theo Gói giá + Luật 72h
CREATE OR ALTER FUNCTION dbo.fn_TinhTienHoanTraHuyVe (@MaVe varchar(25))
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
        DECLARE @GioConLai decimal(10,2) = DATEDIFF(MINUTE, GETDATE(), @NgayGioBay) / 60.0;
        DECLARE @PhanTram decimal(5,2) = CASE
            WHEN @ChoHoan = 0 THEN 0.00
            WHEN @GioConLai > 72.0 THEN @MaxHoan
            WHEN @GioConLai > 0    THEN ROUND(@MaxHoan * 0.625, 0) -- mặc định 80% -> 50%
            ELSE 0.00
        END;
        DECLARE @TienHoan money = ROUND(@GiaVe * (@PhanTram / 100.0), -3);
        DECLARE @Phat money = @GiaVe - @TienHoan;
        INSERT INTO @KetQua VALUES (@GiaVe, @GioConLai, @PhanTram, @TienHoan, @Phat);
    END
    RETURN;
END;
GO

-- 4. BẢNG SuCoChuyenBay & KhachBiAnhHuong (QUY TRÌNH HOÃN/HỦY/ĐỔI GIỜ)
IF OBJECT_ID('dbo.SuCoChuyenBay', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SuCoChuyenBay
    (
        MaSuCo      int IDENTITY(1,1) NOT NULL,
        MaChuyenBay varchar(20)       NOT NULL,
        LoaiSuCo    nvarchar(30)      NOT NULL CHECK (LoaiSuCo IN (N'Hoãn chuyến', N'Đã hủy', N'Đổi giờ')),
        GioBayCu    datetime          NOT NULL,
        GioBayMoi   datetime          NULL,
        SoPhutTre   int               NOT NULL DEFAULT 0,
        LyDo        nvarchar(400)     NOT NULL,
        MaNVTao     varchar(10)       NOT NULL,
        NgayTao     datetime          NOT NULL DEFAULT GETDATE(),
        TrangThai   nvarchar(30)      NOT NULL DEFAULT N'Đang xử lý'
                    CHECK (TrangThai IN (N'Đang xử lý', N'Đã thông báo', N'Đã hoàn tất')),
        CONSTRAINT PK_SuCoChuyenBay PRIMARY KEY (MaSuCo),
        CONSTRAINT FK_SuCo_CB FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay),
        CONSTRAINT FK_SuCo_NV FOREIGN KEY (MaNVTao) REFERENCES dbo.NhanVien(MaNV)
    );
END
GO

IF OBJECT_ID('dbo.KhachBiAnhHuong', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.KhachBiAnhHuong
    (
        MaAnhHuong       int IDENTITY(1,1) NOT NULL,
        MaSuCo           int               NOT NULL,
        MaVe             varchar(25)       NOT NULL,
        MaDatCho         varchar(15)       NOT NULL,
        MaKH             varchar(10)       NOT NULL,
        PhuongAnChon     nvarchar(40)      NOT NULL DEFAULT N'Chờ khách chọn'
                         CHECK (PhuongAnChon IN (N'Chờ khách chọn', N'Giữ nguyên giờ mới', N'Đổi chuyến miễn phí', N'Hoàn 100% không phí')),
        TrangThai        nvarchar(30)      NOT NULL DEFAULT N'Đã thông báo'
                         CHECK (TrangThai IN (N'Đã thông báo', N'Đang hỗ trợ', N'Đã xử lý')),
        MaYeuCauLienQuan int               NULL,
        MaNVHoTro        varchar(10)       NULL,
        NgayChon         datetime          NULL,
        GhiChu           nvarchar(300)     NULL,
        CONSTRAINT PK_KhachBiAnhHuong PRIMARY KEY (MaAnhHuong),
        CONSTRAINT FK_KBAH_SuCo FOREIGN KEY (MaSuCo) REFERENCES dbo.SuCoChuyenBay(MaSuCo) ON DELETE CASCADE,
        CONSTRAINT FK_KBAH_Ve   FOREIGN KEY (MaVe)   REFERENCES dbo.VeMayBay(MaVe),
        CONSTRAINT FK_KBAH_NV   FOREIGN KEY (MaNVHoTro) REFERENCES dbo.NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_KBAH_SuCo ON dbo.KhachBiAnhHuong (MaSuCo, TrangThai);
END
GO

-- Cập nhật View vw_DanhSachChuyenBayChiTiet để đọc thuế phí từ CauHinhThuePhi & trả thêm cột vận hành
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
    CAST(cb.GiaVeCoBan + ISNULL((
        SELECT TOP 1 tp.SoTien FROM dbo.CauHinhThuePhi tp
        WHERE tp.Loai = CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' THEN 'QUOC_TE' ELSE 'NOI_DIA' END
          AND tp.DoiTuong = N'Người lớn' AND tp.TrangThai = 1
        ORDER BY tp.TuNgay DESC
    ), CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' THEN 550000 ELSE 220000 END) AS money) AS GiaHienThiTu,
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
        SELECT TOP 1 sbTG.ThanhPho + N' (' + sbTG.MaSanBay + N' - dừng ' + CAST(ct.ThoiGianDung AS nvarchar(10)) + N' phút)'
        FROM dbo.ChiTietChuyenBay ct
        JOIN dbo.SanBay sbTG ON ct.MaSanBayTG = sbTG.MaSanBay
        WHERE ct.MaChuyenBay = cb.MaChuyenBay
        ORDER BY ct.ThuTuDung ASC
    ), N'Bay thẳng') AS ThongTinQuaCanh
FROM dbo.ChuyenBay cb
JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
JOIN dbo.SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
JOIN dbo.SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay
JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
JOIN dbo.HangHangKhong hhk ON mb.MaHang = hhk.MaHang;
GO

PRINT N'Migration V3_002 (WS2) hoàn tất thành công!';
GO
