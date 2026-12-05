-- ====================================================================================================
-- MIGRATION V3_005 (WS4): QUY TRÌNH NGHIỆP VỤ NHÂN VIÊN (HỦY/ĐỔI, HOÀN TIỀN, DUYỆT CK, SỬA VÉ, BÁN QUẦY, KẾT CA, VAT, SÂN BAY)
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. MỞ RỘNG YeuCauHuyDoiVe (ĐỦ LUỒNG TIẾP NHẬN → THẨM ĐỊNH → DUYỆT → CHI HOÀN → HOÀN TẤT)
IF COL_LENGTH('YeuCauHuyDoiVe', 'TaiKhoanNhanHoan') IS NULL  ALTER TABLE dbo.YeuCauHuyDoiVe ADD TaiKhoanNhanHoan nvarchar(200) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'DoSuCoChuyenBay') IS NULL   ALTER TABLE dbo.YeuCauHuyDoiVe ADD DoSuCoChuyenBay bit NOT NULL CONSTRAINT DF_YC_SuCo DEFAULT 0;
IF COL_LENGTH('YeuCauHuyDoiVe', 'MaNVTiepNhan') IS NULL      ALTER TABLE dbo.YeuCauHuyDoiVe ADD MaNVTiepNhan varchar(10) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'NgayTiepNhan') IS NULL      ALTER TABLE dbo.YeuCauHuyDoiVe ADD NgayTiepNhan datetime NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'MaNVDuyet') IS NULL         ALTER TABLE dbo.YeuCauHuyDoiVe ADD MaNVDuyet varchar(10) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'NgayDuyet') IS NULL         ALTER TABLE dbo.YeuCauHuyDoiVe ADD NgayDuyet datetime NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'CoNgoaiLePhi') IS NULL      ALTER TABLE dbo.YeuCauHuyDoiVe ADD CoNgoaiLePhi bit NOT NULL CONSTRAINT DF_YC_NgoaiLe DEFAULT 0;
IF COL_LENGTH('YeuCauHuyDoiVe', 'LyDoNgoaiLe') IS NULL       ALTER TABLE dbo.YeuCauHuyDoiVe ADD LyDoNgoaiLe nvarchar(300) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'LyDoTuChoi') IS NULL        ALTER TABLE dbo.YeuCauHuyDoiVe ADD LyDoTuChoi nvarchar(300) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'MaGiaoDichThuThem') IS NULL ALTER TABLE dbo.YeuCauHuyDoiVe ADD MaGiaoDichThuThem varchar(100) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'MaHangGheMoi') IS NULL      ALTER TABLE dbo.YeuCauHuyDoiVe ADD MaHangGheMoi varchar(10) NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'DanhGiaSao') IS NULL        ALTER TABLE dbo.YeuCauHuyDoiVe ADD DanhGiaSao int NULL;
IF COL_LENGTH('YeuCauHuyDoiVe', 'NhanXetKhach') IS NULL      ALTER TABLE dbo.YeuCauHuyDoiVe ADD NhanXetKhach nvarchar(300) NULL;
GO

-- Mở rộng CHECK constraint TrangThai cho YeuCauHuyDoiVe
DECLARE @ycChk nvarchar(128);
SELECT @ycChk = cc.name
FROM sys.check_constraints cc
JOIN sys.columns col ON cc.parent_object_id = col.object_id AND cc.parent_column_id = col.column_id
WHERE cc.parent_object_id = OBJECT_ID('dbo.YeuCauHuyDoiVe') AND col.name = 'TrangThai';
IF @ycChk IS NOT NULL EXEC('ALTER TABLE dbo.YeuCauHuyDoiVe DROP CONSTRAINT [' + @ycChk + ']');
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CHK_YeuCauHuyDoiVe_TrangThai_V3')
BEGIN
    ALTER TABLE dbo.YeuCauHuyDoiVe ADD CONSTRAINT CHK_YeuCauHuyDoiVe_TrangThai_V3
    CHECK (TrangThai IN (
        N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ khách bổ sung',
        N'Chờ duyệt', N'Đang chờ duyệt', N'Đã chấp thuận', N'Chờ chi hoàn',
        N'Chờ thanh toán thêm', N'Đã hoàn tất', N'Bị từ chối', N'Khách đã hủy yêu cầu'
    ));
END
GO

-- 2. BẢNG HoanTien (THU NGÂN CHI HOÀN TIỀN)
IF OBJECT_ID('dbo.HoanTien', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.HoanTien
    (
        MaHoanTien     int IDENTITY(1,1) NOT NULL,
        MaYeuCau       int               NOT NULL,
        MaDatCho       varchar(15)       NOT NULL,
        MaVe           varchar(25)       NOT NULL,
        SoTienHoan     money             NOT NULL CHECK (SoTienHoan >= 0),
        PhuongThucHoan nvarchar(60)      NOT NULL DEFAULT N'Chuyển khoản ngân hàng',
        TaiKhoanNhan   nvarchar(200)     NULL,
        TrangThai      nvarchar(30)      NOT NULL DEFAULT N'Chờ chi'
                       CHECK (TrangThai IN (N'Chờ chi', N'Đã chi', N'Thất bại')),
        MaNVChi        varchar(10)       NULL,
        MaGiaoDichChi  varchar(100)      NULL,
        NgayTao        datetime          NOT NULL DEFAULT GETDATE(),
        NgayChi        datetime          NULL,
        GhiChu         nvarchar(300)     NULL,
        CONSTRAINT PK_HoanTien PRIMARY KEY (MaHoanTien),
        CONSTRAINT FK_HoanTien_YC FOREIGN KEY (MaYeuCau) REFERENCES dbo.YeuCauHuyDoiVe(MaYeuCau),
        CONSTRAINT FK_HoanTien_NV FOREIGN KEY (MaNVChi)  REFERENCES dbo.NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_HoanTien_Status ON dbo.HoanTien (TrangThai, NgayTao DESC);
END
GO

-- 3. BẢNG YeuCauSuaThongTin (SỬA THÔNG TIN VÉ / HÀNH KHÁCH / LIÊN HỆ — SO SÁNH TRƯỚC/SAU)
IF OBJECT_ID('dbo.YeuCauSuaThongTin', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.YeuCauSuaThongTin
    (
        MaYeuCauSua     int IDENTITY(1,1) NOT NULL,
        MaVe            varchar(25)       NULL,
        MaDatCho        varchar(15)       NOT NULL,
        MaKH            varchar(10)       NOT NULL,
        LoaiSua         nvarchar(40)      NOT NULL
                        CHECK (LoaiSua IN (N'Sửa họ tên', N'Sửa số giấy tờ', N'Sửa ngày sinh', N'Sửa liên hệ đơn')),
        GiaTriCu        nvarchar(200)     NOT NULL,
        GiaTriMoi       nvarchar(200)     NOT NULL,
        AnhMinhChungUrl nvarchar(300)     NULL,
        LyDo            nvarchar(300)     NOT NULL,
        TrangThai       nvarchar(30)      NOT NULL DEFAULT N'Chờ tiếp nhận'
                        CHECK (TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đã duyệt & cập nhật', N'Bị từ chối')),
        MaNVXuLy        varchar(10)       NULL,
        NgayYeuCau      datetime          NOT NULL DEFAULT GETDATE(),
        NgayXuLy        datetime          NULL,
        GhiChuXuLy      nvarchar(300)     NULL,
        CONSTRAINT PK_YeuCauSuaThongTin PRIMARY KEY (MaYeuCauSua),
        CONSTRAINT FK_YCSTT_PDC FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho),
        CONSTRAINT FK_YCSTT_NV  FOREIGN KEY (MaNVXuLy) REFERENCES dbo.NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_YCSTT_Status ON dbo.YeuCauSuaThongTin (TrangThai, NgayYeuCau DESC);
END
GO

-- 4. MỞ RỘNG PhieuDatCho (KÊNH ĐẶT ONLINE / QUẦY & NHÂN VIÊN BÁN VÉ TẠO ĐƠN)
IF COL_LENGTH('PhieuDatCho', 'KenhDat') IS NULL     ALTER TABLE dbo.PhieuDatCho ADD KenhDat nvarchar(20) NOT NULL CONSTRAINT DF_PDC_KenhDat DEFAULT N'ONLINE';
IF COL_LENGTH('PhieuDatCho', 'MaNV_TaoDon') IS NULL ALTER TABLE dbo.PhieuDatCho ADD MaNV_TaoDon varchar(10) NULL;
GO

-- 5. BẢNG KetCaThuNgan (MỞ CA / KẾT CA / ĐỐI SOÁT THU NGÂN)
IF OBJECT_ID('dbo.KetCaThuNgan', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.KetCaThuNgan
    (
        MaKetCa            int IDENTITY(1,1) NOT NULL,
        MaNV               varchar(10)       NOT NULL,
        GioMoCa            datetime          NOT NULL DEFAULT GETDATE(),
        GioDongCa          datetime          NULL,
        TienMatDauCa       money             NOT NULL DEFAULT 0,
        TienMatThuTrongCa  money             NOT NULL DEFAULT 0,
        ChuyenKhoanTrongCa money             NOT NULL DEFAULT 0,
        ViDienTuTrongCa    money             NOT NULL DEFAULT 0,
        TienChiHoanTrongCa money             NOT NULL DEFAULT 0,
        TienMatNopVe       money             NULL,
        ChenhLech          money             NULL,
        TrangThai          nvarchar(30)      NOT NULL DEFAULT N'Đang mở ca'
                           CHECK (TrangThai IN (N'Đang mở ca', N'Chờ xác nhận', N'Đã xác nhận')),
        GhiChu             nvarchar(400)     NULL,
        NguoiXacNhan       varchar(10)       NULL,
        NgayXacNhan        datetime          NULL,
        CONSTRAINT PK_KetCaThuNgan PRIMARY KEY (MaKetCa),
        CONSTRAINT FK_KetCa_NV  FOREIGN KEY (MaNV) REFERENCES dbo.NhanVien(MaNV),
        CONSTRAINT FK_KetCa_XacNhan FOREIGN KEY (NguoiXacNhan) REFERENCES dbo.NhanVien(MaNV)
    );
END
GO

-- 6. MỞ RỘNG GiaoDichThanhToan (KHÓA TẠM CHỐNG 2 THU NGÂN DUYỆT TRÙNG)
IF COL_LENGTH('GiaoDichThanhToan', 'MaNV_DangXuLy') IS NULL ALTER TABLE dbo.GiaoDichThanhToan ADD MaNV_DangXuLy varchar(10) NULL;
IF COL_LENGTH('GiaoDichThanhToan', 'KhoaXuLyLuc') IS NULL   ALTER TABLE dbo.GiaoDichThanhToan ADD KhoaXuLyLuc datetime NULL;
GO

-- 7. MỞ RỘNG HoaDon (SỐ HÓA ĐƠN VAT LIÊN TỤC, TRẠNG THÁI VAT, NGƯỜI XUẤT VAT)
IF COL_LENGTH('HoaDon', 'SoHoaDonVAT') IS NULL  ALTER TABLE dbo.HoaDon ADD SoHoaDonVAT varchar(30) NULL;
IF COL_LENGTH('HoaDon', 'TrangThaiVAT') IS NULL ALTER TABLE dbo.HoaDon ADD TrangThaiVAT nvarchar(30) NOT NULL CONSTRAINT DF_HD_TTVAT DEFAULT N'Chưa yêu cầu';
IF COL_LENGTH('HoaDon', 'MaNV_XuatVAT') IS NULL ALTER TABLE dbo.HoaDon ADD MaNV_XuatVAT varchar(10) NULL;
GO

-- Filtered unique index chống trùng số hóa đơn VAT
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_HoaDon_SoHoaDonVAT' AND object_id = OBJECT_ID('dbo.HoaDon'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX UX_HoaDon_SoHoaDonVAT
    ON dbo.HoaDon (SoHoaDonVAT)
    WHERE SoHoaDonVAT IS NOT NULL;
END
GO

-- 8. MỞ RỘNG VeMayBay (CHECK-IN QUẦY SÂN BAY, HÀNH LÝ KÝ GỬI, PHÍ QUÁ CƯỚC, NV CHECK-IN)
IF COL_LENGTH('VeMayBay', 'HanhLyKyGuiThucTeKg') IS NULL ALTER TABLE dbo.VeMayBay ADD HanhLyKyGuiThucTeKg decimal(5,2) NULL;
IF COL_LENGTH('VeMayBay', 'PhiQuaCuoc') IS NULL          ALTER TABLE dbo.VeMayBay ADD PhiQuaCuoc money NOT NULL CONSTRAINT DF_Ve_PhiQC DEFAULT 0;
IF COL_LENGTH('VeMayBay', 'MaNV_CheckIn') IS NULL        ALTER TABLE dbo.VeMayBay ADD MaNV_CheckIn varchar(10) NULL;
IF COL_LENGTH('VeMayBay', 'NgayCheckIn') IS NULL         ALTER TABLE dbo.VeMayBay ADD NgayCheckIn datetime NULL;
IF COL_LENGTH('VeMayBay', 'KenhCheckIn') IS NULL         ALTER TABLE dbo.VeMayBay ADD KenhCheckIn nvarchar(20) NULL;
GO

PRINT N'Migration V3_005 (WS4) hoàn tất thành công!';
GO
