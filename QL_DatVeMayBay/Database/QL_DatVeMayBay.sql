-- ====================================================================================================
-- HỆ THỐNG: QUẢN LÝ ĐẶT VÉ MÁY BAY SKYVN AIR — PHIÊN BẢN HỢP NHẤT V4_010 (FULL FRESH BUILD)
-- SQL Server 2019/2022+ | ADO.NET Stored Procedures | Transactional Concurrency | Filtered Indexes
-- Hợp nhất đầy đủ & đồng bộ toàn bộ cấu trúc từ nền gốc + Migrations V3_001 → V4_010:
--   46 Bảng | 2 Table Types | 6 Views | 6 Functions | 6 Triggers | 21 Stored Procedures | Dữ liệu mẫu V4
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE master;
GO

IF EXISTS (SELECT name FROM sys.server_principals WHERE name = 'airline_admin')    DROP LOGIN airline_admin;
IF EXISTS (SELECT name FROM sys.server_principals WHERE name = 'airline_thungan')  DROP LOGIN airline_thungan;
IF EXISTS (SELECT name FROM sys.server_principals WHERE name = 'airline_banve')    DROP LOGIN airline_banve;
IF EXISTS (SELECT name FROM sys.server_principals WHERE name = 'airline_cskh')     DROP LOGIN airline_cskh;
GO

USE msdb;
GO
BEGIN TRY
    IF EXISTS (SELECT job_id FROM msdb.dbo.sysjobs WHERE name = 'auto_maintenance_QL_DatVeMayBay')
        EXEC sp_delete_job @job_name = 'auto_maintenance_QL_DatVeMayBay';
END TRY
BEGIN CATCH
END CATCH
GO

USE master;
GO
IF DB_ID('QL_DatVeMayBay') IS NOT NULL
BEGIN
    ALTER DATABASE QL_DatVeMayBay SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE QL_DatVeMayBay;
END
GO

CREATE DATABASE QL_DatVeMayBay;
GO
USE QL_DatVeMayBay;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- ====================================================================================================
-- PHẦN 1: CẤU TRÚC 46 BẢNG CHUẨN HÓA V4_010 (ĐẦY ĐỦ CỘT, RÀNG BUỘC & INDEX CUỐI CÙNG)
-- ====================================================================================================

-- ----------------------------------------------------------------------------------------------------
-- NHÓM A: DANH MỤC HÀNG KHÔNG, ĐỘI BAY, GÓI GIÁ & LỊCH BAY (9 BẢNG)
-- ----------------------------------------------------------------------------------------------------

-- 1. Hãng Hàng Không
CREATE TABLE dbo.HangHangKhong
(
    MaHang      varchar(10)   NOT NULL,
    TenHang     nvarchar(100) NOT NULL UNIQUE,
    QuocGia     nvarchar(50)  NOT NULL DEFAULT N'Việt Nam',
    Logo        varchar(255)  NULL,
    TrangThai   bit           NOT NULL DEFAULT 1,
    CONSTRAINT PK_HangHangKhong PRIMARY KEY (MaHang)
);
GO

-- 2. Sân Bay & Điểm Đến (Kèm hình ảnh và mô tả điểm đến)
CREATE TABLE dbo.SanBay
(
    MaSanBay         varchar(10)   NOT NULL,
    TenSanBay        nvarchar(100) NOT NULL,
    ThanhPho         nvarchar(100) NOT NULL,
    QuocGia          nvarchar(50)  NOT NULL DEFAULT N'Việt Nam',
    KhuVuc           nvarchar(50)  NOT NULL DEFAULT N'Nội địa',
    HinhAnhUrl       varchar(255)  NOT NULL DEFAULT '/images/destinations/default.svg',
    HinhAnhBannerUrl varchar(255)  NULL,
    MoTaDiemDen      nvarchar(300) NULL,
    TrangThai        bit           NOT NULL DEFAULT 1,
    CONSTRAINT PK_SanBay PRIMARY KEY (MaSanBay)
);
GO

-- 3. Tuyến Bay
CREATE TABLE dbo.TuyenBay
(
    MaTuyenBay   varchar(15)   NOT NULL,
    MaSanBayDi   varchar(10)   NOT NULL,
    MaSanBayDen  varchar(10)   NOT NULL,
    KhoangCachKm decimal(8,2)  NULL CHECK (KhoangCachKm > 0),
    CONSTRAINT PK_TuyenBay PRIMARY KEY (MaTuyenBay),
    CONSTRAINT FK_TuyenBay_SBDi  FOREIGN KEY (MaSanBayDi)  REFERENCES dbo.SanBay(MaSanBay),
    CONSTRAINT FK_TuyenBay_SBDen FOREIGN KEY (MaSanBayDen) REFERENCES dbo.SanBay(MaSanBay),
    CONSTRAINT CHK_TuyenBay_KhacNhau CHECK (MaSanBayDi <> MaSanBayDen)
);
GO

-- 4. Máy Bay
CREATE TABLE dbo.MayBay
(
    MaMayBay    varchar(15)  NOT NULL,
    TenMayBay   nvarchar(60) NOT NULL,
    MaHang      varchar(10)  NOT NULL,
    TongSoGhe   int          NOT NULL CHECK (TongSoGhe > 0),
    TrangThai   nvarchar(30) NOT NULL DEFAULT N'Sẵn sàng'
                CHECK (TrangThai IN (N'Sẵn sàng', N'Đang bay', N'Bảo trì')),
    CONSTRAINT PK_MayBay PRIMARY KEY (MaMayBay),
    CONSTRAINT FK_MayBay_Hang FOREIGN KEY (MaHang) REFERENCES dbo.HangHangKhong(MaHang)
);
GO

-- 5. Hạng Ghế
CREATE TABLE dbo.HangGhe
(
    MaHangGhe  varchar(10)   NOT NULL,
    TenHangGhe nvarchar(50)  NOT NULL UNIQUE,
    HeSoGia    decimal(4,2)  NOT NULL DEFAULT 1.00 CHECK (HeSoGia >= 1.00),
    MoTa       nvarchar(200) NULL,
    CONSTRAINT PK_HangGhe PRIMARY KEY (MaHangGhe)
);
GO

-- 6. Gói Giá (Fare Family)
CREATE TABLE dbo.GoiGia
(
    MaGoi              varchar(20)   NOT NULL,
    TenGoi             nvarchar(80)  NOT NULL,
    MaHangGhe          varchar(10)   NOT NULL,
    HanhLyXachTayKg    int           NOT NULL DEFAULT 7,
    HanhLyKyGuiKg      int           NOT NULL DEFAULT 0,
    ChoPhepDoi         bit           NOT NULL DEFAULT 1,
    PhiDoi             money         NOT NULL DEFAULT 0,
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
GO

-- 7. Sơ Đồ Ghế Ngồi
CREATE TABLE dbo.GheNgoi
(
    MaGhe      int IDENTITY(1,1) NOT NULL,
    MaMayBay   varchar(15)       NOT NULL,
    SoGhe      varchar(10)       NOT NULL,
    MaHangGhe  varchar(10)       NOT NULL,
    ViTri      nvarchar(20)      NOT NULL DEFAULT N'Tiêu chuẩn' CHECK (ViTri IN (N'Cửa sổ', N'Giữa', N'Lối đi', N'Tiêu chuẩn')),
    GiaChonGhe money             NOT NULL DEFAULT 0 CHECK (GiaChonGhe >= 0),
    TrangThai  bit               NOT NULL DEFAULT 1,
    CONSTRAINT PK_GheNgoi PRIMARY KEY (MaGhe),
    CONSTRAINT FK_GheNgoi_MayBay  FOREIGN KEY (MaMayBay)  REFERENCES dbo.MayBay(MaMayBay) ON DELETE CASCADE,
    CONSTRAINT FK_GheNgoi_HangGhe FOREIGN KEY (MaHangGhe) REFERENCES dbo.HangGhe(MaHangGhe),
    CONSTRAINT UQ_MayBay_SoGhe UNIQUE (MaMayBay, SoGhe)
);
GO

-- 8. Chuyến Bay (Đầy đủ thuộc tính vận hành nhà ga/quầy/cổng/độ trễ & vòng đời trạng thái V3/V4)
CREATE TABLE dbo.ChuyenBay
(
    MaChuyenBay      varchar(20)   NOT NULL,
    MaTuyenBay       varchar(15)   NOT NULL,
    MaMayBay         varchar(15)   NOT NULL,
    NgayGioBay       datetime      NOT NULL,
    NgayGioDenDK     datetime      NOT NULL,
    ThoiGianBay      int           NULL,
    GiaVeCoBan       money         NOT NULL CHECK (GiaVeCoBan > 0),
    SoGheTrong       int           NOT NULL CHECK (SoGheTrong >= 0),
    TrangThai        nvarchar(30)  NOT NULL DEFAULT N'Đang mở bán',
    NhaGaDi          nvarchar(20)  NOT NULL CONSTRAINT DF_CB_NhaGaDi DEFAULT N'T1',
    NhaGaDen         nvarchar(20)  NOT NULL CONSTRAINT DF_CB_NhaGaDen DEFAULT N'T1',
    QuayCheckIn      nvarchar(30)  NULL,
    CongRaTau        nvarchar(20)  NULL,
    BangChuyenHanhLy nvarchar(20)  NULL,
    GioCatCanhThucTe datetime      NULL,
    GioHaCanhThucTe  datetime      NULL,
    SoPhutTre        int           NOT NULL CONSTRAINT DF_CB_SoPhutTre DEFAULT 0,
    LyDoHoanHuy      nvarchar(300) NULL,
    ThongBaoCongKhai nvarchar(500) NULL,
    DongBanTruocPhut int           NOT NULL CONSTRAINT DF_CB_DongBan DEFAULT 60,
    HanhLyXachTayKg  int           NOT NULL CONSTRAINT DF_CB_HLXT DEFAULT 7,
    CONSTRAINT PK_ChuyenBay PRIMARY KEY (MaChuyenBay),
    CONSTRAINT FK_ChuyenBay_Tuyen  FOREIGN KEY (MaTuyenBay) REFERENCES dbo.TuyenBay(MaTuyenBay),
    CONSTRAINT FK_ChuyenBay_MayBay FOREIGN KEY (MaMayBay)   REFERENCES dbo.MayBay(MaMayBay),
    CONSTRAINT CHK_ThoiGianBay CHECK (NgayGioDenDK > NgayGioBay),
    CONSTRAINT CHK_ChuyenBay_TrangThai_V3 CHECK (TrangThai IN (
        N'Đang mở bán', N'Hết vé', N'Mở check-in', N'Đóng check-in',
        N'Đang lên tàu', N'Đã đóng cửa', N'Đã cất cánh', N'Đã hạ cánh',
        N'Hoãn chuyến', N'Đã hủy', N'Đổi giờ'
    ))
);
GO

CREATE NONCLUSTERED INDEX IX_ChuyenBay_Search
ON dbo.ChuyenBay (MaTuyenBay, NgayGioBay, TrangThai) INCLUDE (MaMayBay, GiaVeCoBan, SoGheTrong);
GO

-- 9. Điểm Dừng Kỹ Thuật Trên Cùng Số Hiệu Chuyến Bay (Stopover)
CREATE TABLE dbo.ChiTietChuyenBay
(
    MaCTCB        int IDENTITY(1,1) NOT NULL,
    MaChuyenBay   varchar(20)       NOT NULL,
    MaSanBayTG    varchar(10)       NOT NULL,
    ThoiGianDung  int               NOT NULL CHECK (ThoiGianDung > 0),
    ThuTuDung     int               NOT NULL DEFAULT 1,
    GhiChu        nvarchar(200)     NULL,
    CONSTRAINT PK_ChiTietChuyenBay PRIMARY KEY (MaCTCB),
    CONSTRAINT FK_CTCB_ChuyenBay FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay) ON DELETE CASCADE,
    CONSTRAINT FK_CTCB_SanBay    FOREIGN KEY (MaSanBayTG)  REFERENCES dbo.SanBay(MaSanBay),
    CONSTRAINT UQ_ChuyenBay_SanBayTG UNIQUE (MaChuyenBay, MaSanBayTG)
);
GO

-- ----------------------------------------------------------------------------------------------------
-- NHÓM B: VAI TRÒ, NHÂN SỰ, KHÁCH HÀNG, BẢO MẬT & CẤU HÌNH HỆ THỐNG (6 BẢNG)
-- ----------------------------------------------------------------------------------------------------

-- 10. Vai Trò (6 phân hệ nhân viên)
CREATE TABLE dbo.VaiTro
(
    RoleID  int           NOT NULL,
    TenRole nvarchar(50)  NOT NULL UNIQUE,
    MoTa    nvarchar(150) NULL,
    CONSTRAINT PK_VaiTro PRIMARY KEY (RoleID)
);
GO

-- 11. Nhân Viên (Mật khẩu PBKDF2-SHA256, Trưởng nhóm, Khóa đăng nhập, Filtered Unique Email/SDT)
CREATE TABLE dbo.NhanVien
(
    MaNV            varchar(10)   NOT NULL,
    TenNV           nvarchar(60)  NOT NULL,
    SDT             varchar(15)   NULL,
    Email           varchar(100)  NULL,
    ChucVu          nvarchar(50)  NULL,
    Luong           money         NOT NULL DEFAULT 0 CHECK (Luong >= 0),
    TaiKhoan        varchar(50)   NOT NULL UNIQUE,
    MatKhau         varchar(255)  NOT NULL,
    RoleID          int           NOT NULL DEFAULT 2,
    TrangThai       bit           NOT NULL DEFAULT 1,
    NgayTao         datetime      NOT NULL DEFAULT GETDATE(),
    LaTruongNhom    bit           NOT NULL CONSTRAINT DF_NhanVien_LaTruongNhom DEFAULT 0,
    SoLanSaiMatKhau int           NOT NULL CONSTRAINT DF_NhanVien_SoLanSaiMatKhau DEFAULT 0,
    KhoaDenLuc      datetime      NULL,
    LanDangNhapCuoi datetime      NULL,
    CaLamViec       nvarchar(50)  NULL,
    CONSTRAINT PK_NhanVien PRIMARY KEY (MaNV),
    CONSTRAINT FK_NhanVien_VaiTro FOREIGN KEY (RoleID) REFERENCES dbo.VaiTro(RoleID)
);
GO

CREATE UNIQUE INDEX UX_NhanVien_Email_IfSet ON dbo.NhanVien(Email) WHERE Email IS NOT NULL;
CREATE UNIQUE INDEX UX_NhanVien_SDT_IfSet   ON dbo.NhanVien(SDT)   WHERE SDT IS NOT NULL;
GO

-- 12. Khách Hàng (Mật khẩu PBKDF2-SHA256, Khóa tạm, Xác nhận Email & Hạng SkyMiles)
CREATE TABLE dbo.KhachHang
(
    MaKH             varchar(10)   NOT NULL,
    TenKH            nvarchar(60)  NOT NULL,
    GioiTinh         nvarchar(10)  NOT NULL CHECK (GioiTinh IN (N'Nam', N'Nữ', N'Khác')),
    NgaySinh         date          NOT NULL,
    SDT              varchar(15)   NOT NULL UNIQUE,
    Email            varchar(100)  NULL UNIQUE,
    MatKhau          varchar(255)  NOT NULL,
    DiaChi           nvarchar(200) NULL,
    LoaiKhachHang    nvarchar(30)  NOT NULL DEFAULT N'Việt Nam'
                     CHECK (LoaiKhachHang IN (N'Việt Nam', N'Nước ngoài', N'Doanh nghiệp')),
    CCCD             varchar(20)   NULL,
    HoChieu          varchar(30)   NULL,
    HanHoChieu       date          NULL,
    QuocTich         nvarchar(50)  NOT NULL DEFAULT N'Việt Nam',
    CoQuanCongTac    nvarchar(150) NULL,
    SoTK_DoanhNghiep varchar(30)   NULL,
    TrangThaiKhoa    bit           NOT NULL DEFAULT 0,
    NgayDangKy       datetime      NOT NULL DEFAULT GETDATE(),
    SoLanSaiMatKhau  int           NOT NULL CONSTRAINT DF_KhachHang_SoLanSaiMatKhau DEFAULT 0,
    KhoaDenLuc       datetime      NULL,
    LanDangNhapCuoi  datetime      NULL,
    EmailDaXacNhan   bit           NOT NULL CONSTRAINT DF_KhachHang_EmailDaXacNhan DEFAULT 1,
    HangThanhVien    nvarchar(20)  NOT NULL CONSTRAINT DF_KhachHang_HangThanhVien DEFAULT N'Thường',
    TongDiem         int           NOT NULL CONSTRAINT DF_KhachHang_TongDiem DEFAULT 0,
    LyDoKhoa         nvarchar(255) NULL,
    CONSTRAINT PK_KhachHang PRIMARY KEY (MaKH)
);
GO

-- 13. Token Bảo Mật (Quên mật khẩu 30 phút & Xác nhận Email)
CREATE TABLE dbo.TokenBaoMat
(
    MaToken       int IDENTITY(1,1) NOT NULL,
    LoaiNguoiDung varchar(5)        NOT NULL CHECK (LoaiNguoiDung IN ('KH', 'NV')),
    MaNguoiDung   varchar(10)       NOT NULL,
    LoaiToken     varchar(30)       NOT NULL CHECK (LoaiToken IN ('RESET_PASSWORD', 'VERIFY_EMAIL')),
    TokenHash     varchar(128)      NOT NULL UNIQUE,
    HetHanLuc     datetime          NOT NULL,
    DaSuDung      bit               NOT NULL DEFAULT 0,
    NgayTao       datetime          NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_TokenBaoMat PRIMARY KEY (MaToken)
);
CREATE NONCLUSTERED INDEX IX_TokenBaoMat_User ON dbo.TokenBaoMat (LoaiNguoiDung, MaNguoiDung, LoaiToken, DaSuDung);
GO

-- 14. Cấu Hình Hệ Thống (Tham số nghiệp vụ, SLA & Thuế suất GTGT mô phỏng)
CREATE TABLE dbo.CauHinhHeThong
(
    MaCauHinh    varchar(50)   NOT NULL,
    GiaTri       nvarchar(200) NOT NULL,
    MoTa         nvarchar(300) NULL,
    NgayCapNhat  datetime      NOT NULL DEFAULT GETDATE(),
    NguoiCapNhat varchar(10)   NULL,
    CONSTRAINT PK_CauHinhHeThong PRIMARY KEY (MaCauHinh)
);
GO

-- 15. Cấu Hình Thuế Phí (Thống nhất thuế phí toàn hệ thống)
CREATE TABLE dbo.CauHinhThuePhi
(
    MaCauHinh int IDENTITY(1,1) NOT NULL,
    Loai      varchar(20)       NOT NULL CHECK (Loai IN ('NOI_DIA', 'QUOC_TE')),
    DoiTuong  nvarchar(20)      NOT NULL CHECK (DoiTuong IN (N'Người lớn', N'Trẻ em', N'Em bé')),
    SoTien    money             NOT NULL CHECK (SoTien >= 0),
    TuNgay    date              NOT NULL DEFAULT '2026-01-01',
    DenNgay   date              NULL,
    TrangThai bit               NOT NULL DEFAULT 1,
    GhiChu    nvarchar(250)     NULL,
    CONSTRAINT PK_CauHinhThuePhi PRIMARY KEY (MaCauHinh)
);
GO

-- ----------------------------------------------------------------------------------------------------
-- NHÓM C: KHUYẾN MÃI, ĐẶT CHỖ, VÉ, DỊCH VỤ, THANH TOÁN & HÓA ĐƠN (10 BẢNG)
-- ----------------------------------------------------------------------------------------------------

-- 16. Khuyến Mãi / Voucher (Đầy đủ tiêu chí lọc, giới hạn/khách & mã riêng khách hàng V4)
CREATE TABLE dbo.KhuyenMai
(
    MaKM              varchar(20)   NOT NULL,
    TenKM             nvarchar(120) NOT NULL,
    PhanTramGiam      decimal(5,2)  NOT NULL DEFAULT 0 CHECK (PhanTramGiam >= 0 AND PhanTramGiam <= 100),
    GiamToiDa         money         NOT NULL DEFAULT 0 CHECK (GiamToiDa >= 0),
    DonHangToiThieu   money         NOT NULL DEFAULT 0 CHECK (DonHangToiThieu >= 0),
    NgayBatDau        date          NOT NULL,
    NgayKetThuc       date          NOT NULL,
    SoLuong           int           NOT NULL DEFAULT 100 CHECK (SoLuong >= 0),
    TrangThai         bit           NOT NULL DEFAULT 1,
    LoaiKM            varchar(30)   NOT NULL CONSTRAINT DF_KM_Loai DEFAULT 'PHAN_TRAM',
    GiaTriGiam        money         NOT NULL CONSTRAINT DF_KM_GiaTri DEFAULT 0,
    ApDungChoHang     varchar(50)   NULL,
    ApDungChoTuyen    varchar(100)  NULL,
    ApDungChoHangGhe  varchar(50)   NULL,
    ApDungChoGoiGia   varchar(50)   NULL,
    DoiTuong          nvarchar(40)  NOT NULL CONSTRAINT DF_KM_DoiTuong DEFAULT N'Tất cả',
    ApDungTheoNgay    nvarchar(20)  NOT NULL CONSTRAINT DF_KM_TheoNgay DEFAULT N'Ngày đặt',
    NgayBayTu         date          NULL,
    NgayBayDen        date          NULL,
    GioiHanMoiKhach   int           NOT NULL CONSTRAINT DF_KM_GioiHan DEFAULT 1,
    SoLuongDaDung     int           NOT NULL CONSTRAINT DF_KM_DaDung DEFAULT 0,
    KhongCongDonVoiKM bit           NOT NULL CONSTRAINT DF_KM_KhongCD DEFAULT 1,
    MoTa              nvarchar(400) NULL,
    DieuKienChiTiet   nvarchar(600) NULL,
    HinhAnh           varchar(255)  NULL,
    MaKHApDung        varchar(10)   NULL,
    CONSTRAINT PK_KhuyenMai PRIMARY KEY (MaKM),
    CONSTRAINT CHK_KhuyenMai_Ngay CHECK (NgayKetThuc >= NgayBatDau),
    CONSTRAINT FK_KhuyenMai_KhachApDung FOREIGN KEY (MaKHApDung) REFERENCES dbo.KhachHang(MaKH)
);
GO

-- 17. Phiếu Đặt Chỗ (1 PNR duy nhất cho Một chiều / Khứ hồi / Quá cảnh + Kênh đặt quầy)
CREATE TABLE dbo.PhieuDatCho
(
    MaDatCho           varchar(15)   NOT NULL,
    MaKH               varchar(10)   NOT NULL,
    NgayDat            datetime      NOT NULL DEFAULT GETDATE(),
    LoaiHanhTrinh      varchar(20)   NOT NULL DEFAULT 'MOT_CHIEU'
                       CHECK (LoaiHanhTrinh IN ('MOT_CHIEU', 'KHU_HOI', N'Một chiều', N'Khứ hồi')),
    MaDatChoLienKet    varchar(15)   NULL,
    LaHanhTrinhQuaCanh bit           NOT NULL DEFAULT 0,
    NguoiLienHe        nvarchar(60)  NULL,
    SDTLienHe          varchar(20)   NULL,
    EmailLienHe        varchar(100)  NULL,
    TongTienGoc        money         NOT NULL DEFAULT 0 CHECK (TongTienGoc >= 0),
    MaKM               varchar(20)   NULL,
    TienGiam           money         NOT NULL DEFAULT 0 CHECK (TienGiam >= 0),
    TongTienSauGiam    money         NOT NULL DEFAULT 0 CHECK (TongTienSauGiam >= 0),
    HanThanhToan       datetime      NOT NULL,
    TrangThai          nvarchar(30)  NOT NULL DEFAULT N'Chờ thanh toán'
                       CHECK (TrangThai IN (N'Chờ thanh toán', N'Chờ duyệt thanh toán', N'Đã thanh toán', N'Đã hủy', N'Hết hạn giữ chỗ', N'Hoàn tất')),
    GhiChu             nvarchar(255) NULL,
    KenhDat            nvarchar(20)  NOT NULL CONSTRAINT DF_PDC_KenhDat DEFAULT N'ONLINE',
    MaNV_TaoDon        varchar(10)   NULL,
    CONSTRAINT PK_PhieuDatCho PRIMARY KEY (MaDatCho),
    CONSTRAINT FK_PhieuDatCho_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH),
    CONSTRAINT FK_PhieuDatCho_KM FOREIGN KEY (MaKM) REFERENCES dbo.KhuyenMai(MaKM)
);
GO

-- 18. Lịch Sử Dùng Khuyến Mãi (Giữ chỗ voucher theo trạng thái thanh toán V4)
CREATE TABLE dbo.LichSuDungKhuyenMai
(
    MaLichSu   int IDENTITY(1,1) NOT NULL,
    MaKM       varchar(20)       NOT NULL,
    MaKH       varchar(10)       NOT NULL,
    MaDatCho   varchar(15)       NOT NULL,
    SoTienGiam money             NOT NULL DEFAULT 0,
    NgayDung   datetime          NOT NULL DEFAULT GETDATE(),
    TrangThai  nvarchar(20)      NOT NULL DEFAULT N'Đã dùng',
    CONSTRAINT PK_LichSuDungKM PRIMARY KEY (MaLichSu),
    CONSTRAINT CK_LichSuDungKM_TrangThai_V4 CHECK (TrangThai IN (N'Đang giữ', N'Đã dùng', N'Hoàn lại')),
    CONSTRAINT FK_LSDKM_KM  FOREIGN KEY (MaKM)     REFERENCES dbo.KhuyenMai(MaKM),
    CONSTRAINT FK_LSDKM_KH  FOREIGN KEY (MaKH)     REFERENCES dbo.KhachHang(MaKH),
    CONSTRAINT FK_LSDKM_PDC FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho)
);
CREATE NONCLUSTERED INDEX IX_LSDKM_Check ON dbo.LichSuDungKhuyenMai (MaKM, MaKH, TrangThai);
GO

-- 19. Điểm Thưởng SkyMiles
CREATE TABLE dbo.DiemThuong
(
    MaGiaoDichDiem bigint IDENTITY(1,1) NOT NULL,
    MaKH           varchar(10)          NOT NULL,
    MaDatCho       varchar(15)          NULL,
    Diem           int                  NOT NULL,
    Loai           nvarchar(20)         NOT NULL CHECK (Loai IN (N'Tích', N'Đổi', N'Hết hạn', N'Điều chỉnh')),
    LyDo           nvarchar(250)        NULL,
    NgayTao        datetime             NOT NULL DEFAULT GETDATE(),
    HanDung        date                 NULL,
    CONSTRAINT PK_DiemThuong PRIMARY KEY (MaGiaoDichDiem),
    CONSTRAINT FK_DiemThuong_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH)
);
CREATE NONCLUSTERED INDEX IX_DiemThuong_KH ON dbo.DiemThuong (MaKH, NgayTao DESC);
GO

-- 20. Hành Trình Chặng Bay Trong PNR
CREATE TABLE dbo.ChangBayDatCho
(
    MaChang               int IDENTITY(1,1) NOT NULL,
    MaDatCho              varchar(15)       NOT NULL,
    HuongBay              varchar(10)       NOT NULL CHECK (HuongBay IN ('DI', 'VE')),
    ThuTuChang            int               NOT NULL DEFAULT 1,
    MaChuyenBay           varchar(20)       NOT NULL,
    ThoiGianNoiChuyenPhut int               NULL,
    LaQuaCanh             bit               NOT NULL DEFAULT 0,
    CONSTRAINT PK_ChangBayDatCho PRIMARY KEY (MaChang),
    CONSTRAINT FK_CBDC_DatCho    FOREIGN KEY (MaDatCho)    REFERENCES dbo.PhieuDatCho(MaDatCho) ON DELETE CASCADE,
    CONSTRAINT FK_CBDC_ChuyenBay FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay),
    CONSTRAINT UQ_CBDC_DatCho_Huong_ThuTu UNIQUE (MaDatCho, HuongBay, ThuTuChang)
);
GO

-- 21. Vé Máy Bay (Filtered Unique Index cho ghế & giấy tờ + Gói giá + Check-in sân bay)
CREATE TABLE dbo.VeMayBay
(
    MaVe                varchar(25)   NOT NULL,
    MaDatCho            varchar(15)   NOT NULL,
    HuongBay            varchar(10)   NOT NULL DEFAULT 'DI' CHECK (HuongBay IN ('DI', 'VE')),
    ThuTuChang          int           NOT NULL DEFAULT 1,
    MaChuyenBay         varchar(20)   NOT NULL,
    MaGhe               int           NULL,
    MaHangGhe           varchar(10)   NOT NULL,
    TenHanhKhach        nvarchar(60)  NOT NULL,
    NgaySinh            date          NULL,
    CCCD_HanhKhach      varchar(30)   NULL,
    LoaiGiayTo          nvarchar(30)  NOT NULL DEFAULT N'CCCD'
                        CHECK (LoaiGiayTo IN (N'CCCD', N'Hộ chiếu', N'Giấy khai sinh')),
    SoGiayTo            varchar(30)   NULL,
    HanHoChieu          date          NULL,
    QuocTich            nvarchar(50)  NOT NULL DEFAULT N'Việt Nam',
    LoaiHanhKhach       nvarchar(20)  NOT NULL DEFAULT N'Người lớn'
                        CHECK (LoaiHanhKhach IN (N'Người lớn', N'Trẻ em', N'Em bé')),
    NguoiLonDiCung      nvarchar(60)  NULL,
    GiaCoBan            money         NOT NULL DEFAULT 0 CHECK (GiaCoBan >= 0),
    ThuePhi             money         NOT NULL DEFAULT 0 CHECK (ThuePhi >= 0),
    PhiChonGhe          money         NOT NULL DEFAULT 0 CHECK (PhiChonGhe >= 0),
    GiaVe               money         NOT NULL CHECK (GiaVe > 0),
    TrangThai           nvarchar(30)  NOT NULL DEFAULT N'Đã đặt chỗ'
                        CHECK (TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in', N'Đã hủy', N'Đã đổi')),
    MaGoiGia            varchar(20)   NULL,
    HanhLyKyGuiThucTeKg decimal(5,2)  NULL,
    PhiQuaCuoc          money         NOT NULL CONSTRAINT DF_Ve_PhiQC DEFAULT 0,
    MaNV_CheckIn        varchar(10)   NULL,
    NgayCheckIn         datetime      NULL,
    KenhCheckIn         nvarchar(20)  NULL,
    CONSTRAINT PK_VeMayBay PRIMARY KEY (MaVe),
    CONSTRAINT FK_VeMayBay_PhieuDat FOREIGN KEY (MaDatCho)    REFERENCES dbo.PhieuDatCho(MaDatCho) ON DELETE CASCADE,
    CONSTRAINT FK_VeMayBay_Chuyen   FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay),
    CONSTRAINT FK_VeMayBay_Ghe      FOREIGN KEY (MaGhe)       REFERENCES dbo.GheNgoi(MaGhe),
    CONSTRAINT FK_VeMayBay_HangGhe  FOREIGN KEY (MaHangGhe)   REFERENCES dbo.HangGhe(MaHangGhe),
    CONSTRAINT FK_VeMayBay_GoiGia   FOREIGN KEY (MaGoiGia)    REFERENCES dbo.GoiGia(MaGoi),
    CONSTRAINT CHK_VeMayBay_GheEmBe CHECK (LoaiHanhKhach = N'Em bé' OR MaGhe IS NOT NULL)
);
GO

CREATE UNIQUE NONCLUSTERED INDEX UX_VeMayBay_ActiveSeat
ON dbo.VeMayBay (MaChuyenBay, MaGhe)
WHERE MaGhe IS NOT NULL AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');
GO

CREATE UNIQUE NONCLUSTERED INDEX UX_VeMayBay_ActivePassengerDoc
ON dbo.VeMayBay (MaChuyenBay, SoGiayTo)
WHERE SoGiayTo IS NOT NULL AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');
GO

-- 22. Dịch Vụ Bổ Sung (Hỗ trợ cả Bảo hiểm V4)
CREATE TABLE dbo.DichVuBoSung
(
    MaDV               varchar(15)   NOT NULL,
    TenDV              nvarchar(100) NOT NULL,
    LoaiDV             nvarchar(30)  NOT NULL,
    DonGia             money         NOT NULL CHECK (DonGia >= 0),
    MoTa               nvarchar(255) NULL,
    GioiHanGioTruocBay int           NOT NULL DEFAULT 3,
    TrangThai          bit           NOT NULL DEFAULT 1,
    CONSTRAINT PK_DichVuBoSung PRIMARY KEY (MaDV),
    CONSTRAINT CK_DichVuBoSung_LoaiDV_V4 CHECK (LoaiDV IN (N'Hành lý', N'Suất ăn', N'Chọn ghế', N'Phòng chờ', N'Ưu tiên', N'Bảo hiểm'))
);
GO

-- 23. Chi Tiết Dịch Vụ Đặt Vé
CREATE TABLE dbo.ChiTietDichVuDatVe
(
    MaCTDV             int IDENTITY(1,1) NOT NULL,
    MaDatCho           varchar(15)       NOT NULL,
    MaVe               varchar(25)       NULL,
    MaDV               varchar(15)       NOT NULL,
    SoLuong            int               NOT NULL DEFAULT 1 CHECK (SoLuong > 0),
    DonGia             money             NOT NULL CHECK (DonGia >= 0),
    ThanhTien          money             NOT NULL CHECK (ThanhTien >= 0),
    PhuongThucTT       nvarchar(50)      NULL,
    TrangThaiThanhToan nvarchar(30)      NOT NULL DEFAULT N'Chờ thanh toán'
                       CHECK (TrangThaiThanhToan IN (N'Chờ thanh toán', N'Đã thanh toán', N'Đã hủy')),
    MaGiaoDich         varchar(100)      NULL,
    NgayMua            datetime          NOT NULL DEFAULT GETDATE(),
    NgayThanhToan      datetime          NULL,
    GhiChu             nvarchar(200)     NULL,
    CONSTRAINT PK_ChiTietDichVuDatVe PRIMARY KEY (MaCTDV),
    CONSTRAINT FK_CTDV_DatCho FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho) ON DELETE CASCADE,
    CONSTRAINT FK_CTDV_DichVu FOREIGN KEY (MaDV)     REFERENCES dbo.DichVuBoSung(MaDV)
);
GO

-- 24. Giao Dịch Thanh Toán Online (VietQR / VNPay / MoMo + Khóa tạm chống duyệt trùng)
CREATE TABLE dbo.GiaoDichThanhToan
(
    MaGiaoDich        varchar(100)  NOT NULL,
    MaDatCho          varchar(15)   NOT NULL,
    LoaiGiaoDich      varchar(20)   NOT NULL DEFAULT 'VE_MAY_BAY'
                      CHECK (LoaiGiaoDich IN ('VE_MAY_BAY', 'DICH_VU', 'DOI_VE')),
    PhuongThuc        nvarchar(50)  NOT NULL DEFAULT N'Chuyển khoản ngân hàng (VietQR)',
    SoTien            money         NOT NULL CHECK (SoTien >= 0),
    NoiDungCK         nvarchar(120) NULL,
    QrImageUrl        nvarchar(500) NULL,
    AnhChuyenKhoanUrl nvarchar(300) NULL,
    NgayGuiMinhChung  datetime      NULL,
    MaNV_Duyet        varchar(10)   NULL,
    NgayDuyet         datetime      NULL,
    LyDoTuChoi        nvarchar(255) NULL,
    TrangThai         nvarchar(30)  NOT NULL DEFAULT N'Chờ thanh toán'
                      CHECK (TrangThai IN (N'Chờ thanh toán', N'Chờ duyệt', N'Thành công', N'Thất bại', N'Đã hủy', N'Hết hạn')),
    Signature         varchar(256)  NULL,
    NgayTao           datetime      NOT NULL DEFAULT GETDATE(),
    HanThanhToan      datetime      NOT NULL,
    NgayCapNhat       datetime      NULL,
    GhiChu            nvarchar(255) NULL,
    MaNV_DangXuLy     varchar(10)   NULL,
    KhoaXuLyLuc       datetime      NULL,
    CONSTRAINT PK_GiaoDichThanhToan PRIMARY KEY (MaGiaoDich),
    CONSTRAINT FK_GDTT_DatCho FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho) ON DELETE CASCADE
);
GO

-- 25. Hóa Đơn & Hóa Đơn VAT 72h (Số VAT liên tục, Thuế suất GTGT mô phỏng & VNPay)
CREATE TABLE dbo.HoaDon
(
    MaHD               varchar(15)   NOT NULL,
    MaDatCho           varchar(15)   NOT NULL UNIQUE,
    MaNV               varchar(10)   NULL,
    NgayLap            datetime      NOT NULL DEFAULT GETDATE(),
    TienVe             money         NOT NULL DEFAULT 0 CHECK (TienVe >= 0),
    TienDichVu         money         NOT NULL DEFAULT 0 CHECK (TienDichVu >= 0),
    TongTien           money         NOT NULL CHECK (TongTien >= 0),
    PhuongThuc         nvarchar(50)  NOT NULL DEFAULT N'VietQR',
    MaGiaoDichNganHang varchar(100)  NULL,
    NgayThanhToan      datetime      NOT NULL DEFAULT GETDATE(),
    TrangThai          nvarchar(30)  NOT NULL DEFAULT N'Đã thanh toán'
                       CHECK (TrangThai IN (N'Đã thanh toán', N'Đã hủy', N'Đã hoàn tiền')),
    DaXuatHoaDon       bit           NOT NULL DEFAULT 0,
    NgayYeuCauXuatVAT  datetime      NULL,
    LoaiHoaDonVAT      nvarchar(20)  NOT NULL DEFAULT N'Cá nhân' CHECK (LoaiHoaDonVAT IN (N'Cá nhân', N'Doanh nghiệp')),
    TenCongTyVAT       nvarchar(150) NULL,
    MaSoThueVAT        varchar(20)   NULL,
    DiaChiCongTyVAT    nvarchar(250) NULL,
    EmailNhanHoaDon    varchar(100)  NULL,
    GhiChu             nvarchar(250) NULL,
    SoHoaDonVAT        varchar(30)   NULL,
    TrangThaiVAT       nvarchar(30)  NOT NULL CONSTRAINT DF_HD_TTVAT DEFAULT N'Chưa yêu cầu',
    MaNV_XuatVAT       varchar(10)   NULL,
    ThueSuatGTGT       decimal(5,2)  NULL,
    CONSTRAINT PK_HoaDon PRIMARY KEY (MaHD),
    CONSTRAINT CK_HoaDon_PhuongThuc_V4 CHECK (PhuongThuc IN (
        N'Tiền mặt', N'Chuyển khoản ngân hàng (VietQR)', N'VietQR', N'Ví MoMo', N'Ví ZaloPay',
        N'Thẻ ATM nội địa', N'VISA/MasterCard', N'Internet Banking', N'VNPay'
    )),
    CONSTRAINT FK_HoaDon_DatCho   FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho),
    CONSTRAINT FK_HoaDon_NhanVien FOREIGN KEY (MaNV)     REFERENCES dbo.NhanVien(MaNV)
);
GO

CREATE UNIQUE NONCLUSTERED INDEX UX_HoaDon_SoHoaDonVAT
ON dbo.HoaDon (SoHoaDonVAT)
WHERE SoHoaDonVAT IS NOT NULL;
GO

-- ----------------------------------------------------------------------------------------------------
-- NHÓM D: HẬU MÃI, HOÀN ĐỔI VÉ, KHIẾU NẠI, VẬN HÀNH SỰ CỐ & ĐÁNH GIÁ (9 BẢNG)
-- ----------------------------------------------------------------------------------------------------

-- 26. Yêu Cầu Hủy / Đổi Vé (Đầy đủ luồng 8 bước V3 + báo giá vé đổi V4_008)
CREATE TABLE dbo.YeuCauHuyDoiVe
(
    MaYeuCau          int IDENTITY(1,1) NOT NULL,
    MaVe              varchar(25)       NOT NULL,
    LoaiYeuCau        nvarchar(20)      NOT NULL CHECK (LoaiYeuCau IN (N'Hủy vé', N'Đổi vé')),
    NgayYeuCau        datetime          NOT NULL DEFAULT GETDATE(),
    LyDo              nvarchar(255)     NULL,
    MaChuyenBayMoi    varchar(20)       NULL,
    MaGheMoi          int               NULL,
    PhanTramHoan      decimal(5,2)      NOT NULL DEFAULT 0,
    SoTienGoc         money             NOT NULL DEFAULT 0,
    PhiPhat           money             NOT NULL DEFAULT 0,
    SoTienHoan        money             NOT NULL DEFAULT 0,
    PhiChenhLech      money             NOT NULL DEFAULT 0,
    TrangThai         nvarchar(30)      NOT NULL DEFAULT N'Đang chờ duyệt',
    MaNVXuLy          varchar(10)       NULL,
    NgayXuLy          datetime          NULL,
    GhiChu            nvarchar(200)     NULL,
    TaiKhoanNhanHoan  nvarchar(200)     NULL,
    DoSuCoChuyenBay   bit               NOT NULL CONSTRAINT DF_YC_SuCo DEFAULT 0,
    MaNVTiepNhan      varchar(10)       NULL,
    NgayTiepNhan      datetime          NULL,
    MaNVDuyet         varchar(10)       NULL,
    NgayDuyet         datetime          NULL,
    CoNgoaiLePhi      bit               NOT NULL CONSTRAINT DF_YC_NgoaiLe DEFAULT 0,
    LyDoNgoaiLe       nvarchar(300)     NULL,
    LyDoTuChoi        nvarchar(300)     NULL,
    MaGiaoDichThuThem varchar(100)      NULL,
    MaHangGheMoi      varchar(10)       NULL,
    DanhGiaSao        int               NULL,
    NhanXetKhach      nvarchar(300)     NULL,
    MaVeMoi           varchar(25)       NULL,
    GiaVeMoi          money             NULL,
    ThueVeMoi         money             NULL,
    CONSTRAINT PK_YeuCauHuyDoiVe PRIMARY KEY (MaYeuCau),
    CONSTRAINT CHK_YeuCauHuyDoiVe_TrangThai_V3 CHECK (TrangThai IN (
        N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ khách bổ sung',
        N'Chờ duyệt', N'Đang chờ duyệt', N'Đã chấp thuận', N'Chờ chi hoàn',
        N'Chờ thanh toán thêm', N'Đã hoàn tất', N'Bị từ chối', N'Khách đã hủy yêu cầu'
    )),
    CONSTRAINT FK_YeuCau_VeBay     FOREIGN KEY (MaVe)           REFERENCES dbo.VeMayBay(MaVe),
    CONSTRAINT FK_YeuCau_ChuyenMoi FOREIGN KEY (MaChuyenBayMoi) REFERENCES dbo.ChuyenBay(MaChuyenBay),
    CONSTRAINT FK_YeuCau_GheMoi    FOREIGN KEY (MaGheMoi)       REFERENCES dbo.GheNgoi(MaGhe),
    CONSTRAINT FK_YeuCau_NV        FOREIGN KEY (MaNVXuLy)       REFERENCES dbo.NhanVien(MaNV)
);
GO

-- 27. Hoàn Tiền (Thu ngân chi hoàn tiền)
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
GO

-- 28. Yêu Cầu Sửa Thông Tin Vé / Hành Khách / Liên Hệ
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
GO

-- 29. Kết Ca Thu Ngân (Mở ca / Kết ca / Đối soát)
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
    CONSTRAINT FK_KetCa_NV      FOREIGN KEY (MaNV)         REFERENCES dbo.NhanVien(MaNV),
    CONSTRAINT FK_KetCa_XacNhan FOREIGN KEY (NguoiXacNhan) REFERENCES dbo.NhanVien(MaNV)
);
GO

-- 30. Lịch Sử Trạng Thái Chuyến Bay
CREATE TABLE dbo.LichSuTrangThaiChuyenBay
(
    MaLichSu     int IDENTITY(1,1) NOT NULL,
    MaChuyenBay  varchar(20)       NOT NULL,
    TrangThaiCu  nvarchar(30)      NULL,
    TrangThaiMoi nvarchar(30)      NOT NULL,
    MaNVThucHien varchar(10)       NULL,
    LyDo         nvarchar(400)     NULL,
    NgayCapNhat  datetime          NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_LichSuTrangThaiCB PRIMARY KEY (MaLichSu),
    CONSTRAINT FK_LSTTCB_CB FOREIGN KEY (MaChuyenBay)  REFERENCES dbo.ChuyenBay(MaChuyenBay),
    CONSTRAINT FK_LSTTCB_NV FOREIGN KEY (MaNVThucHien) REFERENCES dbo.NhanVien(MaNV)
);
CREATE NONCLUSTERED INDEX IX_LSTTCB_CB ON dbo.LichSuTrangThaiChuyenBay (MaChuyenBay, NgayCapNhat DESC);
GO

-- 31. Sự Cố Chuyến Bay (Hoãn / Hủy / Đổi giờ)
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
    CONSTRAINT FK_SuCo_NV FOREIGN KEY (MaNVTao)     REFERENCES dbo.NhanVien(MaNV)
);
GO

-- 32. Khách Bị Ảnh Hưởng Bởi Sự Cố Chuyến Bay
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
    CONSTRAINT FK_KBAH_SuCo FOREIGN KEY (MaSuCo)    REFERENCES dbo.SuCoChuyenBay(MaSuCo) ON DELETE CASCADE,
    CONSTRAINT FK_KBAH_Ve   FOREIGN KEY (MaVe)      REFERENCES dbo.VeMayBay(MaVe),
    CONSTRAINT FK_KBAH_NV   FOREIGN KEY (MaNVHoTro) REFERENCES dbo.NhanVien(MaNV)
);
CREATE NONCLUSTERED INDEX IX_KBAH_SuCo ON dbo.KhachBiAnhHuong (MaSuCo, TrangThai);
GO

-- 33. Khiếu Nại Khách Hàng (V4_009 + PhanLoai/KetQua V4_010)
CREATE TABLE dbo.KhieuNai
(
    MaKhieuNai   int IDENTITY(1,1) NOT NULL,
    MaKH         varchar(10)       NOT NULL,
    MaDatCho     varchar(15)       NULL,
    MaVe         varchar(25)       NULL,
    ChuDe        nvarchar(100)     NOT NULL,
    NoiDung      nvarchar(1500)    NOT NULL,
    TrangThai    nvarchar(20)      NOT NULL DEFAULT N'Chờ tiếp nhận'
                 CHECK (TrangThai IN (N'Chờ tiếp nhận', N'Đang xử lý', N'Đã phản hồi')),
    MaNV         varchar(10)       NULL,
    PhanHoi      nvarchar(1500)    NULL,
    MaKM         varchar(20)       NULL,
    NgayGui      datetime          NOT NULL DEFAULT GETDATE(),
    NgayTiepNhan datetime          NULL,
    NgayPhanHoi  datetime          NULL,
    PhanLoai     nvarchar(30)      NOT NULL CONSTRAINT DF_KhieuNai_PhanLoai DEFAULT N'Khác'
                 CONSTRAINT CK_KhieuNai_PhanLoai CHECK (PhanLoai IN (N'Chuyến bay', N'Thanh toán', N'Hành lý', N'Chất lượng dịch vụ', N'Khác')),
    KetQua       nvarchar(30)      NULL
                 CONSTRAINT CK_KhieuNai_KetQua CHECK (KetQua IN (N'Đã giải đáp', N'Cấp voucher', N'Từ chối bồi hoàn')),
    CONSTRAINT PK_KhieuNai PRIMARY KEY (MaKhieuNai),
    CONSTRAINT FK_KhieuNai_KH  FOREIGN KEY (MaKH)     REFERENCES dbo.KhachHang(MaKH),
    CONSTRAINT FK_KhieuNai_PDC FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho),
    CONSTRAINT FK_KhieuNai_Ve  FOREIGN KEY (MaVe)     REFERENCES dbo.VeMayBay(MaVe),
    CONSTRAINT FK_KhieuNai_NV  FOREIGN KEY (MaNV)     REFERENCES dbo.NhanVien(MaNV),
    CONSTRAINT FK_KhieuNai_KM  FOREIGN KEY (MaKM)     REFERENCES dbo.KhuyenMai(MaKM)
);
CREATE INDEX IX_KhieuNai_TrangThai ON dbo.KhieuNai(TrangThai, NgayGui DESC);
CREATE INDEX IX_KhieuNai_Khach     ON dbo.KhieuNai(MaKH, NgayGui DESC);
GO

-- 34. Đánh Giá Chuyến Bay (Hỗ trợ chống trùng theo vé & phản hồi từ Admin)
CREATE TABLE dbo.DanhGiaChuyenBay
(
    MaDanhGia        int IDENTITY(1,1) NOT NULL,
    MaKH             varchar(10)       NOT NULL,
    MaChuyenBay      varchar(20)       NOT NULL,
    SoSao            int               NOT NULL CHECK (SoSao BETWEEN 1 AND 5),
    NoiDung          nvarchar(500)     NULL,
    NgayDanhGia      datetime          NOT NULL DEFAULT GETDATE(),
    MaVe             varchar(25)       NULL,
    PhanHoiAdmin     nvarchar(500)     NULL,
    MaNVPhanHoi      varchar(10)       NULL,
    TrangThaiHienThi bit               NOT NULL CONSTRAINT DF_DG_HienThi DEFAULT 1,
    CONSTRAINT PK_DanhGia PRIMARY KEY (MaDanhGia),
    CONSTRAINT FK_DanhGia_KH     FOREIGN KEY (MaKH)        REFERENCES dbo.KhachHang(MaKH),
    CONSTRAINT FK_DanhGia_Chuyen FOREIGN KEY (MaChuyenBay) REFERENCES dbo.ChuyenBay(MaChuyenBay)
);
GO

-- ----------------------------------------------------------------------------------------------------
-- NHÓM E: CHAT HỖ TRỢ REALTIME, TRẢI NGHIỆM KHÁCH HÀNG & HẠ TẦNG TRUY VẾT / SLA (12 BẢNG)
-- ----------------------------------------------------------------------------------------------------

-- 35. Phòng Chat Hỗ Trợ Trực Tuyến (UNIQUE(MaKH): mỗi khách đúng 1 hộp chat)
CREATE TABLE dbo.PhongChat
(
    MaPhong            int IDENTITY(1,1) NOT NULL,
    MaKH               varchar(10)       NOT NULL,
    TrangThai          nvarchar(30)      NOT NULL DEFAULT N'Mới'
                       CHECK (TrangThai IN (N'Mới', N'Đang xử lý', N'Chờ khách', N'Đã giải quyết')),
    MaNVPhuTrach       varchar(10)       NULL,
    ChuDe              nvarchar(80)      NULL,
    MaDatChoLienQuan   varchar(15)       NULL,
    NgayTao            datetime          NOT NULL DEFAULT GETDATE(),
    TinNhanCuoiLuc     datetime          NULL,
    TinNhanCuoiNoiDung nvarchar(300)     NULL,
    SoChuaDocKH        int               NOT NULL DEFAULT 0,
    SoChuaDocNV        int               NOT NULL DEFAULT 0,
    DanhGiaSao         int               NULL CHECK (DanhGiaSao BETWEEN 1 AND 5),
    NhanXet            nvarchar(500)     NULL,
    PhanHoiDauTienLuc  datetime          NULL,
    CONSTRAINT PK_PhongChat PRIMARY KEY (MaPhong),
    CONSTRAINT UQ_PhongChat_MaKH UNIQUE (MaKH),
    CONSTRAINT FK_PhongChat_KH FOREIGN KEY (MaKH)         REFERENCES dbo.KhachHang(MaKH),
    CONSTRAINT FK_PhongChat_NV FOREIGN KEY (MaNVPhuTrach) REFERENCES dbo.NhanVien(MaNV)
);
CREATE NONCLUSTERED INDEX IX_PhongChat_Staff ON dbo.PhongChat (MaNVPhuTrach, TrangThai, TinNhanCuoiLuc DESC);
GO

-- 36. Tin Nhắn Chat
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
GO

-- 37. Mẫu Trả Lời Nhanh CSKH
CREATE TABLE dbo.MauTraLoiNhanh
(
    MaMau     int IDENTITY(1,1) NOT NULL,
    TieuDe    nvarchar(100)     NOT NULL,
    NoiDung   nvarchar(1000)    NOT NULL,
    MaVaiTro  int               NULL,
    TrangThai bit               NOT NULL DEFAULT 1,
    CONSTRAINT PK_MauTraLoiNhanh PRIMARY KEY (MaMau)
);
GO

-- 38. Hành Khách Lưu Sẵn
CREATE TABLE dbo.HanhKhachLuuSan
(
    MaHKLuu       int IDENTITY(1,1) NOT NULL,
    MaKH          varchar(10)       NOT NULL,
    GioiTinh      nvarchar(10)      NOT NULL DEFAULT N'Nam',
    TenHanhKhach  nvarchar(60)      NOT NULL,
    LoaiHanhKhach nvarchar(20)      NOT NULL DEFAULT N'Người lớn',
    NgaySinh      date              NOT NULL,
    LoaiGiayTo    nvarchar(30)      NOT NULL DEFAULT N'CCCD',
    SoGiayTo      varchar(30)       NOT NULL,
    HanHoChieu    date              NULL,
    QuocTich      nvarchar(50)      NOT NULL DEFAULT N'Việt Nam',
    NgayTao       datetime          NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_HanhKhachLuuSan PRIMARY KEY (MaHKLuu),
    CONSTRAINT FK_HKLS_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH) ON DELETE CASCADE
);
CREATE NONCLUSTERED INDEX IX_HKLS_KH ON dbo.HanhKhachLuuSan (MaKH);
GO

-- 39. Theo Dõi Giá (Cảnh báo giá tuyến - ngày)
CREATE TABLE dbo.TheoDoiGia
(
    MaTheoDoi   int IDENTITY(1,1) NOT NULL,
    MaKH        varchar(10)       NOT NULL,
    MaSanBayDi  varchar(10)       NOT NULL,
    MaSanBayDen varchar(10)       NOT NULL,
    NgayBay     date              NOT NULL,
    GiaMucTieu  money             NOT NULL,
    GiaGanNhat  money             NULL,
    DaThongBao  bit               NOT NULL DEFAULT 0,
    NgayTao     datetime          NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_TheoDoiGia PRIMARY KEY (MaTheoDoi),
    CONSTRAINT FK_TDG_KH FOREIGN KEY (MaKH) REFERENCES dbo.KhachHang(MaKH) ON DELETE CASCADE
);
GO

-- 40. Nhắc Nhở Chuyến Bay Đã Gửi (Chống gửi trùng 24H / 3H)
CREATE TABLE dbo.NhacNhoChuyenBayDaGui
(
    MaVe     varchar(25) NOT NULL,
    LoaiNhac varchar(20) NOT NULL, -- '24H' | '3H'
    NgayGui  datetime    NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_NhacNhoDaGui PRIMARY KEY (MaVe, LoaiNhac)
);
GO

-- 41. Thông Báo (In-App + Realtime SignalR)
CREATE TABLE dbo.ThongBao
(
    MaThongBao    bigint IDENTITY(1,1) NOT NULL,
    LoaiNguoiNhan varchar(5)           NOT NULL CHECK (LoaiNguoiNhan IN ('KH', 'NV')),
    MaNguoiNhan   varchar(10)          NOT NULL,
    LoaiThongBao  varchar(40)          NOT NULL DEFAULT 'HE_THONG',
    TieuDe        nvarchar(200)        NOT NULL,
    NoiDung       nvarchar(1000)       NOT NULL,
    DuongDan      nvarchar(300)        NULL,
    MaThamChieu   varchar(50)          NULL,
    MucDo         nvarchar(20)         NOT NULL DEFAULT N'Thông tin'
                  CHECK (MucDo IN (N'Thông tin', N'Cảnh báo', N'Khẩn')),
    DaDoc         bit                  NOT NULL DEFAULT 0,
    NgayTao       datetime             NOT NULL DEFAULT GETDATE(),
    NgayDoc       datetime             NULL,
    CONSTRAINT PK_ThongBao PRIMARY KEY (MaThongBao)
);
CREATE NONCLUSTERED INDEX IX_ThongBao_Recipient
ON dbo.ThongBao (LoaiNguoiNhan, MaNguoiNhan, DaDoc, NgayTao DESC);
GO

-- 42. Hàng Đợi Email (SMTP hoặc Mô phỏng Demo)
CREATE TABLE dbo.HangDoiEmail
(
    MaEmail     bigint IDENTITY(1,1) NOT NULL,
    DenEmail    varchar(150)         NOT NULL,
    TieuDe      nvarchar(250)        NOT NULL,
    NoiDungHtml nvarchar(MAX)        NOT NULL,
    TrangThai   nvarchar(30)         NOT NULL DEFAULT N'Chờ gửi'
                CHECK (TrangThai IN (N'Chờ gửi', N'Đã gửi', N'Đã mô phỏng gửi', N'Lỗi')),
    SoLanThu    int                  NOT NULL DEFAULT 0,
    NgayTao     datetime             NOT NULL DEFAULT GETDATE(),
    NgayGui     datetime             NULL,
    LoiGanNhat  nvarchar(500)        NULL,
    CONSTRAINT PK_HangDoiEmail PRIMARY KEY (MaEmail)
);
CREATE NONCLUSTERED INDEX IX_HangDoiEmail_Status ON dbo.HangDoiEmail (TrangThai, NgayTao ASC);
GO

-- 43. Nhật Ký Hệ Thống (Audit Log toàn hệ thống)
CREATE TABLE dbo.NhatKyHeThong
(
    MaNhatKy          bigint IDENTITY(1,1) NOT NULL,
    LoaiNguoiThucHien varchar(15)          NOT NULL, -- KH | NV | HE_THONG | ANONYMOUS
    MaNguoiThucHien   varchar(30)          NULL,
    TenNguoiThucHien  nvarchar(120)        NULL,
    HanhDong          varchar(80)          NOT NULL,
    BangTacDong       varchar(60)          NOT NULL,
    KhoaBanGhi        varchar(80)          NULL,
    GiaTriCu          nvarchar(MAX)        NULL,
    GiaTriMoi         nvarchar(MAX)        NULL,
    DiaChiIP          varchar(64)          NULL,
    NgayTao           datetime             NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_NhatKyHeThong PRIMARY KEY (MaNhatKy)
);
CREATE NONCLUSTERED INDEX IX_NhatKy_NgayTao ON dbo.NhatKyHeThong (NgayTao DESC);
CREATE NONCLUSTERED INDEX IX_NhatKy_Target  ON dbo.NhatKyHeThong (BangTacDong, KhoaBanGhi);
GO

-- 44. Phân Công Xử Lý (Phân công công việc + SLA dùng chung, hỗ trợ cả KHIEU_NAI V4)
CREATE TABLE dbo.PhanCongXuLy
(
    MaPhanCong      int IDENTITY(1,1) NOT NULL,
    LoaiDoiTuong    varchar(40)       NOT NULL,
    MaDoiTuong      varchar(50)       NOT NULL,
    MaNVPhanCong    varchar(10)       NULL,
    MaNVDuocGiao    varchar(10)       NULL,
    NgayGiao        datetime          NOT NULL DEFAULT GETDATE(),
    HanXuLy         datetime          NOT NULL,
    TrangThai       nvarchar(30)      NOT NULL DEFAULT N'Đã giao'
                    CHECK (TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Chờ khách bổ sung', N'Hoàn tất', N'Chuyển giao', N'Quá hạn')),
    NgayTiepNhan    datetime          NULL,
    NgayHoanTat     datetime          NULL,
    DaCanhBaoQuaHan bit               NOT NULL DEFAULT 0,
    GhiChu          nvarchar(500)     NULL,
    CONSTRAINT PK_PhanCongXuLy PRIMARY KEY (MaPhanCong),
    CONSTRAINT CK_PhanCongXuLy_Loai_V4 CHECK (LoaiDoiTuong IN (
        'HUY_DOI_VE', 'HOAN_TIEN', 'DUYET_CHUYEN_KHOAN', 'SUA_THONG_TIN',
        'CHAT_HO_TRO', 'SU_CO_CHUYEN_BAY', 'XUAT_VAT', 'KHIEU_NAI'
    )),
    CONSTRAINT FK_PCXL_NVGiao FOREIGN KEY (MaNVPhanCong) REFERENCES dbo.NhanVien(MaNV),
    CONSTRAINT FK_PCXL_NVNhan FOREIGN KEY (MaNVDuocGiao) REFERENCES dbo.NhanVien(MaNV)
);
CREATE NONCLUSTERED INDEX IX_PCXL_Assignee ON dbo.PhanCongXuLy (MaNVDuocGiao, TrangThai, HanXuLy);
CREATE NONCLUSTERED INDEX IX_PCXL_Object   ON dbo.PhanCongXuLy (LoaiDoiTuong, MaDoiTuong, TrangThai);
GO

-- 45. Lịch Sử Xử Lý Yêu Cầu (Timeline dùng chung)
CREATE TABLE dbo.LichSuXuLyYeuCau
(
    MaLichSu          bigint IDENTITY(1,1) NOT NULL,
    LoaiDoiTuong      varchar(40)          NOT NULL,
    MaDoiTuong        varchar(50)          NOT NULL,
    LoaiNguoiThucHien varchar(15)          NOT NULL, -- KH | NV | HE_THONG
    MaNguoiThucHien   varchar(20)          NULL,
    TenNguoiThucHien  nvarchar(120)        NOT NULL,
    HanhDong          nvarchar(150)        NOT NULL,
    TrangThaiMoi      nvarchar(50)         NULL,
    GhiChu            nvarchar(1000)       NULL,
    CongKhaiChoKhach  bit                  NOT NULL DEFAULT 1,
    NgayTao           datetime             NOT NULL DEFAULT GETDATE(),
    CONSTRAINT PK_LichSuXuLyYeuCau PRIMARY KEY (MaLichSu)
);
CREATE NONCLUSTERED INDEX IX_LSXL_Object ON dbo.LichSuXuLyYeuCau (LoaiDoiTuong, MaDoiTuong, NgayTao ASC);
GO

-- 46. Chứng Từ Xác Thực (Xác thực mã QR /Verify/{ma})
CREATE TABLE dbo.ChungTuXacThuc
(
    MaXacThuc    varchar(40)    NOT NULL,
    LoaiChungTu  varchar(40)    NOT NULL,
    MaThamChieu  varchar(50)    NOT NULL,
    TieuDe       nvarchar(200)  NOT NULL,
    NguoiLap     nvarchar(120)  NULL,
    NguoiDuyet   nvarchar(120)  NULL,
    NguoiNhan    nvarchar(120)  NULL,
    TongTien     money          NULL,
    NgayPhatHanh datetime       NOT NULL DEFAULT GETDATE(),
    DuLieuTomTat nvarchar(1000) NULL,
    CONSTRAINT PK_ChungTuXacThuc PRIMARY KEY (MaXacThuc)
);
CREATE NONCLUSTERED INDEX IX_ChungTuXacThuc_Ref ON dbo.ChungTuXacThuc (LoaiChungTu, MaThamChieu);
GO

-- ====================================================================================================
-- PHẦN 2: USER-DEFINED TABLE TYPES (2 KIỂU BẢNG CHO ĐẶT VÉ & TÍNH VOUCHER)
-- ====================================================================================================

CREATE TYPE dbo.ChiTietDatVe_Type AS TABLE
(
    HuongBay       varchar(10),
    ThuTuChang     int,
    MaChuyenBay    varchar(20),
    MaGhe          int,
    MaHangGhe      varchar(10),
    TenHanhKhach   nvarchar(60),
    NgaySinh       date,
    CCCD_HanhKhach varchar(30),
    LoaiGiayTo     nvarchar(30),
    SoGiayTo       varchar(30),
    HanHoChieu     date,
    QuocTich       nvarchar(50),
    LoaiHanhKhach  nvarchar(20),
    NguoiLonDiCung nvarchar(60),
    GiaCoBan       money,
    ThuePhi        money,
    GiaVe          money
);
GO

CREATE TYPE dbo.VoucherTicket_Type AS TABLE
(
    MaChuyenBay varchar(20),
    MaHangGhe   varchar(10),
    MaGhe       int NULL
);
GO

-- ====================================================================================================
-- PHẦN 3: VIEWS BÁO CÁO & TRA CỨU (6 VIEWS - BẢN V4 CUỐI CÙNG)
-- ====================================================================================================

CREATE VIEW dbo.vw_GheGiuChoDoiVe AS
SELECT y.MaChuyenBayMoi, y.MaGheMoi, y.MaYeuCau
FROM dbo.YeuCauHuyDoiVe y
JOIN dbo.GiaoDichThanhToan g ON g.MaGiaoDich = y.MaGiaoDichThuThem
WHERE y.TrangThai = N'Chờ thanh toán thêm' AND g.LoaiGiaoDich = 'DOI_VE'
  AND (g.TrangThai = N'Chờ duyệt' OR (g.TrangThai = N'Chờ thanh toán' AND g.HanThanhToan >= GETDATE()));
GO

CREATE FUNCTION dbo.fn_LayThuePhi(@LoaiHanhKhach nvarchar(30), @QuocTe bit)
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

CREATE VIEW dbo.vw_DanhSachChuyenBayChiTiet AS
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

CREATE VIEW vw_LichSuDatVeKhachHang AS
SELECT
    pdc.MaDatCho,
    pdc.NgayDat,
    pdc.LoaiHanhTrinh,
    pdc.MaDatChoLienKet,
    pdc.LaHanhTrinhQuaCanh,
    pdc.NguoiLienHe,
    pdc.SDTLienHe,
    pdc.EmailLienHe,
    kh.MaKH,
    kh.TenKH,
    kh.SDT,
    kh.Email,
    pdc.TongTienGoc,
    pdc.TienGiam,
    pdc.TongTienSauGiam,
    pdc.HanThanhToan,
    CASE WHEN pdc.HanThanhToan > GETDATE() THEN DATEDIFF(SECOND, GETDATE(), pdc.HanThanhToan) ELSE 0 END AS RemainingSeconds,
    pdc.TrangThai AS TrangThaiDonHang,
    hd.MaHD,
    hd.PhuongThuc AS PhuongThucThanhToan,
    hd.NgayThanhToan,
    hd.MaGiaoDichNganHang,
    ISNULL(hd.DaXuatHoaDon, 0) AS DaXuatHoaDon,
    ISNULL((
        SELECT SUM(dv.ThanhTien)
        FROM ChiTietDichVuDatVe dv
        WHERE dv.MaDatCho = pdc.MaDatCho AND dv.TrangThaiThanhToan = N'Đã thanh toán'
    ), 0) AS TienDichVuThem,
    CASE
        WHEN hd.NgayThanhToan IS NOT NULL AND (
            DATEDIFF(MINUTE, hd.NgayThanhToan, GETDATE()) <= 4320
            OR EXISTS (
                SELECT 1 FROM ChiTietDichVuDatVe dv2
                WHERE dv2.MaDatCho = pdc.MaDatCho
                  AND dv2.TrangThaiThanhToan = N'Đã thanh toán'
                  AND dv2.NgayThanhToan IS NOT NULL
                  AND DATEDIFF(MINUTE, dv2.NgayThanhToan, GETDATE()) <= 4320
            )
        ) THEN 1 ELSE 0
    END AS DuocXuatHoaDon72h
FROM PhieuDatCho pdc
JOIN KhachHang kh ON pdc.MaKH = kh.MaKH
LEFT JOIN HoaDon hd ON pdc.MaDatCho = hd.MaDatCho;
GO

CREATE VIEW vw_ChiTietVeVaHanhKhach AS
SELECT
    v.MaVe,
    v.MaDatCho,
    v.HuongBay,
    v.ThuTuChang,
    v.TenHanhKhach,
    v.NgaySinh,
    v.CCCD_HanhKhach,
    v.LoaiGiayTo,
    v.SoGiayTo,
    v.HanHoChieu,
    v.QuocTich,
    v.LoaiHanhKhach,
    v.NguoiLonDiCung,
    v.GiaCoBan,
    v.ThuePhi,
    v.PhiChonGhe,
    v.GiaVe,
    v.TrangThai AS TrangThaiVe,
    hg.MaHangGhe,
    hg.TenHangGhe,
    ISNULL(gn.MaGhe, 0) AS MaGhe,
    ISNULL(gn.SoGhe, 'INF') AS SoGhe,
    cb.MaChuyenBay,
    hhk.MaHang,
    hhk.TenHang AS HangBay,
    sbDi.MaSanBay   AS MaSanBayDi,
    sbDi.TenSanBay  AS SanBayDi,
    sbDi.ThanhPho   AS ThanhPhoDi,
    sbDi.QuocGia    AS QuocGiaDi,
    sbDen.MaSanBay  AS MaSanBayDen,
    sbDen.TenSanBay AS SanBayDen,
    sbDen.ThanhPho  AS ThanhPhoDen,
    sbDen.QuocGia   AS QuocGiaDen,
    sbDen.HinhAnhUrl AS HinhAnhDiemDen,
    cb.NgayGioBay,
    cb.NgayGioDenDK
FROM VeMayBay v
JOIN HangGhe hg ON v.MaHangGhe = hg.MaHangGhe
LEFT JOIN GheNgoi gn ON v.MaGhe = gn.MaGhe
JOIN ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
JOIN MayBay mb ON cb.MaMayBay = mb.MaMayBay
JOIN HangHangKhong hhk ON mb.MaHang = hhk.MaHang
JOIN TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
JOIN SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
JOIN SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay;
GO

CREATE VIEW vw_BaoCaoDoanhThuTheoHang AS
SELECT
    hhk.MaHang,
    hhk.TenHang,
    COUNT(DISTINCT v.MaVe) AS TongSoVeDaBan,
    ISNULL(SUM(v.GiaVe), 0) AS TongDoanhThuVe
FROM HangHangKhong hhk
LEFT JOIN MayBay mb ON hhk.MaHang = mb.MaHang
LEFT JOIN ChuyenBay cb ON mb.MaMayBay = cb.MaMayBay
LEFT JOIN VeMayBay v ON cb.MaChuyenBay = v.MaChuyenBay AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
GROUP BY hhk.MaHang, hhk.TenHang;
GO

CREATE VIEW vw_TopTuyenBayDatNhieuNhat AS
SELECT TOP 10
    tb.MaTuyenBay,
    sbDi.ThanhPho + N' -> ' + sbDen.ThanhPho AS ChangBay,
    COUNT(v.MaVe) AS SoLuongVeBan,
    SUM(v.GiaVe)  AS TongDoanhThu
FROM TuyenBay tb
JOIN SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
JOIN SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay
JOIN ChuyenBay cb ON tb.MaTuyenBay = cb.MaTuyenBay
JOIN VeMayBay v ON cb.MaChuyenBay = v.MaChuyenBay
WHERE v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')
GROUP BY tb.MaTuyenBay, sbDi.ThanhPho, sbDen.ThanhPho
ORDER BY SoLuongVeBan DESC;
GO

-- ====================================================================================================
-- PHẦN 4: USER-DEFINED FUNCTIONS (6 HÀM - BẢN V4_010 CUỐI CÙNG)
-- ====================================================================================================

CREATE FUNCTION fn_TinhGiaVeThucTe
(
    @GiaCoBan  money,
    @MaHangGhe varchar(10)
)
RETURNS money
AS
BEGIN
    DECLARE @HeSo decimal(4,2) = 1.00;
    SELECT @HeSo = ISNULL(HeSoGia, 1.00) FROM HangGhe WHERE MaHangGhe = @MaHangGhe;
    RETURN ROUND(@GiaCoBan * @HeSo, -3);
END;
GO

CREATE FUNCTION dbo.fn_TinhTienHoanTaiThoiDiem (@MaVe varchar(25), @Now datetime)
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
            WHEN @NgayGioBay > DATEADD(HOUR, 72, @Now) THEN 80.00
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

CREATE FUNCTION dbo.fn_TinhTienHoanTraHuyVe (@MaVe varchar(25))
RETURNS @KetQua TABLE (GiaVeGoc money, GioConLai decimal(10,2), PhanTramHoan decimal(5,2), SoTienHoan money, PhiPhat money)
AS
BEGIN
    INSERT @KetQua SELECT GiaVeGoc,GioConLai,PhanTramHoan,SoTienHoan,PhiPhat
    FROM dbo.fn_TinhTienHoanTaiThoiDiem(@MaVe,GETDATE());
    RETURN;
END;
GO

CREATE FUNCTION fn_DemSoGheTrongTheoHang
(
    @MaChuyenBay varchar(20),
    @MaHangGhe   varchar(10)
)
RETURNS int
AS
BEGIN
    DECLARE @SoGheTrong int = 0;
    DECLARE @MaMayBay varchar(15);
    SELECT @MaMayBay = MaMayBay FROM ChuyenBay WHERE MaChuyenBay = @MaChuyenBay;

    SELECT @SoGheTrong = COUNT(*)
    FROM GheNgoi g
    WHERE g.MaMayBay = @MaMayBay
      AND (g.MaHangGhe = @MaHangGhe OR (@MaHangGhe IN ('BUS','FIR') AND g.MaHangGhe IN ('BUS','FIR')))
      AND g.TrangThai = 1
      AND NOT EXISTS (SELECT 1 FROM dbo.vw_GheGiuChoDoiVe x
           WHERE x.MaChuyenBayMoi = @MaChuyenBay AND x.MaGheMoi = g.MaGhe)
      AND NOT EXISTS (
          SELECT 1 FROM VeMayBay v
          WHERE v.MaChuyenBay = @MaChuyenBay
            AND v.MaGhe = g.MaGhe
            AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
      );
    RETURN ISNULL(@SoGheTrong, 0);
END;
GO

-- ====================================================================================================
-- PHẦN 5: TRIGGERS ĐỒNG BỘ GHẾ TRỐNG, TỔNG TIỀN, VOUCHER, THUẾ GTGT & DỊCH VỤ (6 TRIGGERS)
-- ====================================================================================================

CREATE TRIGGER trg_VeMayBay_AfterInsert
ON VeMayBay AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (
        SELECT 1
        FROM inserted i
        JOIN VeMayBay v ON i.MaChuyenBay = v.MaChuyenBay AND i.MaGhe = v.MaGhe
        WHERE i.MaGhe IS NOT NULL
          AND v.MaVe <> i.MaVe
          AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
    )
    BEGIN
        RAISERROR(N'Ghế vừa có hành khách khác đặt hoặc giữ chỗ. Vui lòng chọn ghế khác!', 16, 1);
        ROLLBACK TRANSACTION;
        RETURN;
    END

    UPDATE cb
    SET cb.SoGheTrong = CASE WHEN cb.SoGheTrong - cnt.SoLuong < 0 THEN 0 ELSE cb.SoGheTrong - cnt.SoLuong END
    FROM ChuyenBay cb
    JOIN (
        SELECT MaChuyenBay, COUNT(*) AS SoLuong
        FROM inserted
        WHERE MaGhe IS NOT NULL
          AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
        GROUP BY MaChuyenBay
    ) cnt ON cb.MaChuyenBay = cnt.MaChuyenBay;

    UPDATE ChuyenBay
    SET TrangThai = N'Hết vé'
    WHERE SoGheTrong <= 0
      AND TrangThai = N'Đang mở bán'
      AND MaChuyenBay IN (SELECT DISTINCT MaChuyenBay FROM inserted);
END;
GO

CREATE TRIGGER trg_VeMayBay_AfterUpdate
ON VeMayBay AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    -- Hoàn ghế trống khi vé chuyển từ trạng thái giữ/xuất/check-in sang Đã hủy hoặc Đã đổi
    IF EXISTS (
        SELECT 1 FROM inserted i
        JOIN deleted d ON i.MaVe = d.MaVe
        WHERE i.MaGhe IS NOT NULL
          AND d.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
          AND i.TrangThai IN (N'Đã hủy', N'Đã đổi')
    )
    BEGIN
        UPDATE cb
        SET cb.SoGheTrong = CASE WHEN cb.SoGheTrong + huy.SoLuong > mb.TongSoGhe THEN mb.TongSoGhe ELSE cb.SoGheTrong + huy.SoLuong END,
            cb.TrangThai = CASE WHEN cb.TrangThai = N'Hết vé' AND cb.NgayGioBay > GETDATE() THEN N'Đang mở bán' ELSE cb.TrangThai END
        FROM ChuyenBay cb
        JOIN MayBay mb ON cb.MaMayBay = mb.MaMayBay
        JOIN (
            SELECT i.MaChuyenBay, COUNT(*) AS SoLuong
            FROM inserted i
            JOIN deleted d ON i.MaVe = d.MaVe
            WHERE i.MaGhe IS NOT NULL
              AND d.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
              AND i.TrangThai IN (N'Đã hủy', N'Đã đổi')
            GROUP BY i.MaChuyenBay
        ) huy ON cb.MaChuyenBay = huy.MaChuyenBay;
    END
END;
GO

CREATE TRIGGER trg_CapNhatTongTienPhieuDatCho
ON VeMayBay AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @BangMaDatCho TABLE (MaDatCho varchar(15) PRIMARY KEY);
    INSERT INTO @BangMaDatCho (MaDatCho)
    SELECT MaDatCho FROM inserted
    UNION
    SELECT MaDatCho FROM deleted;

    UPDATE p
    SET p.TongTienGoc = ISNULL((
            SELECT SUM(v.GiaVe) FROM VeMayBay v
            WHERE v.MaDatCho = p.MaDatCho AND v.TrangThai <> N'Đã hủy'
        ), 0)
    FROM PhieuDatCho p
    JOIN @BangMaDatCho b ON p.MaDatCho = b.MaDatCho;

    UPDATE p
    SET p.TongTienSauGiam = CASE
            WHEN p.TongTienGoc - p.TienGiam < 0 THEN 0
            ELSE p.TongTienGoc - p.TienGiam
        END
    FROM PhieuDatCho p
    JOIN @BangMaDatCho b ON p.MaDatCho = b.MaDatCho;
END;
GO

CREATE TRIGGER dbo.tr_VoucherTheoThanhToan
ON dbo.PhieuDatCho AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(TrangThai) RETURN;

    DECLARE @Changed TABLE (MaKM varchar(20), TrangThai nvarchar(20));
    UPDATE ls
    SET TrangThai = CASE WHEN i.TrangThai = N'Đã thanh toán' THEN N'Đã dùng' ELSE N'Hoàn lại' END,
        NgayDung = CASE WHEN i.TrangThai = N'Đã thanh toán' THEN GETDATE() ELSE ls.NgayDung END
    OUTPUT inserted.MaKM, inserted.TrangThai INTO @Changed
    FROM dbo.LichSuDungKhuyenMai ls
    JOIN inserted i ON i.MaDatCho = ls.MaDatCho
    JOIN deleted d ON d.MaDatCho = i.MaDatCho
    WHERE ls.TrangThai = N'Đang giữ' AND i.TrangThai <> d.TrangThai
      AND i.TrangThai IN (N'Đã thanh toán',N'Hết hạn giữ chỗ',N'Đã hủy');
    UPDATE km
    SET SoLuong = km.SoLuong + c.HoanLai, SoLuongDaDung = km.SoLuongDaDung + c.DaDung
    FROM dbo.KhuyenMai km JOIN (
        SELECT MaKM, SUM(CASE WHEN TrangThai = N'Hoàn lại' THEN 1 ELSE 0 END) HoanLai,
                     SUM(CASE WHEN TrangThai = N'Đã dùng' THEN 1 ELSE 0 END) DaDung
        FROM @Changed GROUP BY MaKM
    ) c ON c.MaKM = km.MaKM;
END;
GO

CREATE TRIGGER dbo.tr_HoaDonThueSuatMoPhong
ON dbo.HoaDon AFTER INSERT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Rate decimal(5,2) = (SELECT TRY_CONVERT(decimal(5,2),GiaTri)
        FROM dbo.CauHinhHeThong WHERE MaCauHinh='VAT_DEMO_RATE');
    IF @Rate BETWEEN 0 AND 100
        UPDATE h SET ThueSuatGTGT=@Rate FROM dbo.HoaDon h JOIN inserted i ON h.MaHD=i.MaHD
        WHERE h.ThueSuatGTGT IS NULL;
END;
GO

CREATE TRIGGER dbo.tr_HuyDichVuDonKetThuc
ON dbo.PhieuDatCho AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(TrangThai)
        UPDATE d SET TrangThaiThanhToan=N'Đã hủy'
        FROM dbo.ChiTietDichVuDatVe d JOIN inserted i ON i.MaDatCho=d.MaDatCho
        JOIN deleted old ON old.MaDatCho=i.MaDatCho
        WHERE i.TrangThai IN (N'Đã hủy',N'Hết hạn giữ chỗ') AND i.TrangThai<>old.TrangThai
            AND d.TrangThaiThanhToan=N'Chờ thanh toán';
END;
GO

-- ====================================================================================================
-- PHẦN 6: STORED PROCEDURES NGHIỆP VỤ & CONCURRENCY (21 THỦ TỤC - BẢN V4_010 CUỐI CÙNG)
-- ====================================================================================================

CREATE PROCEDURE sp_TimChuyenQuaCanh
    @MaSanBayDi  varchar(10),
    @MaSanBayDen varchar(10),
    @NgayBay     date,
    @SoHanhKhach int = 1,
    @MaHang      varchar(10) = NULL,
    @NgayDen     date = NULL,
    @MaHangGhe   varchar(10) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (CASE WHEN @NgayDen IS NULL THEN 30 ELSE 2147483647 END)
        cb1.MaChuyenBay AS Chuyen1_Ma,
        hhk1.MaHang     AS Chuyen1_MaHang,
        hhk1.TenHang    AS Chuyen1_Hang,
        cb1.NgayGioBay  AS Chuyen1_GioDi,
        cb1.NgayGioDenDK AS Chuyen1_GioDen,
        cb1.ThoiGianBay AS Chuyen1_ThoiGianBay,
        cb1.GiaVeCoBan  AS Chuyen1_GiaCoBan,
        dbo.fn_TinhGiaVeThucTe(cb1.GiaVeCoBan, COALESCE(@MaHangGhe, 'ECO')) +
           dbo.fn_TinhGiaVeThucTe(cb2.GiaVeCoBan, COALESCE(@MaHangGhe, 'ECO')) AS GiaLich,
        cb1.NgayGioBay AS NgayLich,
        cb1.SoGheTrong  AS Chuyen1_SoGheTrong,

        sbHub.MaSanBay  AS Hub_MaSanBay,
        sbHub.TenSanBay AS Hub_TenSanBay,
        sbHub.ThanhPho  AS Hub_ThanhPho,
        DATEDIFF(MINUTE, cb1.NgayGioDenDK, cb2.NgayGioBay) AS ThoiGianNoiChuyenPhut,

        cb2.MaChuyenBay AS Chuyen2_Ma,
        hhk2.MaHang     AS Chuyen2_MaHang,
        hhk2.TenHang    AS Chuyen2_Hang,
        cb2.NgayGioBay  AS Chuyen2_GioDi,
        cb2.NgayGioDenDK AS Chuyen2_GioDen,
        cb2.ThoiGianBay AS Chuyen2_ThoiGianBay,
        cb2.GiaVeCoBan  AS Chuyen2_GiaCoBan,
        cb2.SoGheTrong  AS Chuyen2_SoGheTrong,

        sbDi.MaSanBay   AS MaSanBayDi,
        sbDi.ThanhPho   AS ThanhPhoDi,
        sbDi.QuocGia    AS QuocGiaDi,
        sbDen.MaSanBay  AS MaSanBayDen,
        sbDen.ThanhPho  AS ThanhPhoDen,
        sbDen.QuocGia   AS QuocGiaDen,
        sbDen.HinhAnhUrl AS HinhAnhDiemDen,
        CAST(CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' OR sbHub.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS bit) AS LaTuyenQuocTe,
        DATEDIFF(MINUTE, cb1.NgayGioBay, cb2.NgayGioDenDK) AS TongThoiGianHanhTrinhPhut,
        (cb1.GiaVeCoBan + cb2.GiaVeCoBan) AS TongGiaVeCoBan,
        CAST((cb1.GiaVeCoBan + cb2.GiaVeCoBan) + CASE WHEN sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam' THEN 700000 ELSE 300000 END AS money) AS TongGiaHienThiTu
    FROM ChuyenBay cb1
    JOIN TuyenBay tb1     ON cb1.MaTuyenBay = tb1.MaTuyenBay
    JOIN SanBay sbDi      ON tb1.MaSanBayDi = sbDi.MaSanBay
    JOIN SanBay sbHub     ON tb1.MaSanBayDen = sbHub.MaSanBay
    JOIN MayBay mb1       ON cb1.MaMayBay = mb1.MaMayBay
    JOIN HangHangKhong hhk1 ON mb1.MaHang = hhk1.MaHang

    JOIN TuyenBay tb2     ON tb2.MaSanBayDi = sbHub.MaSanBay AND tb2.MaSanBayDen = @MaSanBayDen
    JOIN ChuyenBay cb2    ON cb2.MaTuyenBay = tb2.MaTuyenBay
    JOIN SanBay sbDen     ON tb2.MaSanBayDen = sbDen.MaSanBay
    JOIN MayBay mb2       ON cb2.MaMayBay = mb2.MaMayBay
    JOIN HangHangKhong hhk2 ON mb2.MaHang = hhk2.MaHang
    WHERE tb1.MaSanBayDi = @MaSanBayDi
      AND sbHub.MaSanBay <> @MaSanBayDi
      AND sbHub.MaSanBay <> @MaSanBayDen
      AND cb1.NgayGioBay >= @NgayBay AND cb1.NgayGioBay < DATEADD(DAY, 1, COALESCE(@NgayDen, @NgayBay))
      AND (@MaHangGhe IS NULL OR (
          dbo.fn_DemSoGheTrongTheoHang(cb1.MaChuyenBay, @MaHangGhe) >= @SoHanhKhach AND
          dbo.fn_DemSoGheTrongTheoHang(cb2.MaChuyenBay, @MaHangGhe) >= @SoHanhKhach))
      AND cb1.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
      AND cb1.TrangThai = N'Đang mở bán'
      AND cb2.TrangThai = N'Đang mở bán'
      AND cb1.SoGheTrong >= @SoHanhKhach
      AND cb2.SoGheTrong >= @SoHanhKhach
      AND (@MaHang IS NULL OR @MaHang = '' OR hhk1.MaHang = @MaHang OR hhk2.MaHang = @MaHang)
      -- Thời gian nối chuyến tối thiểu 60p nội địa / 120p nếu có yếu tố quốc tế, tối đa 8 giờ (480p)
      AND DATEDIFF(MINUTE, cb1.NgayGioDenDK, cb2.NgayGioBay) BETWEEN
          CASE WHEN (sbDi.QuocGia <> N'Việt Nam' OR sbHub.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam') THEN 120 ELSE 60 END
          AND 480
      -- Tổng hành trình <= 24 tiếng
      AND DATEDIFF(MINUTE, cb1.NgayGioBay, cb2.NgayGioDenDK) <= 1440
    ORDER BY (dbo.fn_TinhGiaVeThucTe(cb1.GiaVeCoBan, COALESCE(@MaHangGhe, 'ECO')) +
               dbo.fn_TinhGiaVeThucTe(cb2.GiaVeCoBan, COALESCE(@MaHangGhe, 'ECO'))) ASC, TongThoiGianHanhTrinhPhut ASC;
END;
GO

CREATE PROCEDURE dbo.sp_TinhVoucherSkyVN
    @MaKM varchar(20), @MaKH varchar(10), @TongTienGoc money,
    @DSVe dbo.VoucherTicket_Type READONLY, @TienGiam money OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @LoaiKM varchar(30), @PhanTram decimal(5,2), @GiaTriGiam money, @GiamMax money, @ToiThieu money,
            @ConLai int, @GioiHanKhach int, @ApHang varchar(50), @ApTuyen varchar(100), @ApHangGhe varchar(50),
            @DoiTuong nvarchar(40), @NgayBayTu date, @NgayBayDen date;

    SELECT @LoaiKM = LoaiKM, @PhanTram = PhanTramGiam, @GiaTriGiam = GiaTriGiam, @GiamMax = GiamToiDa,
           @ToiThieu = DonHangToiThieu, @ConLai = SoLuong, @GioiHanKhach = GioiHanMoiKhach,
           @ApHang = ApDungChoHang, @ApTuyen = ApDungChoTuyen, @ApHangGhe = ApDungChoHangGhe,
           @DoiTuong = DoiTuong, @NgayBayTu = NgayBayTu, @NgayBayDen = NgayBayDen
    FROM dbo.KhuyenMai WITH (UPDLOCK)
    WHERE MaKM = @MaKM AND TrangThai = 1 AND CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc
       AND (MaKHApDung IS NULL OR MaKHApDung = @MaKH);

    IF @ConLai IS NULL
        THROW 51109, N'Mã khuyến mãi không tồn tại, đã tạm dừng hoặc đã hết hạn!', 1;
    IF @ConLai <= 0
        THROW 51109, N'Mã khuyến mãi đã hết lượt sử dụng!', 1;
    IF @TongTienGoc < @ToiThieu
        THROW 51109, N'Đơn hàng chưa đạt giá trị tối thiểu để áp dụng mã khuyến mãi này!', 1;

    -- Kiểm tra giới hạn số lần dùng trên mỗi khách hàng
    DECLARE @DaDungByKH int = (SELECT COUNT(*) FROM dbo.LichSuDungKhuyenMai WHERE MaKM = @MaKM AND MaKH = @MaKH AND TrangThai IN (N'Đang giữ', N'Đã dùng'));
    IF @DaDungByKH >= ISNULL(@GioiHanKhach, 1)
        THROW 51109, N'Bạn đã sử dụng mã khuyến mãi này đạt giới hạn cho phép!', 1;

    -- Kiểm tra đối tượng hội viên
    IF @DoiTuong = N'Hạng Vàng trở lên'
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = @MaKH AND HangThanhVien IN (N'Vàng', N'Bạch kim'))
            THROW 51109, N'Mã khuyến mãi này chỉ áp dụng cho hội viên hạng Vàng hoặc Bạch kim!', 1;
    END
    ELSE IF @DoiTuong = N'Doanh nghiệp'
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = @MaKH AND LoaiKhachHang = N'Doanh nghiệp')
            THROW 51109, N'Mã khuyến mãi này chỉ áp dụng cho khách hàng Doanh nghiệp!', 1;
    END

    -- Kiểm tra điều kiện tuyến bay (nếu có)
    IF @ApTuyen IS NOT NULL AND LTRIM(RTRIM(@ApTuyen)) <> ''
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM @DSVe ds
            JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay
            WHERE CHARINDEX(cb.MaTuyenBay, @ApTuyen) > 0
        )
            THROW 51109, N'Mã khuyến mãi không áp dụng cho tuyến bay bạn đã chọn!', 1;
    END

    -- Kiểm tra điều kiện hãng bay (nếu có)
    IF @ApHang IS NOT NULL AND LTRIM(RTRIM(@ApHang)) <> ''
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM @DSVe ds
            JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay
            JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
            WHERE CHARINDEX(mb.MaHang, @ApHang) > 0
        )
            THROW 51109, N'Mã khuyến mãi không áp dụng cho hãng hàng không đã chọn!', 1;
    END

    IF NULLIF(@ApHangGhe, '') IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM @DSVe ds
        JOIN STRING_SPLIT(@ApHangGhe, ',') classes ON TRIM(classes.value) = ds.MaHangGhe
        WHERE ds.MaGhe IS NOT NULL)
        THROW 51109, N'Mã khuyến mãi không áp dụng cho hạng vé đã chọn!', 1;

    -- Kiểm tra ngày bay áp dụng (nếu có)
    IF @NgayBayTu IS NOT NULL AND EXISTS (SELECT 1 FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE CAST(cb.NgayGioBay AS date) < @NgayBayTu)
        THROW 51109, N'Ngày bay không nằm trong thời gian áp dụng của mã khuyến mãi!', 1;
    IF @NgayBayDen IS NOT NULL AND EXISTS (SELECT 1 FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE CAST(cb.NgayGioBay AS date) > @NgayBayDen)
        THROW 51109, N'Ngày bay vượt quá thời gian áp dụng của mã khuyến mãi!', 1;

    IF @LoaiKM = 'SO_TIEN_CO_DINH'
        SET @TienGiam = @GiaTriGiam;
    ELSE
        SET @TienGiam = ROUND(@TongTienGoc * (@PhanTram / 100.0), -3);

    IF @GiamMax > 0 AND @TienGiam > @GiamMax SET @TienGiam = @GiamMax;
    IF @TienGiam > @TongTienGoc SET @TienGiam = @TongTienGoc;

END;
GO

CREATE PROCEDURE dbo.sp_DatVeMayBay_Batch
    @MaDatCho           varchar(15),
    @MaKH               varchar(10),
    @LoaiHanhTrinh      varchar(20)  = 'MOT_CHIEU',
    @MaKM               varchar(20)  = NULL,
    @NguoiLienHe        nvarchar(60) = NULL,
    @SDTLienHe          varchar(20)  = NULL,
    @EmailLienHe        varchar(100) = NULL,
    @GhiChu             nvarchar(255) = NULL,
    @DSVe               ChiTietDatVe_Type READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRANSACTION;
    BEGIN TRY
        IF NOT EXISTS (SELECT 1 FROM @DSVe)
            RAISERROR(N'Danh sách hành khách/vé đặt không được để trống!', 16, 1);

        DECLARE @ChuyenKeys TABLE (MaChuyenBay varchar(20) PRIMARY KEY);
        INSERT INTO @ChuyenKeys SELECT DISTINCT MaChuyenBay FROM @DSVe;

        DECLARE @LockDummy int;
        SELECT @LockDummy = COUNT(*)
        FROM dbo.ChuyenBay cb WITH (UPDLOCK, HOLDLOCK)
        JOIN @ChuyenKeys ck ON cb.MaChuyenBay = ck.MaChuyenBay;

        -- 1. Kiểm tra chuyến bay hợp lệ & chưa đóng bán
        IF EXISTS (
            SELECT 1 FROM @ChuyenKeys ck
            LEFT JOIN dbo.ChuyenBay cb ON ck.MaChuyenBay = cb.MaChuyenBay
            WHERE cb.MaChuyenBay IS NULL
               OR cb.TrangThai <> N'Đang mở bán'
               OR cb.NgayGioBay <= DATEADD(MINUTE, ISNULL(cb.DongBanTruocPhut, 60), GETDATE())
        )
            RAISERROR(N'Chuyến bay đã đóng bán (trước giờ bay 60 phút) hoặc không còn mở bán!', 16, 1);

        -- 2. Kiểm tra số ghế trống
        IF EXISTS (
            SELECT 1
            FROM (SELECT MaChuyenBay, COUNT(*) AS SoGheCan FROM @DSVe WHERE MaGhe IS NOT NULL GROUP BY MaChuyenBay) req
            JOIN dbo.ChuyenBay cb ON req.MaChuyenBay = cb.MaChuyenBay
            WHERE cb.SoGheTrong < req.SoGheCan
        )
            RAISERROR(N'Số ghế còn trống trên một chặng không đủ cho số lượng hành khách!', 16, 1);

        -- 3. Tranh chấp ghế đồng thời
        IF EXISTS (
            SELECT 1 FROM @DSVe ds
            JOIN dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
              ON v.MaChuyenBay = ds.MaChuyenBay AND v.MaGhe = ds.MaGhe
            WHERE ds.MaGhe IS NOT NULL
              AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
        )
            RAISERROR(N'Ghế bạn chọn vừa có hành khách khác giữ chỗ hoặc đặt trước! Vui lòng chọn ghế khác.', 16, 1);

        IF EXISTS (SELECT 1 FROM @DSVe ds JOIN dbo.vw_GheGiuChoDoiVe x
            ON x.MaChuyenBayMoi = ds.MaChuyenBay AND x.MaGheMoi = ds.MaGhe)
            THROW 51020, N'Ghế đang giữ cho một yêu cầu đổi chuyến. Vui lòng chọn ghế khác.', 1;

        -- 4. Trùng số giấy tờ
        IF EXISTS (
            SELECT 1 FROM @DSVe ds
            JOIN dbo.VeMayBay v WITH (HOLDLOCK)
              ON v.MaChuyenBay = ds.MaChuyenBay AND v.SoGiayTo = ds.SoGiayTo
            WHERE ds.SoGiayTo IS NOT NULL AND ds.SoGiayTo <> ''
              AND ds.LoaiHanhKhach <> N'Em bé'
              AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
        )
            RAISERROR(N'Số CCCD/Hộ chiếu của hành khách đã có vé hiệu lực trên cùng chuyến bay này!', 16, 1);

        -- 5. Hộ chiếu 6 tháng cho quốc tế
        IF EXISTS (
            SELECT 1
            FROM @DSVe ds
            JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay
            JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
            JOIN dbo.SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
            JOIN dbo.SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay
            WHERE (sbDi.QuocGia <> N'Việt Nam' OR sbDen.QuocGia <> N'Việt Nam')
              AND (ds.LoaiGiayTo <> N'Hộ chiếu' OR ds.HanHoChieu IS NULL OR ds.HanHoChieu < DATEADD(MONTH, 6, CAST(cb.NgayGioBay AS date)))
        )
            RAISERROR(N'Chặng bay quốc tế yêu cầu Hộ chiếu còn hiệu lực tối thiểu 6 tháng kể từ ngày bay!', 16, 1);

        -- 6. Logic khứ hồi >= 2h
        DECLARE @MaxArrivalOut datetime, @MinDepartRet datetime;
        SELECT @MaxArrivalOut = MAX(cb.NgayGioDenDK) FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE ds.HuongBay = 'DI';
        SELECT @MinDepartRet = MIN(cb.NgayGioBay)    FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE ds.HuongBay = 'VE';
        IF @MaxArrivalOut IS NOT NULL AND @MinDepartRet IS NOT NULL AND @MinDepartRet < DATEADD(HOUR, 2, @MaxArrivalOut)
            RAISERROR(N'Chuyến lượt về phải khởi hành sau giờ hạ cánh lượt đi tối thiểu 2 tiếng!', 16, 1);

        -- 7. Tính tổng tiền & áp dụng Khuyến mãi nâng cao (kiểm tra giới hạn/khách, tuyến, hãng, hạng thành viên)
        DECLARE @TongTienGoc money = 0;
        SELECT @TongTienGoc = ISNULL(SUM(GiaVe), 0) FROM @DSVe;

        DECLARE @TienGiam money = 0;
        DECLARE @AppliedKM varchar(20) = NULL;
        IF @MaKM IS NOT NULL AND LTRIM(RTRIM(@MaKM)) <> ''
        BEGIN
            SET @MaKM = UPPER(LTRIM(RTRIM(@MaKM)));
            DECLARE @VoucherTickets dbo.VoucherTicket_Type;
            INSERT @VoucherTickets SELECT MaChuyenBay, MaHangGhe, MaGhe FROM @DSVe;
            EXEC dbo.sp_TinhVoucherSkyVN @MaKM,@MaKH,@TongTienGoc,@VoucherTickets,@TienGiam OUTPUT;

            UPDATE dbo.KhuyenMai
            SET SoLuong = SoLuong - 1
            WHERE MaKM = @MaKM;

            SET @AppliedKM = @MaKM;
        END

        DECLARE @TongSauGiam money = CASE WHEN @TongTienGoc - @TienGiam < 0 THEN 0 ELSE @TongTienGoc - @TienGiam END;

        DECLARE @MinFlightTime datetime = (SELECT MIN(cb.NgayGioBay) FROM @ChuyenKeys ck JOIN dbo.ChuyenBay cb ON ck.MaChuyenBay = cb.MaChuyenBay);
        DECLARE @HanTT datetime = DATEADD(MINUTE, 15, GETDATE());
        IF @HanTT > DATEADD(MINUTE, -60, @MinFlightTime)
            SET @HanTT = DATEADD(MINUTE, -60, @MinFlightTime);

        DECLARE @LaQuaCanh bit = CASE WHEN EXISTS (SELECT 1 FROM @DSVe WHERE ThuTuChang > 1) THEN 1 ELSE 0 END;

        INSERT INTO dbo.PhieuDatCho
        (
            MaDatCho, MaKH, NgayDat, LoaiHanhTrinh, MaDatChoLienKet, LaHanhTrinhQuaCanh,
            NguoiLienHe, SDTLienHe, EmailLienHe, TongTienGoc, MaKM, TienGiam, TongTienSauGiam,
            HanThanhToan, TrangThai, GhiChu
        )
        VALUES
        (
            @MaDatCho, @MaKH, GETDATE(), @LoaiHanhTrinh, NULL, @LaQuaCanh,
            @NguoiLienHe, @SDTLienHe, @EmailLienHe, @TongTienGoc, @AppliedKM, @TienGiam, @TongSauGiam,
            @HanTT, N'Chờ thanh toán', @GhiChu
        );

        IF @AppliedKM IS NOT NULL
        BEGIN
            INSERT INTO dbo.LichSuDungKhuyenMai (MaKM, MaKH, MaDatCho, SoTienGiam, NgayDung, TrangThai)
            VALUES (@AppliedKM, @MaKH, @MaDatCho, @TienGiam, GETDATE(), N'Đang giữ');
        END

        INSERT INTO dbo.ChangBayDatCho (MaDatCho, HuongBay, ThuTuChang, MaChuyenBay, LaQuaCanh)
        SELECT DISTINCT @MaDatCho, HuongBay, ThuTuChang, MaChuyenBay, CASE WHEN ThuTuChang > 1 THEN 1 ELSE 0 END
        FROM @DSVe;

        INSERT INTO dbo.VeMayBay
        (
            MaVe, MaDatCho, HuongBay, ThuTuChang, MaChuyenBay, MaGhe, MaHangGhe,
            TenHanhKhach, NgaySinh, CCCD_HanhKhach, LoaiGiayTo, SoGiayTo, HanHoChieu, QuocTich,
            LoaiHanhKhach, NguoiLonDiCung, GiaCoBan, ThuePhi, PhiChonGhe, GiaVe, TrangThai
        )
        SELECT
            @MaDatCho + '-' + RIGHT('00' + CAST(ROW_NUMBER() OVER (ORDER BY HuongBay, ThuTuChang, LoaiHanhKhach, TenHanhKhach) AS varchar(4)), 2),
            @MaDatCho, HuongBay, ThuTuChang, MaChuyenBay, MaGhe, MaHangGhe,
            TenHanhKhach, NgaySinh, ISNULL(NULLIF(CCCD_HanhKhach, ''), SoGiayTo), LoaiGiayTo, SoGiayTo, HanHoChieu, ISNULL(QuocTich, N'Việt Nam'),
            LoaiHanhKhach, NguoiLonDiCung, GiaCoBan, ThuePhi, 0, GiaVe, N'Đã đặt chỗ'
        FROM @DSVe;

        COMMIT TRANSACTION;
        SELECT @MaDatCho AS MaDatCho, @TongSauGiam AS TongTienThanhToan, @HanTT AS HanThanhToan,
               DATEDIFF(SECOND, GETDATE(), @HanTT) AS RemainingSeconds,
               N'Giữ chỗ thành công trong 15 phút!' AS ThongBao;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @ErrNo int = ERROR_NUMBER();
        DECLARE @ErrMsg nvarchar(4000) = ERROR_MESSAGE();
        IF @ErrNo IN (2601, 2627)
            SET @ErrMsg = N'Ghế hoặc số giấy tờ hành khách vừa bị đặt trước trong tích tắc. Vui lòng kiểm tra lại!';
        ELSE IF @ErrNo = 1205
            SET @ErrMsg = N'Hệ thống đang xử lý đồng thời nhiều giao dịch trên cùng chuyến bay (Deadlock). Vui lòng thử lại ngay!';
        RAISERROR(@ErrMsg, 16, 1);
    END CATCH
END;
GO

CREATE PROCEDURE dbo.sp_DoiVoucherDonCho
    @GD varchar(100), @PNR varchar(15), @KH varchar(10), @MaKM varchar(20) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT = 0 THROW 51100, N'Cập nhật voucher cần một giao dịch CSDL.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.GiaoDichThanhToan WITH (UPDLOCK,HOLDLOCK)
        WHERE MaGiaoDich=@GD AND MaDatCho=@PNR AND LoaiGiaoDich='VE_MAY_BAY'
          AND TrangThai=N'Chờ thanh toán' AND HanThanhToan>=GETDATE())
        THROW 51101,N'Giao dịch không còn ở trạng thái cho phép chỉnh voucher.',1;

    DECLARE @Cu varchar(20), @Tong money, @TienGiam money = 0;
    SELECT @Cu=MaKM,@Tong=TongTienGoc,@TienGiam=TienGiam
    FROM dbo.PhieuDatCho WITH (UPDLOCK,HOLDLOCK)
    WHERE MaDatCho=@PNR AND MaKH=@KH AND TrangThai=N'Chờ thanh toán' AND HanThanhToan>=GETDATE();
    IF @Tong IS NULL THROW 51102,N'Đơn không còn ở trạng thái cho phép chỉnh voucher.',1;

    IF ISNULL(@MaKM,'') <> ISNULL(@Cu,'')
    BEGIN
        -- Khóa theo mã để phối hợp với các lần giữ chỗ khác.
        DECLARE @LockCount int;
        SELECT @LockCount=COUNT(*) FROM dbo.KhuyenMai WITH (UPDLOCK,HOLDLOCK) WHERE MaKM IN (@Cu,@MaKM);
        SET @TienGiam=0;
        IF @MaKM IS NOT NULL
        BEGIN
            DECLARE @Tickets dbo.VoucherTicket_Type;
            INSERT @Tickets SELECT MaChuyenBay, MaHangGhe, MaGhe FROM dbo.VeMayBay
                WHERE MaDatCho=@PNR AND TrangThai=N'Đã đặt chỗ';
            EXEC dbo.sp_TinhVoucherSkyVN @MaKM,@KH,@Tong,@Tickets,@TienGiam OUTPUT;
        END;

        UPDATE dbo.LichSuDungKhuyenMai SET TrangThai=N'Hoàn lại'
        WHERE MaDatCho=@PNR AND MaKM=@Cu AND TrangThai=N'Đang giữ';
        IF @@ROWCOUNT > 0 UPDATE dbo.KhuyenMai SET SoLuong=SoLuong+1 WHERE MaKM=@Cu;

        IF @MaKM IS NOT NULL
        BEGIN
            UPDATE dbo.KhuyenMai SET SoLuong=SoLuong-1 WHERE MaKM=@MaKM;
            INSERT dbo.LichSuDungKhuyenMai(MaKM,MaKH,MaDatCho,SoTienGiam,TrangThai)
            VALUES(@MaKM,@KH,@PNR,@TienGiam,N'Đang giữ');
        END;
        UPDATE dbo.PhieuDatCho SET MaKM=@MaKM,TienGiam=@TienGiam,TongTienSauGiam=@Tong-@TienGiam
        WHERE MaDatCho=@PNR;
    END;

    SELECT @Tong-@TienGiam + COALESCE((SELECT SUM(ThanhTien) FROM dbo.ChiTietDichVuDatVe
        WHERE MaDatCho=@PNR AND TrangThaiThanhToan=N'Chờ thanh toán'),0);
END;
GO

CREATE PROCEDURE dbo.sp_KetThucDonCho
    @PNR varchar(15), @TrangThai nvarchar(30)
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT = 0 THROW 51104, N'Hủy đơn cần một giao dịch CSDL.',1;
    DECLARE @Released TABLE (MaChuyenBay varchar(20), MaGhe int);
    UPDATE dbo.PhieuDatCho SET TrangThai=@TrangThai WHERE MaDatCho=@PNR AND TrangThai=N'Chờ thanh toán';
    IF @@ROWCOUNT=0 THROW 51105,N'Đơn không còn ở trạng thái giữ chỗ.',1;
    UPDATE dbo.VeMayBay SET TrangThai=N'Đã hủy'
    OUTPUT inserted.MaChuyenBay, inserted.MaGhe INTO @Released
    WHERE MaDatCho=@PNR AND TrangThai=N'Đã đặt chỗ';
    UPDATE dbo.ChiTietDichVuDatVe SET TrangThaiThanhToan=N'Đã hủy'
    WHERE MaDatCho=@PNR AND TrangThaiThanhToan=N'Chờ thanh toán';
    UPDATE dbo.GiaoDichThanhToan SET TrangThai=CASE WHEN @TrangThai=N'Hết hạn giữ chỗ' THEN N'Hết hạn' ELSE N'Đã hủy' END,
        NgayCapNhat=GETDATE()
    WHERE MaDatCho=@PNR AND TrangThai=N'Chờ thanh toán';
    SELECT MaChuyenBay,MaGhe FROM @Released WHERE MaGhe IS NOT NULL;
END;
GO

CREATE PROCEDURE sp_ThanhToanDonVe
    @MaHD           varchar(15),
    @MaDatCho       varchar(15),
    @MaNV           varchar(10)   = NULL,
    @PhuongThuc     nvarchar(50)  = N'VietQR',
    @MaGiaoDich     varchar(100)  = NULL,
    @SuppressResult bit           = 0
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @TongTien money, @TrangThaiDatCho nvarchar(30), @HanTT datetime;
        SELECT @TongTien = TongTienSauGiam, @TrangThaiDatCho = TrangThai, @HanTT = HanThanhToan
        FROM PhieuDatCho WITH (UPDLOCK, HOLDLOCK)
        WHERE MaDatCho = @MaDatCho;

        IF @TongTien IS NULL
            RAISERROR(N'Không tìm thấy thông tin đơn đặt vé!', 16, 1);

        IF @TrangThaiDatCho = N'Đã thanh toán'
        BEGIN
            COMMIT TRANSACTION;
            IF @SuppressResult = 0
                SELECT MaHD AS MaHoaDon, TongTien AS SoTienThanhToan, N'Giao dịch đã được thanh toán trước đó.' AS ThongBao
                FROM HoaDon WHERE MaDatCho = @MaDatCho;
            RETURN;
        END

        IF @TrangThaiDatCho NOT IN (N'Chờ thanh toán', N'Chờ duyệt thanh toán')
            RAISERROR(N'Đơn đặt chỗ đã hết hạn hoặc bị hủy, không thể thanh toán!', 16, 1);

        IF @TrangThaiDatCho = N'Chờ thanh toán' AND @HanTT < GETDATE()
            RAISERROR(N'Đơn giữ chỗ 15 phút đã hết hạn! Vui lòng đặt lại vé mới.', 16, 1);

        DECLARE @TienDV money = ISNULL((
            SELECT SUM(ThanhTien) FROM ChiTietDichVuDatVe
            WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Chờ thanh toán'
        ), 0);

        UPDATE ChiTietDichVuDatVe
        SET TrangThaiThanhToan = N'Đã thanh toán',
            PhuongThucTT = @PhuongThuc,
            MaGiaoDich = ISNULL(@MaGiaoDich, @MaHD),
            NgayThanhToan = GETDATE()
        WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Chờ thanh toán';

        DECLARE @TongAllDV money = ISNULL((
            SELECT SUM(ThanhTien) FROM ChiTietDichVuDatVe
            WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Đã thanh toán'
        ), 0);

        INSERT INTO HoaDon (MaHD, MaDatCho, MaNV, NgayLap, TienVe, TienDichVu, TongTien, PhuongThuc, MaGiaoDichNganHang, NgayThanhToan, TrangThai, GhiChu)
        VALUES (@MaHD, @MaDatCho, @MaNV, GETDATE(), @TongTien, @TongAllDV, @TongTien + @TongAllDV, @PhuongThuc, @MaGiaoDich, GETDATE(), N'Đã thanh toán', N'Thanh toán đơn đặt chỗ ' + @MaDatCho);

        UPDATE PhieuDatCho SET TrangThai = N'Đã thanh toán' WHERE MaDatCho = @MaDatCho;
        UPDATE VeMayBay SET TrangThai = N'Đã xuất vé' WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã đặt chỗ';

        IF @MaGiaoDich IS NOT NULL AND EXISTS (SELECT 1 FROM GiaoDichThanhToan WHERE MaGiaoDich = @MaGiaoDich)
        BEGIN
            UPDATE GiaoDichThanhToan
            SET TrangThai = N'Thành công', NgayCapNhat = GETDATE()
            WHERE MaGiaoDich = @MaGiaoDich;
        END

        COMMIT TRANSACTION;
        IF @SuppressResult = 0
            SELECT @MaHD AS MaHoaDon, (@TongTien + @TongAllDV) AS SoTienThanhToan, N'Thanh toán hoàn tất, vé đã được xuất điện tử!' AS ThongBao;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @ErrMsg nvarchar(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrMsg, 16, 1);
    END CATCH
END;
GO

CREATE PROCEDURE dbo.sp_HoanTatYeuCauDoiVe
    @Id int,
    @MaNV varchar(10) = NULL,
    @MaGiaoDich varchar(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @MaVe varchar(25), @VeMoi varchar(25), @CB varchar(20), @Ghe int,
                @Hang varchar(10), @Gia money, @Thue money, @PhuPhi money,
                @TT nvarchar(30), @GD varchar(100), @SuCo bit, @PNR varchar(15),
                @Now datetime = GETDATE();
        SELECT @MaVe = MaVe, @CB = MaChuyenBayMoi, @Ghe = MaGheMoi, @Hang = MaHangGheMoi,
               @Gia = GiaVeMoi, @Thue = ThueVeMoi, @PhuPhi = PhiPhat + PhiChenhLech,
               @TT = TrangThai, @GD = MaGiaoDichThuThem, @SuCo = DoSuCoChuyenBay
        FROM dbo.YeuCauHuyDoiVe WITH (UPDLOCK, HOLDLOCK)
        WHERE MaYeuCau = @Id AND LoaiYeuCau = N'Đổi vé';

        IF @MaVe IS NULL
            THROW 51001, N'Không tìm thấy yêu cầu đổi vé.', 1;
        IF @PhuPhi > 0 AND (
            @TT <> N'Chờ thanh toán thêm' OR @MaGiaoDich IS NULL OR @GD IS NULL OR @GD <> @MaGiaoDich OR NOT EXISTS (
                SELECT 1 FROM dbo.GiaoDichThanhToan
                WHERE MaGiaoDich = @GD AND LoaiGiaoDich = 'DOI_VE' AND SoTien = @PhuPhi
            ))
            THROW 51002, N'Giao dịch phụ phí không khớp với yêu cầu đổi vé.', 1;
        IF @PhuPhi = 0 AND @TT NOT IN (N'Đang thẩm định', N'Chờ duyệt', N'Đã tiếp nhận')
            THROW 51003, N'Yêu cầu không còn ở trạng thái có thể xuất vé đổi.', 1;

        SELECT @PNR = v.MaDatCho
        FROM dbo.VeMayBay v WITH (UPDLOCK, HOLDLOCK)
        JOIN dbo.ChuyenBay oldFlight ON oldFlight.MaChuyenBay = v.MaChuyenBay
        JOIN dbo.ChuyenBay newFlight WITH (UPDLOCK, HOLDLOCK) ON newFlight.MaChuyenBay = @CB
        JOIN dbo.GheNgoi g ON g.MaMayBay = newFlight.MaMayBay AND g.MaGhe = @Ghe AND g.TrangThai = 1
        WHERE v.MaVe = @MaVe AND v.TrangThai = N'Đã xuất vé' AND v.MaChuyenBay <> @CB
          AND oldFlight.MaTuyenBay = newFlight.MaTuyenBay
          AND (@SuCo = 1 OR (oldFlight.NgayGioBay > @Now AND oldFlight.TrangThai NOT IN (N'Đã hủy', N'Đã cất cánh', N'Đã hạ cánh')))
          AND newFlight.TrangThai = N'Đang mở bán' AND newFlight.NgayGioBay > DATEADD(MINUTE, 60, @Now)
          AND g.MaHangGhe = CASE WHEN @Hang = 'FIR' THEN 'BUS' ELSE @Hang END;
        IF @PNR IS NULL OR EXISTS (
            SELECT 1 FROM dbo.VeMayBay WITH (UPDLOCK, HOLDLOCK)
            WHERE MaChuyenBay = @CB AND MaGhe = @Ghe AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in')
        )
            THROW 51004, N'Chuyến hoặc ghế mới không còn khả dụng. Vé cũ được giữ nguyên. Vui lòng đối soát trước khi xử lý tiếp.', 1;

        IF @Gia IS NULL
        BEGIN
            -- Các yêu cầu trước nâng cấp chưa lưu báo giá tách riêng.
            SELECT @Thue = ThuePhi, @Gia = COALESCE(NULLIF(y.SoTienGoc, 0), v.GiaVe) + y.PhiChenhLech
            FROM dbo.YeuCauHuyDoiVe y JOIN dbo.VeMayBay v ON v.MaVe = y.MaVe
            WHERE y.MaYeuCau = @Id;
        END;
        SET @VeMoi = LEFT(@MaVe, 15) + '-R' + RIGHT(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''), 8);
        UPDATE dbo.VeMayBay SET TrangThai = N'Đã đổi' WHERE MaVe = @MaVe;

        INSERT dbo.VeMayBay
            (MaVe, MaDatCho, HuongBay, ThuTuChang, MaChuyenBay, MaGhe, MaHangGhe, TenHanhKhach, NgaySinh,
             CCCD_HanhKhach, LoaiGiayTo, SoGiayTo, HanHoChieu, QuocTich, LoaiHanhKhach, NguoiLonDiCung,
             GiaCoBan, ThuePhi, GiaVe, TrangThai, MaGoiGia)
        SELECT @VeMoi, MaDatCho, HuongBay, ThuTuChang, @CB, @Ghe, @Hang, TenHanhKhach, NgaySinh,
               CCCD_HanhKhach, LoaiGiayTo, SoGiayTo, HanHoChieu, QuocTich, LoaiHanhKhach, NguoiLonDiCung,
               @Gia - ISNULL(@Thue, 0), ISNULL(@Thue, 0), @Gia, N'Đã xuất vé',
               CASE WHEN MaHangGhe = @Hang THEN MaGoiGia ELSE NULL END
        FROM dbo.VeMayBay WHERE MaVe = @MaVe;

        UPDATE dbo.YeuCauHuyDoiVe
        SET MaVeMoi = @VeMoi, TrangThai = N'Đã hoàn tất', NgayXuLy = @Now,
            MaNVDuyet = COALESCE(MaNVDuyet, @MaNV), NgayDuyet = ISNULL(NgayDuyet, @Now)
        WHERE MaYeuCau = @Id;
        UPDATE dbo.PhanCongXuLy SET TrangThai = N'Hoàn tất', NgayHoanTat = @Now
        WHERE LoaiDoiTuong = 'HUY_DOI_VE' AND MaDoiTuong = CONVERT(varchar(50), @Id)
          AND TrangThai <> N'Hoàn tất';
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE PROCEDURE dbo.sp_XacNhanThanhToanGiaoDich
    @MaGiaoDich varchar(100),
    @KetQua     varchar(20), -- SUCCESS | FAILED | CANCELLED
    @MaHDMoi    varchar(15)
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @MaDatCho varchar(15), @LoaiGD varchar(20), @TrangThaiHienTai nvarchar(30), @PhuongThuc nvarchar(50), @SoTien money, @HanTT datetime;
        SELECT @MaDatCho = MaDatCho, @LoaiGD = LoaiGiaoDich, @TrangThaiHienTai = TrangThai,
               @PhuongThuc = PhuongThuc, @SoTien = SoTien, @HanTT = HanThanhToan
        FROM GiaoDichThanhToan WITH (UPDLOCK, HOLDLOCK)
        WHERE MaGiaoDich = @MaGiaoDich;

        IF @MaDatCho IS NULL
            RAISERROR(N'Không tìm thấy mã giao dịch thanh toán!', 16, 1);

        -- Idempotent: Nếu đã xử lý rồi thì trả về thành công không tạo trùng hóa đơn
        IF @TrangThaiHienTai IN (N'Thành công', N'Đã hủy', N'Thất bại', N'Hết hạn')
        BEGIN
            COMMIT TRANSACTION;
            SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, @TrangThaiHienTai AS TrangThai, 1 AS IdempotentReplay;
            RETURN;
        END

        IF @KetQua NOT IN ('SUCCESS', 'FAILED', 'CANCELLED')
            THROW 51005, N'Kết quả thanh toán không hợp lệ.', 1;

        IF @KetQua = 'FAILED' OR @KetQua = 'CANCELLED'
        BEGIN
            DECLARE @NewFailState nvarchar(30) = CASE WHEN @KetQua = 'FAILED' THEN N'Thất bại' ELSE N'Đã hủy' END;
            UPDATE GiaoDichThanhToan SET TrangThai = @NewFailState, NgayCapNhat = GETDATE() WHERE MaGiaoDich = @MaGiaoDich;
            IF @LoaiGD = 'DICH_VU'
            BEGIN
                UPDATE ChiTietDichVuDatVe SET TrangThaiThanhToan = N'Đã hủy' WHERE MaGiaoDich = @MaGiaoDich AND TrangThaiThanhToan = N'Chờ thanh toán';
            END
            COMMIT TRANSACTION;
            SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, @NewFailState AS TrangThai, 0 AS IdempotentReplay;
            RETURN;
        END

        -- Thành công (cho phép duyệt kể cả khi đã chuyển trạng thái Chờ duyệt)
        IF @TrangThaiHienTai = N'Chờ thanh toán' AND @HanTT < GETDATE()
            RAISERROR(N'Giao dịch đã hết hạn thanh toán!', 16, 1);

        IF @LoaiGD = 'VE_MAY_BAY'
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM HoaDon WHERE MaDatCho = @MaDatCho)
            BEGIN
                EXEC sp_ThanhToanDonVe @MaHD = @MaHDMoi, @MaDatCho = @MaDatCho, @MaNV = NULL, @PhuongThuc = @PhuongThuc, @MaGiaoDich = @MaGiaoDich, @SuppressResult = 1;
            END
            UPDATE GiaoDichThanhToan SET TrangThai = N'Thành công', NgayCapNhat = GETDATE() WHERE MaGiaoDich = @MaGiaoDich;
        END
        ELSE IF @LoaiGD = 'DICH_VU'
        BEGIN
            UPDATE ChiTietDichVuDatVe
            SET TrangThaiThanhToan = N'Đã thanh toán',
                PhuongThucTT = @PhuongThuc,
                NgayThanhToan = GETDATE()
            WHERE MaGiaoDich = @MaGiaoDich AND TrangThaiThanhToan = N'Chờ thanh toán';

            UPDATE GiaoDichThanhToan SET TrangThai = N'Thành công', NgayCapNhat = GETDATE() WHERE MaGiaoDich = @MaGiaoDich;

            -- Cộng bổ sung tiền dịch vụ vào HoaDon hiện hữu của PNR
            UPDATE HoaDon
            SET TienDichVu = ISNULL((SELECT SUM(ThanhTien) FROM ChiTietDichVuDatVe WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Đã thanh toán'), 0),
                TongTien = TienVe + ISNULL((SELECT SUM(ThanhTien) FROM ChiTietDichVuDatVe WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Đã thanh toán'), 0)
            WHERE MaDatCho = @MaDatCho;
        END

        ELSE IF @LoaiGD = 'DOI_VE'
        BEGIN
            DECLARE @MaYC int = (SELECT MaYeuCau FROM dbo.YeuCauHuyDoiVe WITH (UPDLOCK, HOLDLOCK)
                WHERE MaGiaoDichThuThem = @MaGiaoDich);
            IF @MaYC IS NULL
                THROW 51006, N'Chưa tìm thấy yêu cầu tương ứng giao dịch đổi vé.', 1;

            EXEC dbo.sp_HoanTatYeuCauDoiVe @Id = @MaYC, @MaGiaoDich = @MaGiaoDich;
            UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Thành công', NgayCapNhat = GETDATE()
            WHERE MaGiaoDich = @MaGiaoDich;
        END
        ELSE
            THROW 51007, N'Loại giao dịch không hỗ trợ.', 1;

        COMMIT TRANSACTION;
        SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, N'Thành công' AS TrangThai, 0 AS IdempotentReplay;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @ErrMsg nvarchar(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrMsg, 16, 1);
    END CATCH
END;
GO

CREATE PROCEDURE sp_GuiMinhChungChuyenKhoan
    @MaGiaoDich varchar(100),
    @AnhUrl     nvarchar(300),
    @GhiChu     nvarchar(255) = NULL,
    @PNR varchar(15) = NULL, @BaoGia varchar(256) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @MaDatCho varchar(15), @LoaiGD varchar(20), @TrangThai nvarchar(30), @HanTT datetime;
        SELECT @MaDatCho = MaDatCho, @LoaiGD = LoaiGiaoDich, @TrangThai = TrangThai, @HanTT = HanThanhToan
        FROM GiaoDichThanhToan WITH (UPDLOCK, HOLDLOCK)
        WHERE MaGiaoDich = @MaGiaoDich;

        IF @PNR IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.GiaoDichThanhToan
            WHERE MaGiaoDich=@MaGiaoDich AND MaDatCho=@PNR AND Signature=@BaoGia)
            THROW 51103,N'Báo giá đã thay đổi. Vui lòng kiểm tra lại thông tin chuyển khoản.',1;

        IF @MaDatCho IS NULL
            RAISERROR(N'Không tìm thấy giao dịch thanh toán!', 16, 1);

        IF @TrangThai <> N'Chờ thanh toán'
            RAISERROR(N'Giao dịch hiện không nhận minh chứng chuyển khoản.', 16, 1);

        IF @TrangThai = N'Chờ thanh toán' AND @HanTT < GETDATE()
            RAISERROR(N'Đơn giữ chỗ đã quá hạn 15 phút. Vui lòng đặt lại chuyến mới.', 16, 1);

        IF @LoaiGD = 'VE_MAY_BAY' AND NOT EXISTS (
            SELECT 1 FROM dbo.PhieuDatCho WITH (UPDLOCK, HOLDLOCK)
            WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán' AND HanThanhToan >= GETDATE())
            RAISERROR(N'Đơn giữ chỗ không còn hiệu lực.', 16, 1);

        UPDATE GiaoDichThanhToan
        SET PhuongThuc = N'Chuyển khoản ngân hàng (VietQR)',
            TrangThai = N'Chờ duyệt',
            AnhChuyenKhoanUrl = @AnhUrl,
            NgayGuiMinhChung = GETDATE(),
            LyDoTuChoi = NULL,
            GhiChu = ISNULL(@GhiChu, GhiChu),
            NgayCapNhat = GETDATE()
        WHERE MaGiaoDich = @MaGiaoDich;

        IF @LoaiGD = 'VE_MAY_BAY'
        BEGIN
            UPDATE PhieuDatCho
            SET TrangThai = N'Chờ duyệt thanh toán'
            WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán';
        END

        COMMIT TRANSACTION;
        SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, N'Chờ duyệt' AS TrangThai;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @ErrMsg nvarchar(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrMsg, 16, 1);
    END CATCH
END;
GO

CREATE PROCEDURE dbo.sp_DuyetThanhToanChuyenKhoan
    @MaGiaoDich varchar(100),
    @MaNV varchar(10),
    @ChapNhan bit,
    @LyDoTuChoi nvarchar(255) = NULL,
    @MaHDMoi varchar(15)
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @MaDatCho varchar(15), @LoaiGD varchar(20), @TrangThai nvarchar(30),
                @LockedBy varchar(10), @LockedAt datetime, @Now datetime = GETDATE();
        SELECT @MaDatCho = MaDatCho, @LoaiGD = LoaiGiaoDich, @TrangThai = TrangThai,
               @LockedBy = MaNV_DangXuLy, @LockedAt = KhoaXuLyLuc
        FROM dbo.GiaoDichThanhToan WITH (UPDLOCK, HOLDLOCK)
        WHERE MaGiaoDich = @MaGiaoDich;

        IF @MaDatCho IS NULL
            THROW 51008, N'Không tìm thấy giao dịch chuyển khoản.', 1;
        IF @TrangThai = N'Thành công' AND @ChapNhan = 1
        BEGIN
            COMMIT;
            SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, @TrangThai AS TrangThai, 1 AS IdempotentReplay;
            RETURN;
        END;
        IF @TrangThai <> N'Chờ duyệt'
            THROW 51009, N'Giao dịch chưa gửi minh chứng hoặc đã được xử lý.', 1;
        IF @LockedBy <> @MaNV AND @LockedAt > DATEADD(MINUTE, -10, @Now)
            THROW 51010, N'Giao dịch đang được nhân viên khác đối soát.', 1;

        IF @ChapNhan = 1
        BEGIN
            EXEC dbo.sp_XacNhanThanhToanGiaoDich @MaGiaoDich = @MaGiaoDich, @KetQua = 'SUCCESS', @MaHDMoi = @MaHDMoi;
            UPDATE dbo.GiaoDichThanhToan SET MaNV_Duyet = @MaNV, NgayDuyet = @Now, LyDoTuChoi = NULL,
                NgayCapNhat = @Now, MaNV_DangXuLy = NULL, KhoaXuLyLuc = NULL
            WHERE MaGiaoDich = @MaGiaoDich AND TrangThai = N'Thành công';
            IF @@ROWCOUNT <> 1
                THROW 51011, N'Giao dịch chưa ghi nhận thành công.', 1;
        END
        ELSE
        BEGIN
            IF NULLIF(LTRIM(RTRIM(@LyDoTuChoi)), N'') IS NULL
                THROW 51012, N'Vui lòng ghi lý do từ chối minh chứng.', 1;
            DECLARE @Han datetime = DATEADD(MINUTE, 15, @Now);
            DECLARE @ChuyenSomNhat datetime;
            SELECT @ChuyenSomNhat = MIN(cb.NgayGioBay) FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
            WHERE v.MaDatCho = @MaDatCho AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in') AND cb.NgayGioBay > @Now;
            IF @ChuyenSomNhat IS NOT NULL AND @Han > DATEADD(MINUTE, -60, @ChuyenSomNhat)
                SET @Han = DATEADD(MINUTE, -60, @ChuyenSomNhat);

            UPDATE dbo.GiaoDichThanhToan
            SET TrangThai = N'Chờ thanh toán', MaNV_Duyet = @MaNV, NgayDuyet = @Now,
                LyDoTuChoi = @LyDoTuChoi, HanThanhToan = @Han, NgayCapNhat = @Now,
                MaNV_DangXuLy = NULL, KhoaXuLyLuc = NULL
            WHERE MaGiaoDich = @MaGiaoDich;
            IF @LoaiGD = 'VE_MAY_BAY'
                UPDATE dbo.PhieuDatCho SET TrangThai = N'Chờ thanh toán', HanThanhToan = @Han
                WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ duyệt thanh toán';
            SELECT @MaDatCho AS MaDatCho, @LoaiGD AS LoaiGiaoDich, N'Chờ thanh toán' AS TrangThai, 0 AS IdempotentReplay;
        END;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
GO

CREATE PROCEDURE dbo.sp_ThanhToanMoPhong
    @PNR varchar(15), @GD varchar(100), @KH varchar(10), @BaoGia varchar(256),
    @PhuongThuc nvarchar(50), @KetQua varchar(12), @MaHD varchar(15)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @PhuongThuc NOT IN (N'VNPay',N'Ví MoMo') OR @KetQua NOT IN ('SUCCESS','FAILED')
        THROW 51106,N'Kênh hoặc kết quả mô phỏng không hợp lệ.',1;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @State nvarchar(30), @Deadline datetime, @PState nvarchar(30), @PDeadline datetime;
        SELECT @State=TrangThai,@Deadline=HanThanhToan
        FROM dbo.GiaoDichThanhToan WITH (UPDLOCK,HOLDLOCK)
        WHERE MaGiaoDich=@GD AND MaDatCho=@PNR AND LoaiGiaoDich='VE_MAY_BAY' AND Signature=@BaoGia;
        SELECT @PState=TrangThai,@PDeadline=HanThanhToan
        FROM dbo.PhieuDatCho WITH (UPDLOCK,HOLDLOCK) WHERE MaDatCho=@PNR AND MaKH=@KH;
        IF @State IS NULL OR @PState IS NULL THROW 51107,N'Giao dịch không khớp báo giá hoặc đơn đặt chỗ.',1;
        IF @State=N'Thành công' AND @PState=N'Đã thanh toán'
        BEGIN
            COMMIT;
            SELECT N'Thành công' AS Result, CAST(1 AS bit) AS Replay;
            RETURN;
        END;
        IF @State<>N'Chờ thanh toán' OR @PState<>N'Chờ thanh toán'
            THROW 51108,N'Giao dịch đang chờ đối soát hoặc đã kết thúc.',1;

        IF @Deadline < GETDATE() OR @PDeadline < GETDATE()
        BEGIN
            EXEC dbo.sp_KetThucDonCho @PNR,N'Hết hạn giữ chỗ';
            COMMIT;
            SELECT N'Hết hạn' AS Result, CAST(0 AS bit) AS Replay;
            RETURN;
        END;
        UPDATE dbo.GiaoDichThanhToan SET PhuongThuc=@PhuongThuc WHERE MaGiaoDich=@GD;
        IF @KetQua='SUCCESS'
            EXEC dbo.sp_ThanhToanDonVe @MaHD,@PNR,NULL,@PhuongThuc,@GD,1;
        ELSE
        BEGIN
            EXEC dbo.sp_KetThucDonCho @PNR,N'Đã hủy';
            UPDATE dbo.GiaoDichThanhToan SET TrangThai=N'Thất bại' WHERE MaGiaoDich=@GD;
        END;
        COMMIT;
        SELECT CASE WHEN @KetQua='SUCCESS' THEN N'Thành công' ELSE N'Thất bại' END AS Result, CAST(0 AS bit) AS Replay;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        THROW;
    END CATCH
END;
GO

CREATE PROCEDURE sp_XuatHoaDonTrong72Gio
    @MaDatCho        varchar(15),
    @LoaiHoaDonVAT   nvarchar(20)  = N'Cá nhân',
    @TenCongTyVAT    nvarchar(150) = NULL,
    @MaSoThueVAT     varchar(20)   = NULL,
    @DiaChiCongTyVAT nvarchar(250) = NULL,
    @EmailNhanHoaDon varchar(100)  = NULL
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @NgayThanhToanVe datetime, @TrangThaiHD nvarchar(30);
    SELECT @NgayThanhToanVe = NgayThanhToan, @TrangThaiHD = TrangThai
    FROM HoaDon WHERE MaDatCho = @MaDatCho;

    IF @NgayThanhToanVe IS NULL OR @TrangThaiHD <> N'Đã thanh toán'
        RAISERROR(N'Không thể xuất hóa đơn: Đơn đặt chỗ chưa được thanh toán!', 16, 1);

    DECLARE @LatestAddonPay datetime = (
        SELECT MAX(NgayThanhToan)
        FROM ChiTietDichVuDatVe
        WHERE MaDatCho = @MaDatCho AND TrangThaiThanhToan = N'Đã thanh toán'
    );

    DECLARE @MocThoiGian datetime = CASE
        WHEN @LatestAddonPay IS NOT NULL AND @LatestAddonPay > @NgayThanhToanVe THEN @LatestAddonPay
        ELSE @NgayThanhToanVe
    END;

    IF DATEDIFF(MINUTE, @MocThoiGian, GETDATE()) > 4320
        RAISERROR(N'Không thể xuất hóa đơn: Đã quá 72 giờ kể từ thời điểm thanh toán!', 16, 1);

    UPDATE HoaDon
    SET DaXuatHoaDon = 1,
        NgayYeuCauXuatVAT = ISNULL(NgayYeuCauXuatVAT, GETDATE()),
        LoaiHoaDonVAT = ISNULL(@LoaiHoaDonVAT, N'Cá nhân'),
        TenCongTyVAT = CASE WHEN @LoaiHoaDonVAT = N'Doanh nghiệp' THEN @TenCongTyVAT ELSE TenCongTyVAT END,
        MaSoThueVAT = CASE WHEN @LoaiHoaDonVAT = N'Doanh nghiệp' THEN @MaSoThueVAT ELSE MaSoThueVAT END,
        DiaChiCongTyVAT = CASE WHEN @LoaiHoaDonVAT = N'Doanh nghiệp' THEN @DiaChiCongTyVAT ELSE DiaChiCongTyVAT END,
        EmailNhanHoaDon = ISNULL(@EmailNhanHoaDon, EmailNhanHoaDon)
    WHERE MaDatCho = @MaDatCho;
END;
GO

CREATE PROCEDURE dbo.sp_DoiGheSauDatVe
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

CREATE PROCEDURE sp_DangKyKhachHang
    @TenKH            nvarchar(60),
    @GioiTinh         nvarchar(10)  = N'Nam',
    @NgaySinh         date          = '2000-01-01',
    @SDT              varchar(15),
    @Email            varchar(100),
    @MatKhau          varchar(255),
    @DiaChi           nvarchar(200) = NULL,
    @LoaiKhachHang    nvarchar(30)  = N'Việt Nam',
    @CCCD             varchar(20)   = NULL,
    @HoChieu          varchar(30)   = NULL,
    @HanHoChieu       date          = NULL,
    @QuocTich         nvarchar(50)  = N'Việt Nam',
    @CoQuanCongTac    nvarchar(150) = NULL,
    @SoTK_DoanhNghiep varchar(30)   = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        IF EXISTS (SELECT 1 FROM KhachHang WHERE Email = @Email OR SDT = @SDT)
            RAISERROR(N'Email hoặc Số điện thoại này đã được đăng ký trong hệ thống!', 16, 1);

        IF @CCCD IS NOT NULL AND EXISTS (SELECT 1 FROM KhachHang WHERE CCCD = @CCCD)
            RAISERROR(N'Số CCCD / Giấy tờ này đã tồn tại trong hệ thống!', 16, 1);

        IF @HoChieu IS NOT NULL AND EXISTS (SELECT 1 FROM KhachHang WHERE HoChieu = @HoChieu)
            RAISERROR(N'Số Hộ chiếu này đã tồn tại trong hệ thống!', 16, 1);

        DECLARE @MaxNum int = ISNULL((SELECT MAX(TRY_CAST(SUBSTRING(MaKH, 3, 10) AS int)) FROM KhachHang), 0) + 1;
        DECLARE @MaKH varchar(10) = 'KH' + RIGHT('00000' + CAST(@MaxNum AS varchar(10)), 5);

        INSERT INTO KhachHang (MaKH, TenKH, GioiTinh, NgaySinh, SDT, Email, MatKhau, DiaChi, LoaiKhachHang, CCCD, HoChieu, HanHoChieu, QuocTich, CoQuanCongTac, SoTK_DoanhNghiep, TrangThaiKhoa, NgayDangKy)
        VALUES (@MaKH, @TenKH, @GioiTinh, @NgaySinh, @SDT, @Email, @MatKhau, @DiaChi, @LoaiKhachHang, @CCCD, @HoChieu, @HanHoChieu, @QuocTich, @CoQuanCongTac, @SoTK_DoanhNghiep, 0, GETDATE());

        COMMIT TRANSACTION;
        SELECT @MaKH AS MaKH, N'Đăng ký tài khoản thành công!' AS ThongBao;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        DECLARE @ErrMsg nvarchar(4000) = ERROR_MESSAGE();
        RAISERROR(@ErrMsg, 16, 1);
    END CATCH
END;
GO

CREATE PROCEDURE dbo.sp_DangNhapKhachHang (@TaiKhoan varchar(100))
AS
BEGIN
    SET NOCOUNT ON;
    SELECT kh.*
    FROM dbo.KhachHang kh
    WHERE (kh.Email = @TaiKhoan OR kh.SDT = @TaiKhoan);
END;
GO

CREATE PROCEDURE dbo.sp_GetOrCreatePhongChat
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

-- ====================================================================================================
-- PHẦN 7: NẠP DỮ LIỆU CẤU HÌNH & DỮ LIỆU MẪU ĐỒNG BỘ V4_010
-- (17 Cấu hình, 6 Thuế phí, 5 Gói giá, 6 Vai trò, 14 Nhân viên, 55 Khách hàng, 13 Voucher, 12 Dịch vụ,
--  23 Sân bay, 22 Tàu bay, >1.600 Chuyến bay, 105 Đơn đặt mẫu, 32 Yêu cầu, 10 Sự cố, 8 Phòng chat)
-- ====================================================================================================

-- 7.1. Cấu hình hệ thống (17 tham số nghiệp vụ, SLA & thuế suất GTGT mô phỏng)
INSERT INTO dbo.CauHinhHeThong (MaCauHinh, GiaTri, MoTa) VALUES
('DongBanTruocPhut',      N'60',       N'Số phút đóng bán vé trước giờ khởi hành'),
('DongCheckInOnlinePhut', N'60',       N'Số phút đóng check-in online trước giờ khởi hành'),
('DongCheckInQuayPhut',   N'40',       N'Số phút đóng quầy check-in sân bay nội địa trước giờ bay'),
('QuayDauTauPhut',        N'45',       N'Thời gian quay đầu tàu bay tối thiểu giữa 2 chuyến (phút)'),
('NguongDuyetHoanTien',   N'5000000',  N'Ngưỡng số tiền hoàn (VNĐ) vượt mức yêu cầu Trưởng nhóm/Vận hành duyệt'),
('SlaTiepNhanPhut',       N'120',      N'SLA tiếp nhận yêu cầu mới (phút)'),
('SlaHuyDoiGio',          N'24',       N'SLA hoàn tất yêu cầu hủy/đổi vé (giờ)'),
('SlaDuyetCkGio',         N'4',        N'SLA duyệt minh chứng chuyển khoản (giờ)'),
('SlaSuaThongTinGio',     N'12',       N'SLA xử lý yêu cầu sửa thông tin vé (giờ)'),
('SlaChatPhut',           N'5',        N'SLA phản hồi tin nhắn chat đầu tiên (phút)'),
('GiaMinNoiDia',          N'390000',   N'Giá vé cơ bản tối thiểu tuyến nội địa (VNĐ)'),
('GiaMinQuocTe',          N'1200000',  N'Giá vé cơ bản tối thiểu tuyến quốc tế (VNĐ)'),
('GiaMaxCoBan',           N'25000000', N'Giá vé cơ bản tối đa (VNĐ)'),
('PHI_DOI_VE',            N'150000',   N'Phí đổi vé cố định mọi hạng (VNĐ)'),
('SoLanSaiToiDa',         N'5',        N'Số lần đăng nhập sai tối đa trước khi khóa tạm'),
('ThoiGianKhoaPhut',      N'15',       N'Thời gian khóa tạm tài khoản khi đăng nhập sai (phút)'),
('VAT_DEMO_RATE',         N'10',       N'Thuế suất GTGT mô phỏng trên chứng từ đồ án.');

-- 7.2. Cấu hình thuế phí thống nhất (6 dòng)
INSERT INTO dbo.CauHinhThuePhi (Loai, DoiTuong, SoTien, TuNgay, DenNgay, TrangThai, GhiChu) VALUES
('NOI_DIA', N'Người lớn', 220000, '2026-01-01', NULL, 1, N'PSC 100k + Soi chiếu an ninh 20k + Quản trị/VAT 100k'),
('NOI_DIA', N'Trẻ em',    110000, '2026-01-01', NULL, 1, N'50% thuế phí sân bay người lớn nội địa'),
('NOI_DIA', N'Em bé',          0, '2026-01-01', NULL, 1, N'Miễn thuế phí sân bay cho em bé dưới 2 tuổi'),
('QUOC_TE', N'Người lớn', 550000, '2026-01-01', NULL, 1, N'Thuế phí cảng hàng không quốc tế & an ninh'),
('QUOC_TE', N'Trẻ em',    275000, '2026-01-01', NULL, 1, N'50% thuế phí người lớn tuyến quốc tế'),
('QUOC_TE', N'Em bé',          0, '2026-01-01', NULL, 1, N'Miễn thuế phí cho em bé dưới 2 tuổi');

-- 7.3. Mẫu trả lời nhanh CSKH (6 mẫu)
INSERT INTO dbo.MauTraLoiNhanh (TieuDe, NoiDung, MaVaiTro, TrangThai) VALUES
(N'Lời chào tiêu chuẩn',     N'Xin chào Quý khách! Em là chuyên viên CSKH SkyVN Air. Em đã tiếp nhận yêu cầu của mình và sẽ kiểm tra hỗ trợ ngay ạ.', 4, 1),
(N'Hỏi mã PNR & giấy tờ',    N'Để em kiểm tra nhanh hồ sơ đặt chỗ, Quý khách vui lòng cung cấp giúp em Mã đặt chỗ (PNR) hoặc số điện thoại đặt vé ạ.', 4, 1),
(N'Chính sách hủy vé 72h',   N'Theo quy định SkyVN Air: Hủy vé trước giờ bay >72 giờ được hoàn theo mức gói giá (mặc định 80%), từ 0–72 giờ hoàn 50%. Trường hợp chuyến bay bị hãng hoãn/hủy được hỗ trợ đổi/hoàn miễn phí 100%.', 4, 1),
(N'Hướng dẫn xuất VAT 72h',  N'Quý khách có thể gửi yêu cầu xuất hóa đơn VAT trong vòng 72 giờ kể từ thời điểm thanh toán tại mục Tra cứu PNR → Xuất VAT Cá nhân/Doanh nghiệp.', 4, 1),
(N'Kiểm tra minh chứng CK',  N'Em đã nhận được thông tin thanh toán của Quý khách và đã chuyển sang bộ phận Thu ngân kiểm tra đối soát ưu tiên. Kết quả sẽ có thông báo ngay khi hoàn tất ạ!', 4, 1),
(N'Kết thúc phiên hỗ trợ',   N'Cảm ơn Quý khách đã liên hệ SkyVN Air! Nếu cần hỗ trợ thêm, Quý khách chỉ cần nhắn lại ngay tại hộp thư này. Kính chúc Quý khách có chuyến bay tốt đẹp!', 4, 1);
GO

-- 1. Hãng Hàng Không (5 hãng)
INSERT INTO HangHangKhong (MaHang, TenHang, QuocGia, Logo, TrangThai) VALUES
('VN', N'Vietnam Airlines',               N'Việt Nam', '/images/airlines/VN.svg', 1),
('VJ', N'Vietjet Air',                     N'Việt Nam', '/images/airlines/VJ.svg', 1),
('QH', N'Bamboo Airways',                  N'Việt Nam', '/images/airlines/QH.svg', 1),
('VU', N'Vietravel Airlines',              N'Việt Nam', '/images/airlines/VU.svg', 1),
('0V', N'VASCO (Hàng không Vùng)',         N'Việt Nam', '/images/airlines/0V.svg', 1);

-- 2. Sân Bay (23 sân bay: 20 nội địa + 3 quốc tế gần cho kiểm tra transit/hộ chiếu 6 tháng)
INSERT INTO SanBay (MaSanBay, TenSanBay, ThanhPho, QuocGia, KhuVuc, HinhAnhUrl, HinhAnhBannerUrl, MoTaDiemDen, TrangThai) VALUES
('SGN', N'Sân bay Quốc tế Tân Sơn Nhất', N'TP. Hồ Chí Minh',   N'Việt Nam', N'Miền Nam',   '/images/destinations/SGN.jpg', '/images/destinations/SGN.jpg', N'Trung tâm kinh tế sôi động bậc nhất Việt Nam.', 1),
('HAN', N'Sân bay Quốc tế Nội Bài',      N'Hà Nội',             N'Việt Nam', N'Miền Bắc',   '/images/destinations/HAN.jpg', '/images/destinations/HAN.jpg', N'Thủ đô nghìn năm văn hiến với Hồ Gươm & Phố cổ.', 1),
('DAD', N'Sân bay Quốc tế Đà Nẵng',      N'Đà Nẵng',            N'Việt Nam', N'Miền Trung', '/images/destinations/DAD.jpg', '/images/destinations/DAD.jpg', N'Thành phố đáng sống bên bờ sông Hàn và biển Mỹ Khê.', 1),
('CXR', N'Sân bay Quốc tế Cam Ranh',     N'Nha Trang',          N'Việt Nam', N'Miền Trung', '/images/destinations/CXR.jpg', '/images/destinations/CXR.jpg', N'Vịnh biển ngọc nắng ấm quanh năm tại Khánh Hòa.', 1),
('PQC', N'Sân bay Quốc tế Phú Quốc',     N'Phú Quốc',           N'Việt Nam', N'Miền Nam',   '/images/destinations/PQC.jpg', '/images/destinations/PQC.jpg', N'Đảo Ngọc thiên đường nghỉ dưỡng Tây Nam Bộ.', 1),
('HPH', N'Sân bay Quốc tế Cát Bi',       N'Hải Phòng',          N'Việt Nam', N'Miền Bắc',   '/images/destinations/HPH.jpg', '/images/destinations/HPH.jpg', N'Thành phố cảng cửa ngõ vịnh Bắc Bộ & Cát Bà.', 1),
('VCA', N'Sân bay Quốc tế Cần Thơ',      N'Cần Thơ',            N'Việt Nam', N'Miền Nam',   '/images/destinations/VCA.jpg', '/images/destinations/VCA.jpg', N'Thủ phủ Tây Đô nổi tiếng chợ nổi Cái Răng.', 1),
('VII', N'Sân bay Quốc tế Vinh',         N'Vinh',               N'Việt Nam', N'Miền Trung', '/images/destinations/VII.jpg', '/images/destinations/VII.jpg', N'Trung tâm Bắc Trung Bộ giàu truyền thống lịch sử.', 1),
('HUI', N'Sân bay Quốc tế Phú Bài',      N'Huế',                N'Việt Nam', N'Miền Trung', '/images/destinations/HUI.jpg', '/images/destinations/HUI.jpg', N'Cố đô mộng mơ bên dòng sông Hương trữ tình.', 1),
('UIH', N'Sân bay Phù Cát',              N'Quy Nhơn',           N'Việt Nam', N'Miền Trung', '/images/destinations/UIH.jpg', '/images/destinations/UIH.jpg', N'Biển xanh Kỳ Co - Eo Gió đầy nắng gió Bình Định.', 1),
('DLI', N'Sân bay Liên Khương',          N'Đà Lạt',             N'Việt Nam', N'Tây Nguyên', '/images/destinations/DLI.jpg', '/images/destinations/DLI.jpg', N'Thành phố ngàn hoa khí hậu ôn đới quanh năm.', 1),
('VCS', N'Sân bay Côn Đảo',              N'Côn Đảo',            N'Việt Nam', N'Miền Nam',   '/images/destinations/VCS.jpg', '/images/destinations/VCS.jpg', N'Quần đảo hoang sơ linh thiêng ngoài khơi Bà Rịa.', 1),
('DIN', N'Sân bay Điện Biên Phủ',        N'Điện Biên',          N'Việt Nam', N'Tây Bắc',    '/images/destinations/DIN.jpg', '/images/destinations/DIN.jpg', N'Vùng đất lịch sử hào hùng giữa núi rừng Tây Bắc.', 1),
('BMV', N'Sân bay Buôn Ma Thuột',        N'Buôn Ma Thuột',      N'Việt Nam', N'Tây Nguyên', '/images/destinations/BMV.jpg', '/images/destinations/BMV.jpg', N'Thủ phủ cà phê đại ngàn Đắk Lắk.', 1),
('THD', N'Sân bay Thọ Xuân',             N'Thanh Hóa',          N'Việt Nam', N'Miền Trung', '/images/destinations/THD.jpg', '/images/destinations/THD.jpg', N'Cửa ngõ Sầm Sơn & di sản Thành Nhà Hồ.', 1),
('VCL', N'Sân bay Chu Lai',              N'Quảng Nam',          N'Việt Nam', N'Miền Trung', '/images/destinations/VCL.jpg', '/images/destinations/VCL.jpg', N'Kết nối phố cổ Hội An và thánh địa Mỹ Sơn.', 1),
('TBB', N'Sân bay Tuy Hòa',              N'Phú Yên',            N'Việt Nam', N'Miền Trung', '/images/destinations/TBB.jpg', '/images/destinations/TBB.jpg', N'Xứ Nẫu hoa vàng trên cỏ xanh và Gành Đá Đĩa.', 1),
('VKG', N'Sân bay Rạch Giá',             N'Kiên Giang',         N'Việt Nam', N'Miền Nam',   '/images/destinations/VKG.jpg', '/images/destinations/VKG.jpg', N'Cửa ngõ đất liền đi Nam Du và Phú Quốc.', 1),
('CAH', N'Sân bay Cà Mau',               N'Cà Mau',             N'Việt Nam', N'Miền Nam',   '/images/destinations/CAH.jpg', '/images/destinations/CAH.jpg', N'Vùng đất mũi cực Nam thiêng liêng của Tổ quốc.', 1),
('PXU', N'Sân bay Pleiku',               N'Gia Lai',            N'Việt Nam', N'Tây Nguyên', '/images/destinations/PXU.jpg', '/images/destinations/PXU.jpg', N'Biển Hồ xanh ngát giữa cao nguyên đất đỏ.', 1),
('BKK', N'Sân bay Quốc tế Suvarnabhumi', N'Bangkok',            N'Thái Lan', N'Quốc tế',    '/images/destinations/BKK.jpg', '/images/destinations/BKK.jpg', N'Thủ đô sôi động với ẩm thực và văn hóa chùa vàng.', 1),
('SIN', N'Sân bay Quốc tế Changi',       N'Singapore',          N'Singapore',N'Quốc tế',    '/images/destinations/SIN.jpg', '/images/destinations/SIN.jpg', N'Đảo quốc hiện đại với Marina Bay và Jewel Changi.', 1),
('ICN', N'Sân bay Quốc tế Incheon',      N'Seoul',              N'Hàn Quốc', N'Quốc tế',    '/images/destinations/ICN.jpg', '/images/destinations/ICN.jpg', N'Thành phố kết hợp truyền thống và công nghệ K-Culture.', 1);

-- 3. Tuyến Bay (54 tuyến bay 2 chiều)
INSERT INTO TuyenBay (MaTuyenBay, MaSanBayDi, MaSanBayDen, KhoangCachKm) VALUES
('SGN-HAN', 'SGN', 'HAN', 1160), ('HAN-SGN', 'HAN', 'SGN', 1160),
('SGN-DAD', 'SGN', 'DAD', 605),  ('DAD-SGN', 'DAD', 'SGN', 605),
('HAN-DAD', 'HAN', 'DAD', 630),  ('DAD-HAN', 'DAD', 'HAN', 630),
('SGN-PQC', 'SGN', 'PQC', 300),  ('PQC-SGN', 'PQC', 'SGN', 300),
('HAN-PQC', 'HAN', 'PQC', 1230), ('PQC-HAN', 'PQC', 'HAN', 1230),
('SGN-CXR', 'SGN', 'CXR', 310),  ('CXR-SGN', 'CXR', 'SGN', 310),
('HAN-CXR', 'HAN', 'CXR', 1050), ('CXR-HAN', 'CXR', 'HAN', 1050),
('SGN-DLI', 'SGN', 'DLI', 220),  ('DLI-SGN', 'DLI', 'SGN', 220),
('HAN-DLI', 'HAN', 'DLI', 1080), ('DLI-HAN', 'DLI', 'HAN', 1080),
('SGN-HPH', 'SGN', 'HPH', 1110), ('HPH-SGN', 'HPH', 'SGN', 1110),
('SGN-VII', 'SGN', 'VII', 920),  ('VII-SGN', 'VII', 'SGN', 920),
('SGN-HUI', 'SGN', 'HUI', 640),  ('HUI-SGN', 'HUI', 'SGN', 640),
('HAN-HUI', 'HAN', 'HUI', 540),  ('HUI-HAN', 'HUI', 'HAN', 540),
('SGN-UIH', 'SGN', 'UIH', 450),  ('UIH-SGN', 'UIH', 'SGN', 450),
('HAN-UIH', 'HAN', 'UIH', 820),  ('UIH-HAN', 'UIH', 'HAN', 820),
('SGN-VCS', 'SGN', 'VCS', 230),  ('VCS-SGN', 'VCS', 'SGN', 230),
('SGN-VCA', 'SGN', 'VCA', 165),  ('VCA-SGN', 'VCA', 'SGN', 165),
('HAN-VCA', 'HAN', 'VCA', 1210), ('VCA-HAN', 'VCA', 'HAN', 1210),
('HAN-DIN', 'HAN', 'DIN', 290),  ('DIN-HAN', 'DIN', 'HAN', 290),
('SGN-BMV', 'SGN', 'BMV', 260),  ('BMV-SGN', 'BMV', 'SGN', 260),
('SGN-THD', 'SGN', 'THD', 1040), ('THD-SGN', 'THD', 'SGN', 1040),
('SGN-PXU', 'SGN', 'PXU', 390),  ('PXU-SGN', 'PXU', 'SGN', 390),
('SGN-TBB', 'SGN', 'TBB', 420),  ('TBB-SGN', 'TBB', 'SGN', 420),
('SGN-VCL', 'SGN', 'VCL', 550),  ('VCL-SGN', 'VCL', 'SGN', 550),
('SGN-SIN', 'SGN', 'SIN', 1090), ('SIN-SGN', 'SIN', 'SGN', 1090),
('SGN-BKK', 'SGN', 'BKK', 745),  ('BKK-SGN', 'BKK', 'SGN', 745),
('HAN-ICN', 'HAN', 'ICN', 2740), ('ICN-HAN', 'ICN', 'HAN', 2740);

-- 4. Hạng Ghế
INSERT INTO HangGhe (MaHangGhe, TenHangGhe, HeSoGia, MoTa) VALUES
('ECO', N'Hạng Phổ Thông',  1.00, N'Hành lý xách tay 7kg/12kg, chỗ ngồi tiêu chuẩn'),
('BUS', N'Hạng Thương Gia', 2.00, N'Phòng chờ VIP, ưu tiên làm thủ tục, hành lý ký gửi 30kg'),
('FIR', N'Hạng Nhất',       3.50, N'Khoang riêng cao cấp, ẩm thực thượng hạng, xe đưa đón');

-- 5. Máy Bay (22 tàu bay) + Sinh Sơ đồ Ghế tự động bằng vòng lặp SQL
INSERT INTO MayBay (MaMayBay, TenMayBay, MaHang, TongSoGhe, TrangThai) VALUES
('VN-A888', N'Boeing 787-9 Dreamliner', 'VN', 1, N'Sẵn sàng'),
('VN-A350', N'Airbus A350-900',         'VN', 1, N'Sẵn sàng'),
('VN-A321', N'Airbus A321neo',          'VN', 1, N'Sẵn sàng'),
('VN-A322', N'Airbus A321-200',         'VN', 1, N'Sẵn sàng'),
('VN-A323', N'Airbus A321neo',          'VN', 1, N'Sẵn sàng'),
('VN-A324', N'Airbus A321neo',          'VN', 1, N'Sẵn sàng'),
('VJ-A321', N'Airbus A321neo',          'VJ', 1, N'Sẵn sàng'),
('VJ-A322', N'Airbus A321-200',         'VJ', 1, N'Sẵn sàng'),
('VJ-A323', N'Airbus A320-200',         'VJ', 1, N'Sẵn sàng'),
('VJ-A324', N'Airbus A321neo',          'VJ', 1, N'Sẵn sàng'),
('VJ-A330', N'Airbus A330-300',         'VJ', 1, N'Sẵn sàng'),
('QH-A320', N'Airbus A320neo',          'QH', 1, N'Sẵn sàng'),
('QH-A321', N'Airbus A321neo',          'QH', 1, N'Sẵn sàng'),
('QH-A322', N'Airbus A320-200',         'QH', 1, N'Sẵn sàng'),
('QH-A787', N'Boeing 787-9 Dreamliner', 'QH', 1, N'Sẵn sàng'),
('VU-A321', N'Airbus A321-200',         'VU', 1, N'Sẵn sàng'),
('VU-A320', N'Airbus A320-200',         'VU', 1, N'Sẵn sàng'),
('VU-A322', N'Airbus A321neo',          'VU', 1, N'Sẵn sàng'),
('0V-A072', N'ATR 72-600 Côn Đảo',      '0V', 1, N'Sẵn sàng'),
('0V-A073', N'ATR 72-600 Vùng',         '0V', 1, N'Sẵn sàng'),
('VN-A325', N'Airbus A320neo',          'VN', 1, N'Sẵn sàng'),
('VJ-A325', N'Airbus A321neo',          'VJ', 1, N'Sẵn sàng');

DECLARE @MB varchar(15), @TenMB nvarchar(60);
DECLARE cur_MB CURSOR LOCAL FAST_FORWARD FOR SELECT MaMayBay, TenMayBay FROM MayBay;
OPEN cur_MB;
FETCH NEXT FROM cur_MB INTO @MB, @TenMB;
WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @r int;
    -- Hàng 01-02: Thương gia (4 ghế/hàng: A, C, D, F)
    SET @r = 1;
    WHILE @r <= 2
    BEGIN
        INSERT INTO GheNgoi (MaMayBay, SoGhe, MaHangGhe, ViTri, GiaChonGhe, TrangThai) VALUES
        (@MB, RIGHT('0' + CAST(@r AS varchar), 2) + 'A', 'BUS', N'Cửa sổ', 0, 1),
        (@MB, RIGHT('0' + CAST(@r AS varchar), 2) + 'C', 'BUS', N'Lối đi', 0, 1),
        (@MB, RIGHT('0' + CAST(@r AS varchar), 2) + 'D', 'BUS', N'Lối đi', 0, 1),
        (@MB, RIGHT('0' + CAST(@r AS varchar), 2) + 'F', 'BUS', N'Cửa sổ', 0, 1);
        SET @r = @r + 1;
    END

    -- Hàng 10-19 (hoặc 10-18 cho ATR72): Phổ thông phân tầng giá chuẩn Vietjet Air thực tế
    -- H10 Đỏ (Ghế cao cấp ECO: 90k), H11-12 Tím (Hàng trước: 40k), H14 Xanh dương (Để chân rộng: 90k), H13/15-19 Xanh lá (Tiêu chuẩn: 30k cửa sổ/lối đi, 0đ giữa)
    SET @r = 10;
    DECLARE @MaxRow int = CASE WHEN @TenMB LIKE '%ATR%' THEN 18 ELSE 19 END;
    WHILE @r <= @MaxRow
    BEGIN
        DECLARE @FeeWin   money = CASE WHEN @r IN (10, 14) THEN 90000 WHEN @r BETWEEN 11 AND 12 THEN 40000 ELSE 30000 END;
        DECLARE @FeeAisle money = CASE WHEN @r IN (10, 14) THEN 90000 WHEN @r BETWEEN 11 AND 12 THEN 40000 ELSE 30000 END;
        DECLARE @FeeMid   money = CASE WHEN @r IN (10, 14) THEN 90000 WHEN @r BETWEEN 11 AND 12 THEN 40000 ELSE 0     END;

        IF @TenMB LIKE '%ATR%'
        BEGIN
            INSERT INTO GheNgoi (MaMayBay, SoGhe, MaHangGhe, ViTri, GiaChonGhe, TrangThai) VALUES
            (@MB, CAST(@r AS varchar) + 'A', 'ECO', N'Cửa sổ', @FeeWin, 1),
            (@MB, CAST(@r AS varchar) + 'C', 'ECO', N'Lối đi', @FeeAisle, 1),
            (@MB, CAST(@r AS varchar) + 'D', 'ECO', N'Lối đi', @FeeAisle, 1),
            (@MB, CAST(@r AS varchar) + 'F', 'ECO', N'Cửa sổ', @FeeWin, 1);
        END
        ELSE
        BEGIN
            INSERT INTO GheNgoi (MaMayBay, SoGhe, MaHangGhe, ViTri, GiaChonGhe, TrangThai) VALUES
            (@MB, CAST(@r AS varchar) + 'A', 'ECO', N'Cửa sổ', @FeeWin,   1),
            (@MB, CAST(@r AS varchar) + 'B', 'ECO', N'Giữa',   @FeeMid,   1),
            (@MB, CAST(@r AS varchar) + 'C', 'ECO', N'Lối đi', @FeeAisle, 1),
            (@MB, CAST(@r AS varchar) + 'D', 'ECO', N'Lối đi', @FeeAisle, 1),
            (@MB, CAST(@r AS varchar) + 'E', 'ECO', N'Giữa',   @FeeMid,   1),
            (@MB, CAST(@r AS varchar) + 'F', 'ECO', N'Cửa sổ', @FeeWin,   1);
        END
        SET @r = @r + 1;
    END

    UPDATE MayBay SET TongSoGhe = (SELECT COUNT(*) FROM GheNgoi WHERE MaMayBay = @MB AND TrangThai = 1) WHERE MaMayBay = @MB;
    FETCH NEXT FROM cur_MB INTO @MB, @TenMB;
END
CLOSE cur_MB;
DEALLOCATE cur_MB;
GO

-- 5b. Gói Giá (5 gói Fare Family)
DECLARE @PhiDoiCauHinh money = (SELECT CONVERT(money, GiaTri) FROM dbo.CauHinhHeThong WHERE MaCauHinh = 'PHI_DOI_VE');
INSERT INTO dbo.GoiGia (MaGoi, TenGoi, MaHangGhe, HanhLyXachTayKg, HanhLyKyGuiKg, ChoPhepDoi, PhiDoi, ChoPhepHoan, PhanTramHoanToiDa, DuocChonGheMienPhi, DuocUuTienCheckIn, HeSoGia, MoTa, TrangThai) VALUES
('ECO_SAVER', N'Phổ thông Tiết kiệm',   'ECO',  7,  0, 1, @PhiDoiCauHinh, 0,   0.00, 0, 0, 1.00, N'Giá siêu tiết kiệm, hành lý xách tay 7kg, đổi chuyến có phí, không hoàn vé (trừ sự cố hãng).', 1),
('ECO_STD',   N'Phổ thông Tiêu chuẩn',  'ECO',  7, 20, 1, @PhiDoiCauHinh, 1,  80.00, 0, 0, 1.18, N'Gồm 20kg ký gửi, đổi chuyến có phí, hoàn đến 80% khi báo trước >72h.', 1),
('ECO_FLEX',  N'Phổ thông Linh hoạt',   'ECO', 10, 30, 1, @PhiDoiCauHinh, 1,  90.00, 1, 1, 1.40, N'Miễn phí chọn ghế, 30kg ký gửi, hoàn đến 90% trước >72h.', 1),
('BUS_STD',   N'Thương gia Tiêu chuẩn', 'BUS', 12, 32, 1, @PhiDoiCauHinh, 1,  95.00, 1, 1, 2.00, N'Khoang Thương gia, phòng chờ VIP Lotus, ưu tiên check-in, 32kg ký gửi.', 1),
('FIR_VIP',   N'Hạng Nhất Đẳng cấp',    'FIR', 14, 40, 1, @PhiDoiCauHinh, 1, 100.00, 1, 1, 3.50, N'Khoang riêng cao cấp, 40kg ký gửi, xe đưa đón sân đỗ, hoàn vé linh hoạt.', 1);
GO

-- 6. Sinh >= 1,600 Chuyến Bay thực tế phủ từ hôm nay -5 ngày đến +185 ngày (gồm cả T12/2026 & T01-T02/2027)
DECLARE @StartDate date = DATEADD(DAY, -5, CAST(GETDATE() AS date));
DECLARE @EndDate   date = DATEADD(DAY, 185, CAST(GETDATE() AS date));
DECLARE @CurDate   date = @StartDate;
DECLARE @DayIdx    int = 0;

WHILE @CurDate <= @EndDate
BEGIN
    DECLARE @DCode varchar(8) = CONVERT(varchar(6), @CurDate, 12); -- YYMMDD
    DECLARE @WeekendFactor money = CASE WHEN DATEPART(WEEKDAY, @CurDate) IN (1, 6, 7) THEN 180000 ELSE 0 END;
    DECLARE @PeakTetFactor money = CASE WHEN MONTH(@CurDate) IN (12, 1, 2) THEN 250000 ELSE 0 END;
    DECLARE @State nvarchar(30) = CASE WHEN @CurDate < CAST(GETDATE() AS date) THEN N'Đã cất cánh' ELSE N'Đang mở bán' END;

    -- Sáng / Chiều / Tối trên các trục chính SGN <-> HAN, SGN <-> DAD, HAN <-> DAD, PQC, CXR
    INSERT INTO ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
    SELECT v.MaCB, v.MaTB, v.MaMB, v.GioBay, DATEADD(MINUTE, v.Phut, v.GioBay), v.Phut, v.Gia, mb.TongSoGhe, @State
    FROM (VALUES
        -- SGN <-> HAN (4 chuyến đi + 4 chuyến về mỗi ngày để có giá theo ngày & khứ hồi khớp giờ)
        ('VN120-' + @DCode, 'SGN-HAN', 'VN-A888', DATEADD(HOUR, 6,  CAST(@CurDate AS datetime)), 130, 1290000 + @WeekendFactor + @PeakTetFactor + ((@DayIdx % 4) * 50000)),
        ('VJ150-' + @DCode, 'SGN-HAN', 'VJ-A321', DATEADD(HOUR, 9,  CAST(@CurDate AS datetime)), 130,  790000 + @WeekendFactor + @PeakTetFactor + ((@DayIdx % 5) * 40000)),
        ('QH202-' + @DCode, 'SGN-HAN', 'QH-A787', DATEADD(HOUR, 14, CAST(@CurDate AS datetime)), 135, 1090000 + @WeekendFactor + @PeakTetFactor),
        ('VU302-' + @DCode, 'SGN-HAN', 'VU-A321', DATEADD(HOUR, 19, CAST(@CurDate AS datetime)), 135,  890000 + @WeekendFactor + ((@DayIdx % 3) * 60000)),
        ('VN121-' + @DCode, 'HAN-SGN', 'VN-A350', DATEADD(HOUR, 7,  CAST(@CurDate AS datetime)), 135, 1320000 + @WeekendFactor + @PeakTetFactor),
        ('VJ151-' + @DCode, 'HAN-SGN', 'VJ-A322', DATEADD(HOUR, 11, CAST(@CurDate AS datetime)), 135,  810000 + @WeekendFactor + @PeakTetFactor + ((@DayIdx % 5) * 40000)),
        ('QH203-' + @DCode, 'HAN-SGN', 'QH-A320', DATEADD(HOUR, 15, CAST(@CurDate AS datetime)), 135, 1120000 + @WeekendFactor),
        ('VU303-' + @DCode, 'HAN-SGN', 'VU-A320', DATEADD(HOUR, 20, CAST(@CurDate AS datetime)), 135,  850000 + ((@DayIdx % 4) * 50000)),
        -- SGN <-> DAD & HAN <-> DAD
        ('VJ201-' + @DCode, 'SGN-DAD', 'VJ-A323', DATEADD(HOUR, 8,  CAST(@CurDate AS datetime)),  80,  690000 + @WeekendFactor + ((@DayIdx % 4) * 35000)),
        ('VN214-' + @DCode, 'SGN-DAD', 'VN-A321', DATEADD(HOUR, 16, CAST(@CurDate AS datetime)),  80, 1050000 + @WeekendFactor + @PeakTetFactor),
        ('VJ202-' + @DCode, 'DAD-SGN', 'VJ-A323', DATEADD(HOUR, 11, CAST(@CurDate AS datetime)),  80,  710000 + @WeekendFactor + ((@DayIdx % 4) * 35000)),
        ('VN215-' + @DCode, 'DAD-SGN', 'VN-A321', DATEADD(HOUR, 19, CAST(@CurDate AS datetime)),  80, 1080000 + @WeekendFactor),
        ('VN310-' + @DCode, 'HAN-DAD', 'VN-A322', DATEADD(HOUR, 8,  CAST(@CurDate AS datetime)),  80,  990000 + @WeekendFactor),
        ('VJ312-' + @DCode, 'DAD-HAN', 'VJ-A324', DATEADD(HOUR, 14, CAST(@CurDate AS datetime)),  80,  720000 + @WeekendFactor),
        -- Du lịch + Hub nối chuyến (SGN <-> VCS, SGN <-> PQC, HAN <-> PQC, SGN <-> CXR, HPH <-> SGN, VII <-> HAN, HAN <-> DIN, VCA <-> SGN)
        ('VJ452-' + @DCode, 'SGN-PQC', 'VJ-A325', DATEADD(HOUR, 10, CAST(@CurDate AS datetime)),  65,  650000 + ((@DayIdx % 4) * 40000)),
        ('VN453-' + @DCode, 'PQC-SGN', 'VN-A323', DATEADD(HOUR, 16, CAST(@CurDate AS datetime)),  65,  890000 + @WeekendFactor),
        ('QH410-' + @DCode, 'HAN-PQC', 'QH-A321', DATEADD(HOUR, 11, CAST(@CurDate AS datetime)), 125, 1190000 + @PeakTetFactor),
        ('0V101-' + @DCode, 'SGN-VCS', '0V-A072', DATEADD(HOUR, 10, CAST(@CurDate AS datetime)),  55, 1650000 + @WeekendFactor),
        ('0V102-' + @DCode, 'VCS-SGN', '0V-A073', DATEADD(HOUR, 15, CAST(@CurDate AS datetime)),  55, 1650000 + @WeekendFactor),
        ('VN510-' + @DCode, 'SGN-CXR', 'VN-A324', DATEADD(HOUR, 12, CAST(@CurDate AS datetime)),  65,  820000 + ((@DayIdx % 3) * 45000)),
        ('VJ511-' + @DCode, 'CXR-SGN', 'VJ-A330', DATEADD(HOUR, 18, CAST(@CurDate AS datetime)),  65,  760000 + ((@DayIdx % 3) * 45000))
    ) v (MaCB, MaTB, MaMB, GioBay, Phut, Gia)
    JOIN MayBay mb ON v.MaMB = mb.MaMayBay;

    -- Cặp chuyến nối tuyến mỗi ngày (HPH->SGN + SGN->VCS, DIN->HAN + HAN->SGN, VII->HAN + HAN->PQC, VCA->SGN + SGN->DAD)
    IF @DayIdx % 2 = 0
    BEGIN
        INSERT INTO ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
        SELECT v.MaCB, v.MaTB, v.MaMB, v.GioBay, DATEADD(MINUTE, v.Phut, v.GioBay), v.Phut, v.Gia, mb.TongSoGhe, @State
        FROM (VALUES
            ('VN601-' + @DCode, 'HPH-SGN', 'VN-A325', DATEADD(HOUR, 6,  CAST(@CurDate AS datetime)), 125, 1050000),
            ('VN720-' + @DCode, 'DIN-HAN', '0V-A072', DATEADD(HOUR, 8,  CAST(@CurDate AS datetime)),  60,  980000),
            ('VJ620-' + @DCode, 'SGN-DLI', 'VJ-A324', DATEADD(HOUR, 13, CAST(@CurDate AS datetime)),  55,  620000),
            ('VU410-' + @DCode, 'SGN-HUI', 'VU-A322', DATEADD(HOUR, 15, CAST(@CurDate AS datetime)),  80,  780000),
            ('VN901-' + @DCode, 'SGN-SIN', 'VN-A350', DATEADD(HOUR, 9,  CAST(@CurDate AS datetime)), 125, 2250000),
            ('VN902-' + @DCode, 'SIN-SGN', 'VN-A350', DATEADD(HOUR, 15, CAST(@CurDate AS datetime)), 125, 2350000),
            ('VJ910-' + @DCode, 'SGN-BKK', 'VJ-A321', DATEADD(HOUR, 11, CAST(@CurDate AS datetime)),  95, 1790000),
            ('QH950-' + @DCode, 'HAN-ICN', 'QH-A787', DATEADD(HOUR, 22, CAST(@CurDate AS datetime)), 270, 3950000)
        ) v (MaCB, MaTB, MaMB, GioBay, Phut, Gia)
        JOIN MayBay mb ON v.MaMB = mb.MaMayBay;
    END

    SET @CurDate = DATEADD(DAY, 1, @CurDate);
    SET @DayIdx = @DayIdx + 1;
END
GO

-- Chèn thêm các mã chuyến bay đặc trưng dễ nhớ ở ngày gần nhất (Hôm nay + 3 ngày) cho demo nhanh & Transit
DECLARE @DemoDate date = DATEADD(DAY, 3, CAST(GETDATE() AS date));
INSERT INTO ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
SELECT v.MaCB, v.MaTB, v.MaMB, v.GioBay, DATEADD(MINUTE, v.Phut, v.GioBay), v.Phut, v.Gia, mb.TongSoGhe, N'Đang mở bán'
FROM (VALUES
    ('VN120', 'SGN-HAN', 'VN-A888', DATEADD(HOUR, 8,  CAST(@DemoDate AS datetime)), 135, 1350000),
    ('VN121', 'HAN-SGN', 'VN-A888', DATEADD(HOUR, 14, CAST(@DemoDate AS datetime)), 135, 1380000),
    ('VJ201', 'SGN-DAD', 'VJ-A321', DATEADD(HOUR, 9,  CAST(@DemoDate AS datetime)),  80,  890000),
    ('VN214', 'DAD-SGN', 'VN-A321', DATEADD(HOUR, 17, CAST(@DemoDate AS datetime)),  80, 1150000),
    ('0V101', 'SGN-VCS', '0V-A072', DATEADD(HOUR, 10, CAST(@DemoDate AS datetime)),  55, 1750000),
    ('VJ452', 'SGN-PQC', 'VJ-A321', DATEADD(HOUR, 11, CAST(@DemoDate AS datetime)),  60,  790000),
    ('VN850', 'HPH-SGN', 'VN-A325', DATEADD(HOUR, 6,  CAST(@DemoDate AS datetime)), 125, 1150000),
    ('VN909', 'SGN-SIN', 'VN-A350', DATEADD(HOUR, 13, CAST(@DemoDate AS datetime)), 125, 2150000)
) v (MaCB, MaTB, MaMB, GioBay, Phut, Gia)
JOIN MayBay mb ON v.MaMB = mb.MaMayBay;

INSERT INTO ChiTietChuyenBay (MaChuyenBay, MaSanBayTG, ThoiGianDung, ThuTuDung, GhiChu) VALUES
('VN850', 'DAD', 45, 1, N'Dừng kỹ thuật 45 phút tại Đà Nẵng');
GO

-- Điền quầy check-in, cổng ra tàu & băng chuyền hành lý mặc định cho toàn bộ chuyến bay mẫu
UPDATE dbo.ChuyenBay
SET QuayCheckIn      = ISNULL(QuayCheckIn, N'C01–C06'),
    CongRaTau        = ISNULL(CongRaTau, N'G' + CAST(10 + (ABS(CHECKSUM(MaChuyenBay)) % 15) AS nvarchar(5))),
    BangChuyenHanhLy = ISNULL(BangChuyenHanhLy, N'B' + CAST(1 + (ABS(CHECKSUM(MaChuyenBay)) % 6) AS nvarchar(5)))
WHERE QuayCheckIn IS NULL OR CongRaTau IS NULL;
GO

-- 7. Dịch vụ bổ sung (12 gói dịch vụ đầy đủ gồm Hành lý 15kg & Bảo hiểm mô phỏng V4)
INSERT INTO dbo.DichVuBoSung (MaDV, TenDV, LoaiDV, DonGia, MoTa, GioiHanGioTruocBay, TrangThai) VALUES
('BG15',  N'Hành lý ký gửi 15kg',                  N'Hành lý',   150000, N'Gói hành lý ký gửi 15kg trong danh mục đồ án.', 3, 1),
('BG20',  N'Hành lý ký gửi 20kg',                  N'Hành lý',   200000, N'Thêm 1 kiện hành lý ký gửi tối đa 20kg (đặt trước)', 3, 1),
('BG30',  N'Hành lý ký gửi 30kg',                  N'Hành lý',   300000, N'Thêm 1 kiện hành lý ký gửi tối đa 30kg (đặt trước)', 3, 1),
('BG40',  N'Hành lý quá khổ / Thể thao 40kg',      N'Hành lý',   400000, N'Tối đa 2 kiện không quá 32kg/kiện', 3, 1),
('ML01',  N'Suất ăn nóng Cơm Gà Hội An + Nước',    N'Suất ăn',    75000, N'Suất ăn nóng Sky Café phục vụ trên chuyến bay', 3, 1),
('ML02',  N'Bánh mì truyền thống / Chay + Trà',    N'Suất ăn',    55000, N'Thực đơn ăn nhẹ tiêu chuẩn + nước suối', 3, 1),
('ML03',  N'Combo Phở Bò Bầu Trời & Cà Phê',       N'Suất ăn',   105000, N'Hotmeal Combo kèm đồ uống pha chế', 3, 1),
('ST01',  N'Chọn chỗ ngồi Tiêu chuẩn',             N'Chọn ghế',   30000, N'Chọn trước vị trí ghế tiêu chuẩn yêu thích', 1, 1),
('ST02',  N'Ghế cao cấp / Để chân rộng',           N'Chọn ghế',   90000, N'Hàng đầu khoang hoặc hàng cửa thoát hiểm rộng chân', 1, 1),
('LG01',  N'Vé vào Phòng chờ Thương gia Lotus',    N'Phòng chờ', 380000, N'Nghỉ ngơi buffet & wifi tốc độ cao (miễn phí cho vé BUS)', 2, 1),
('PR01',  N'Dịch vụ Ưu tiên Check-in & Lên tàu',   N'Ưu tiên',   120000, N'Làm thủ tục tại quầy SkyPriority riêng biệt', 2, 1),
('BH01',  N'Bảo hiểm chuyến bay (mô phỏng)',       N'Bảo hiểm',   65000, N'Dịch vụ mẫu phục vụ đồ án.', 3, 1);
GO

-- 8. Vai trò (6 phân hệ) & Nhân viên (14 NV đủ 6 vai trò, có Trưởng nhóm & Ca làm việc, mật khẩu PBKDF2-SHA256)
INSERT INTO dbo.VaiTro (RoleID, TenRole, MoTa) VALUES
(1, N'Ban Giám Đốc',      N'Toàn quyền quản trị hệ thống, lịch bay, khuyến mãi, nhân sự'),
(2, N'Nhân Viên Thu Ngân', N'Quản lý hóa đơn, đối soát thanh toán VietQR & hoàn tiền'),
(3, N'Nhân Viên Bán Vé',   N'Hỗ trợ tra cứu, giữ chỗ, bán vé tại quầy'),
(4, N'Nhân Viên CSKH',     N'Xử lý check-in, đổi vé, hủy vé và khiếu nại'),
(5, N'Quản Lý Vận Hành',   N'Điều hành chuyến bay, xử lý hoãn/hủy chuyến, duyệt ngoại lệ hoàn/đổi vượt hạn mức, phân công công việc'),
(6, N'Nhân Viên Sân Bay',  N'Check-in tại quầy, in boarding pass, ghi nhận hành lý ký gửi, đóng/mở quầy và báo lên tàu');

DECLARE @SeedPwd varchar(255) = 'PBKDF2$100000$U2t5Vk5BaXJTZWVkU2FsdA==$BjWNFuGa3Nz4jy9WtKiIWKuIp8nqlHvOCWe4VVo9TqY=';

INSERT INTO dbo.NhanVien (MaNV, TenNV, SDT, Email, ChucVu, Luong, TaiKhoan, MatKhau, RoleID, LaTruongNhom, CaLamViec, TrangThai) VALUES
('NV001', N'Nguyễn Văn Quản Trị', '0901000001', 'admin@airline.vn',     N'Trưởng phòng CNTT',         25000000, 'admin',     @SeedPwd, 1, 1, N'Ca hành chính', 1),
('NV002', N'Lê Thị Thu Ngân',     '0901000002', 'thungan@airline.vn',   N'Kế toán trưởng',            18000000, 'thungan',   @SeedPwd, 2, 1, N'Ca sáng',       1),
('NV003', N'Trần Văn Bán Vé',     '0901000003', 'banve@airline.vn',     N'Tổ trưởng bán vé',          14000000, 'banve',     @SeedPwd, 3, 1, N'Ca sáng',       1),
('NV004', N'Phạm Thị CSKH',       '0901000004', 'cskh@airline.vn',      N'Chuyên viên CSKH',          12000000, 'cskh',      @SeedPwd, 4, 1, N'Ca sáng',       1),
('NV005', N'Hoàng Đức Minh',      '0901000005', 'minh.hd@airline.vn',   N'Nhân viên bán vé',          10000000, 'banve02',   @SeedPwd, 3, 0, N'Ca chiều',      1),
('NV006', N'Đỗ Mai Phương',       '0901000006', 'phuong.dm@airline.vn', N'Nhân viên thu ngân',        11000000, 'thungan02', @SeedPwd, 2, 0, N'Ca chiều',      1),
('NV007', N'Vũ Quốc Tuấn',        '0901000007', 'tuan.vq@airline.vn',   N'Nhân viên CSKH',            10500000, 'cskh02',    @SeedPwd, 4, 0, N'Ca chiều',      1),
('NV008', N'Bùi Thanh Trúc',      '0901000008', 'truc.bt@airline.vn',   N'Nhân viên bán vé',          10000000, 'banve03',   @SeedPwd, 3, 0, N'Ca chiều',      1),
('NV009', N'Đinh Hữu Tài',        '0901000009', 'tai.dh@airline.vn',    N'Quản trị CSDL',             22000000, 'dba',       @SeedPwd, 1, 0, N'Ca hành chính', 1),
('NV010', N'Ngô Bảo Châu',        '0901000010', 'chau.nb@airline.vn',   N'Nhân viên CSKH',            10500000, 'cskh03',    @SeedPwd, 4, 0, N'Ca chiều',      1),
('NV011', N'Nguyễn Hữu Vận Hành', '0901000011', 'vanhanh@airline.vn',   N'Trưởng phòng Điều hành Bay',21000000, 'vanhanh',   @SeedPwd, 5, 1, N'Ca hành chính', 1),
('NV012', N'Trần Quốc Điều Độ',   '0901000012', 'vanhanh02@airline.vn', N'Chuyên viên Điều hành Bay', 17000000, 'vanhanh02', @SeedPwd, 5, 0, N'Ca chiều',      1),
('NV013', N'Lê Thị Sân Bay',      '0901000013', 'sanbay@airline.vn',    N'Trưởng ca Thủ tục Sân bay', 14500000, 'sanbay',    @SeedPwd, 6, 1, N'Ca sáng',       1),
('NV014', N'Phạm Minh Cổng Bay',  '0901000014', 'sanbay02@airline.vn',  N'Nhân viên Thủ tục Sân bay', 11500000, 'sanbay02',  @SeedPwd, 6, 0, N'Ca chiều',      1);

-- 9. Khách hàng (55 hồ sơ: Việt Nam, Quốc tế có Hộ chiếu, Doanh nghiệp & đủ hạng thành viên SkyMiles)
INSERT INTO dbo.KhachHang (MaKH, TenKH, GioiTinh, NgaySinh, SDT, Email, MatKhau, DiaChi, LoaiKhachHang, CCCD, HoChieu, HanHoChieu, QuocTich, CoQuanCongTac, SoTK_DoanhNghiep, HangThanhVien, TongDiem, TrangThaiKhoa) VALUES
('KH00001', N'Lê Duyên An',         N'Nam', '2004-05-15', '0911000001', 'duyenan@gmail.com',    @SeedPwd, N'123 Nguyễn Huệ, Q1, TP.HCM',       N'Việt Nam',     '079204000111', 'C9123456',  '2030-05-15', N'Việt Nam', NULL, NULL, N'Vàng',     9600, 0),
('KH00002', N'Lê Nguyễn Đăng Khoa', N'Nam', '2004-08-20', '0911000002', 'dangkhoa@gmail.com',   @SeedPwd, N'456 Lê Duẩn, Q3, TP.HCM',          N'Việt Nam',     '079204000222', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Bạc',      3500, 0),
('KH00003', N'Lâm Ngọc Như',        N'Nữ',  '2004-11-10', '0911000003', 'ngocnhu@gmail.com',    @SeedPwd, N'789 CMT8, Tân Bình, TP.HCM',       N'Việt Nam',     '079304000333', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Bạch kim',21500, 0),
('KH00004', N'Trần Hoàng Nam',      N'Nam', '1995-02-14', '0911000004', 'hoangnam@gmail.com',   @SeedPwd, N'12 Tràng Tiền, Hoàn Kiếm, HN',     N'Việt Nam',     '001095000444', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Thường',      0, 0),
('KH00005', N'Nguyễn Thúy Hằng',    N'Nữ',  '1998-07-22', '0911000005', 'thuyhang@gmail.com',   @SeedPwd, N'34 Bạch Đằng, Hải Châu, Đà Nẵng',  N'Việt Nam',     '048098000555', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Thường',      0, 0),
('KH00006', N'Phan Thanh Tùng',     N'Nam', '1992-10-05', '0911000006', 'thanhtung@gmail.com',  @SeedPwd, N'56 Hùng Vương, Ninh Kiều, Cần Thơ',N'Việt Nam',     '092092000666', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Thường',      0, 0),
('KH00007', N'Vũ Bích Phương',      N'Nữ',  '2000-12-18', '0911000007', 'bichphuong@gmail.com', @SeedPwd, N'88 Lạch Tray, Hải Phòng',          N'Việt Nam',     '031300000777', NULL,        NULL,         N'Việt Nam', NULL, NULL, N'Thường',      0, 0),
('KH00008', N'John Smith',          N'Nam', '1988-03-25', '0911000008', 'johnsmith@gmail.com',  @SeedPwd, N'Rex Hotel, Q1, TP.HCM',            N'Nước ngoài',   NULL,           'A99887766', '2029-10-01', N'Úc',       NULL, NULL, N'Thường',      0, 0),
('KH00009', N'Michael Brown',       N'Nam', '1985-09-12', '0911000009', 'mbrown@yahoo.com',     @SeedPwd, N'Metropole, Hà Nội',                N'Nước ngoài',   NULL,           'US5544332', '2028-12-15', N'Mỹ',       NULL, NULL, N'Thường',      0, 0),
('KH00010', N'Kenji Sato',          N'Nam', '1990-06-30', '0911000010', 'kenji.sato@sony.jp',   @SeedPwd, N'Daewoo Hotel, Hà Nội',             N'Nước ngoài',   NULL,           'JP8877112', '2029-06-30', N'Nhật Bản', NULL, NULL, N'Thường',      0, 0),
('KH00011', N'Emma Watson',         N'Nữ',  '1996-04-15', '0911000011', 'emma.w@oxford.uk',     @SeedPwd, N'Vinpearl Resort Phú Quốc',         N'Nước ngoài',   NULL,           'UK1122334', '2028-08-20', N'Anh',      NULL, NULL, N'Thường',      0, 0),
('KH00012', N'Phạm Nhật Vượng',     N'Nam', '1968-08-05', '0911000012', 'corp.vin@vingroup.net',@SeedPwd, N'Vinhomes Riverside, Hà Nội',       N'Doanh nghiệp', '001068000888', NULL,        NULL,         N'Việt Nam', N'Tập đoàn Vingroup', '0101245486', N'Thường', 0, 0),
('KH00013', N'Trương Gia Bình',     N'Nam', '1956-05-19', '0911000013', 'corp.fpt@fpt.com.vn',  @SeedPwd, N'FPT Tower, Cầu Giấy, Hà Nội',      N'Doanh nghiệp', '001056000999', NULL,        NULL,         N'Việt Nam', N'Tập đoàn FPT',      '0101248141', N'Thường', 0, 0),
('KH00014', N'Mai Kiều Liên',       N'Nữ',  '1953-09-01', '0911000014', 'corp.vnm@vinamilk.com',@SeedPwd, N'10 Tân Trào, Q7, TP.HCM',          N'Doanh nghiệp', '079053000112', NULL,        NULL,         N'Việt Nam', N'Vinamilk',          '0300588569', N'Thường', 0, 0),
('KH00015', N'Nguyễn Đăng Quang',   N'Nam', '1963-08-23', '0911000015', 'corp.msn@masan.vn',    @SeedPwd, N'Masan Tower, Q1, TP.HCM',          N'Doanh nghiệp', '079063000334', NULL,        NULL,         N'Việt Nam', N'Tập đoàn Masan',    '0303576603', N'Thường', 0, 0);

DECLARE @k int = 16;
WHILE @k <= 35
BEGIN
    DECLARE @makh varchar(10) = 'KH' + RIGHT('00000' + CAST(@k AS varchar), 5);
    INSERT INTO dbo.KhachHang (MaKH, TenKH, GioiTinh, NgaySinh, SDT, Email, MatKhau, DiaChi, LoaiKhachHang, CCCD, QuocTich, TrangThaiKhoa)
    VALUES (
        @makh,
        N'Hành Khách Mẫu ' + CAST(@k AS nvarchar),
        CASE WHEN @k % 2 = 0 THEN N'Nam' ELSE N'Nữ' END,
        DATEADD(YEAR, -(20 + (@k % 25)), '2026-01-01'),
        '0911000' + RIGHT('000' + CAST(@k AS varchar), 3),
        'khach' + CAST(@k AS varchar) + '@skyvn.vn',
        @SeedPwd,
        N'Quận ' + CAST((@k % 12) + 1 AS nvarchar) + N', TP. Hồ Chí Minh',
        N'Việt Nam',
        '07920000' + RIGHT('0000' + CAST(@k AS varchar), 4),
        N'Việt Nam',
        0
    );
    SET @k = @k + 1;
END

DECLARE @names TABLE (Idx int, HoTen nvarchar(60), GT nvarchar(10), Tinh nvarchar(60), Hang nvarchar(20), Diem int);
INSERT INTO @names VALUES
(36, N'Nguyễn Minh Khang',   N'Nam', N'TP. Hồ Chí Minh', N'Vàng',      9500),
(37, N'Trần Thảo Vy',        N'Nữ',  N'Hà Nội',          N'Bạc',       3200),
(38, N'Lê Gia Bảo',          N'Nam', N'Đà Nẵng',         N'Bạch kim', 24500),
(39, N'Phạm Ngọc Hân',       N'Nữ',  N'Cần Thơ',         N'Thường',     650),
(40, N'Hoàng Anh Tuấn',      N'Nam', N'Hải Phòng',       N'Vàng',     11200),
(41, N'Vũ Khánh Linh',       N'Nữ',  N'Nha Trang',       N'Bạc',       4100),
(42, N'Đặng Quốc Huy',       N'Nam', N'Đà Lạt',          N'Thường',     900),
(43, N'Bùi Phương Nhi',      N'Nữ',  N'Huế',             N'Bạc',       2800),
(44, N'Đỗ Thành Đạt',        N'Nam', N'Quy Nhơn',        N'Vàng',      8700),
(45, N'Ngô Bảo Trân',        N'Nữ',  N'Phú Quốc',        N'Thường',     400),
(46, N'Dương Nhật Minh',     N'Nam', N'Vinh',            N'Bạc',       5200),
(47, N'Lý Thanh Thảo',       N'Nữ',  N'TP. Hồ Chí Minh', N'Bạch kim', 22100),
(48, N'Trịnh Xuân Phúc',     N'Nam', N'Hà Nội',          N'Vàng',     13400),
(49, N'Mai Quỳnh Anh',       N'Nữ',  N'Đà Nẵng',         N'Thường',    1200),
(50, N'Huỳnh Tấn Phát',      N'Nam', N'Buôn Ma Thuột',   N'Bạc',       3600),
(51, N'Phan Mỹ Duyên',       N'Nữ',  N'Thanh Hóa',       N'Thường',     500),
(52, N'Tô Hoàng Long',       N'Nam', N'TP. Hồ Chí Minh', N'Vàng',      8900),
(53, N'Cao Ngọc Bích',       N'Nữ',  N'Hà Nội',          N'Bạc',       4800),
(54, N'Lương Đức Anh',       N'Nam', N'Đà Nẵng',         N'Thường',     750),
(55, N'Võ Thị Kim Ngân',     N'Nữ',  N'Cần Thơ',         N'Bạch kim', 26800);

INSERT INTO dbo.KhachHang (MaKH, TenKH, GioiTinh, NgaySinh, SDT, Email, MatKhau, DiaChi, LoaiKhachHang, CCCD, QuocTich, HangThanhVien, TongDiem, TrangThaiKhoa)
SELECT 'KH' + RIGHT('00000' + CAST(n.Idx AS varchar), 5),
       n.HoTen, n.GT, DATEADD(YEAR, -(22 + (n.Idx % 20)), '2026-01-01'),
       '0911000' + RIGHT('000' + CAST(n.Idx AS varchar), 3),
       'thanhvien' + CAST(n.Idx AS varchar) + '@skyvn.vn',
       @SeedPwd, N'Trung tâm ' + n.Tinh, N'Việt Nam',
       '07920100' + RIGHT('0000' + CAST(n.Idx AS varchar), 4),
       N'Việt Nam', n.Hang, n.Diem, 0
FROM @names n;

-- 10. Mã Khuyến Mãi (13 mã đầy đủ cấu hình nâng cao V3/V4)
INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, ApDungChoTuyen, ApDungChoHangGhe, DoiTuong, MoTa, DieuKienChiTiet, TrangThai) VALUES
('HE2026',      N'Ưu Đãi Du Lịch Khám Phá 2026',          'PHAN_TRAM',       10.00,      0,  500000, 1000000, '2026-01-01', '2027-06-30',  500, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('VIPBAY',      N'Đặc Quyền Hạng Thương Gia VIP',         'PHAN_TRAM',       15.00,      0, 1000000, 2000000, '2026-01-01', '2027-12-31',  200, 1, NULL,             'BUS', N'Tất cả',            N'Ưu đãi đặc quyền khoang Thương gia.', NULL, 1),
('NEWFLYER',    N'Chào Mừng Thành Viên Mới SkyVN',        'PHAN_TRAM',        5.00,      0,  200000,  500000, '2026-01-01', '2027-12-31', 1000, 1, NULL,             NULL,  N'Thành viên mới',    N'Dành riêng cho thành viên mới đăng ký SkyVN Air.', NULL, 1),
('TET2027',     N'Tết Sum Vầy 2027 - Đặt Vé Sớm',         'PHAN_TRAM',       12.00,      0,  800000, 2500000, '2026-10-01', '2027-03-31',  400, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('NOEL2026',    N'Giáng Sinh An Lành Tháng 12/2026',      'PHAN_TRAM',       10.00,      0,  450000, 1200000, '2026-11-15', '2026-12-31',  300, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('XUANSUMVAY',  N'Du Xuân Đinh Mùi 2027',                 'PHAN_TRAM',       15.00,      0,  900000, 2000000, '2026-11-01', '2027-02-28',  350, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('STUDENTFLY',  N'Tiếp Bước Sinh Viên Việt Nam',          'PHAN_TRAM',        8.00,      0,  300000,  800000, '2026-08-01', '2027-05-31',  500, 1, NULL,             NULL,  N'Sinh viên',         N'Ưu đãi tiếp sức mùa thi & du lịch sinh viên.', NULL, 1),
('BLACKFRIDAY', N'Siêu Sale Black Friday Hàng Không',     'PHAN_TRAM',       20.00,      0, 1500000, 2500000, '2026-11-01', '2026-12-05',  150, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('AUTUMN2026',  N'Khám Phá Mùa Đông Tây Bắc',             'PHAN_TRAM',        7.00,      0,  400000, 1000000, '2026-09-01', '2027-01-31',  400, 1, NULL,             NULL,  N'Tất cả',            NULL, NULL, 1),
('CORPFIRST',   N'Chiết Khấu Khách Hàng Doanh Nghiệp',    'PHAN_TRAM',       18.00,      0, 2000000, 4000000, '2026-01-01', '2027-12-31',  200, 1, NULL,             NULL,  N'Doanh nghiệp',      N'Chiết khấu đặt vé công tác dành cho khách hàng doanh nghiệp.', NULL, 1),
('GIAM200K',    N'Giảm thẳng 200.000đ mọi chặng nội địa', 'SO_TIEN_CO_DINH',  0.00, 200000,  200000, 1200000, '2026-01-01', '2027-12-31',  500, 2, NULL,             NULL,  N'Tất cả',            N'Trừ trực tiếp 200.000đ cho đơn từ 1.200.000đ.', N'Áp dụng tất cả chặng bay nội địa, tối đa 2 lần/khách.', 1),
('FLASHSGN',    N'Flash Sale Đường bay Vàng SGN ↔ HAN',   'FLASH_SALE',      25.00,      0,  600000, 1000000, '2026-01-01', '2027-12-31',  100, 1, 'SGN-HAN,HAN-SGN',NULL,  N'Tất cả',            N'Siêu giảm giá 25% tối đa 600k riêng tuyến TP.HCM ↔ Hà Nội.', N'Chỉ áp dụng cho tuyến SGN-HAN và HAN-SGN, số lượng có hạn 100 lượt.', 1),
('GOLDVIP',     N'Đặc quyền Hội viên Vàng & Bạch Kim',    'PHAN_TRAM',       15.00,      0, 1200000, 1500000, '2026-01-01', '2027-12-31',  300, 5, NULL,             NULL,  N'Hạng Vàng trở lên', N'Giảm 15% cho hội viên SkyMiles hạng Vàng và Bạch kim.', N'Yêu cầu hạng thành viên Vàng hoặc Bạch kim.', 1);
GO

-- 11. Nạp 105 Đơn Đặt Vé Mẫu đa trạng thái (gồm Một chiều, Khứ hồi 1 PNR, Nối chuyến, Hóa đơn trong 72h & quá 72h)
DECLARE @b int = 1;
WHILE @b <= 105
BEGIN
    DECLARE @pnr varchar(15) = 'PNR' + RIGHT('00000' + CAST(@b AS varchar), 5);
    DECLARE @kh varchar(10) = 'KH' + RIGHT('00000' + CAST(((@b - 1) % 35) + 1 AS varchar), 5);
    DECLARE @cbOut varchar(20) = CASE
        WHEN @b = 1 THEN 'VN120'
        WHEN @b = 2 THEN 'VJ201'
        WHEN @b = 3 THEN '0V101'
        WHEN @b = 4 THEN 'VN120'
        WHEN @b = 5 THEN 'VJ452'
        ELSE (
            SELECT TOP 1 cb.MaChuyenBay
            FROM ChuyenBay cb
            JOIN TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
            JOIN SanBay sb1 ON tb.MaSanBayDi = sb1.MaSanBay
            JOIN SanBay sb2 ON tb.MaSanBayDen = sb2.MaSanBay
            WHERE cb.TrangThai = N'Đang mở bán'
              AND cb.SoGheTrong > 12
              AND cb.NgayGioBay > DATEADD(DAY, 3, GETDATE())
              AND sb1.QuocGia = N'Việt Nam' AND sb2.QuocGia = N'Việt Nam'
            ORDER BY NEWID()
        )
    END;
    DECLARE @mbOut varchar(15), @giaOut money;
    SELECT @mbOut = MaMayBay, @giaOut = GiaVeCoBan FROM ChuyenBay WHERE MaChuyenBay = @cbOut;

    -- Tìm 1 ghế còn trống thực sự cho chuyến bay này
    DECLARE @gheOut int = (
        SELECT TOP 1 g.MaGhe FROM GheNgoi g
        WHERE g.MaMayBay = @mbOut AND g.MaHangGhe = 'ECO' AND g.TrangThai = 1
          AND NOT EXISTS (SELECT 1 FROM VeMayBay v WHERE v.MaChuyenBay = @cbOut AND v.MaGhe = g.MaGhe AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in'))
        ORDER BY g.MaGhe
    );

    IF @gheOut IS NOT NULL
    BEGIN
        DECLARE @tenHK nvarchar(60);
        SELECT @tenHK = TenKH + CASE WHEN @b > 35 THEN N' #' + CAST(@b AS nvarchar) ELSE N'' END FROM KhachHang WHERE MaKH = @kh;
        DECLARE @docHK varchar(30) = '079206' + RIGHT('000000' + CAST(@b AS varchar), 6);

        DECLARE @ds ChiTietDatVe_Type;
        DELETE FROM @ds;

        DECLARE @loaiHT varchar(20) = CASE WHEN @b % 5 = 0 THEN 'KHU_HOI' ELSE 'MOT_CHIEU' END;
        DECLARE @thueOut money = 220000;
        INSERT INTO @ds VALUES ('DI', 1, @cbOut, @gheOut, 'ECO', @tenHK, '1998-01-01', @docHK, N'CCCD', @docHK, NULL, N'Việt Nam', N'Người lớn', NULL, @giaOut, @thueOut, @giaOut + @thueOut);

        -- Khứ hồi 1 PNR cho mỗi đơn chia hết cho 5
        IF @loaiHT = 'KHU_HOI'
        BEGIN
            DECLARE @outArr datetime = (SELECT NgayGioDenDK FROM ChuyenBay WHERE MaChuyenBay = @cbOut);
            DECLARE @cbRet varchar(20) = (
                SELECT TOP 1 cb.MaChuyenBay
                FROM ChuyenBay cb
                JOIN TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                WHERE cb.TrangThai = N'Đang mở bán' AND cb.SoGheTrong > 12
                  AND cb.NgayGioBay >= DATEADD(HOUR, 6, @outArr)
                  AND tb.MaTuyenBay = 'HAN-SGN'
                ORDER BY cb.NgayGioBay ASC
            );
            DECLARE @mbRet varchar(15), @giaRet money;
            SELECT @mbRet = MaMayBay, @giaRet = GiaVeCoBan FROM ChuyenBay WHERE MaChuyenBay = @cbRet;
            DECLARE @gheRet int = (
                SELECT TOP 1 g.MaGhe FROM GheNgoi g
                WHERE g.MaMayBay = @mbRet AND g.MaHangGhe = 'ECO' AND g.TrangThai = 1
                  AND NOT EXISTS (SELECT 1 FROM VeMayBay v WHERE v.MaChuyenBay = @cbRet AND v.MaGhe = g.MaGhe AND v.TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in'))
                ORDER BY g.MaGhe
            );
            IF @gheRet IS NOT NULL
                INSERT INTO @ds VALUES ('VE', 1, @cbRet, @gheRet, 'ECO', @tenHK, '1998-01-01', @docHK, N'CCCD', @docHK, NULL, N'Việt Nam', N'Người lớn', NULL, @giaRet, 220000, @giaRet + 220000);
            ELSE
                SET @loaiHT = 'MOT_CHIEU';
        END

        BEGIN TRY
            DECLARE @tongSeed money = (SELECT ISNULL(SUM(GiaVe), 0) FROM @ds);
            DECLARE @kmUse varchar(20) = CASE
                WHEN @b % 3 = 0 AND @tongSeed >= 1000000
                     AND EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM = 'HE2026' AND TrangThai = 1 AND SoLuong > 0 AND CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc)
                THEN 'HE2026'
                ELSE NULL
            END;
            EXEC sp_DatVeMayBay_Batch
                @MaDatCho = @pnr,
                @MaKH = @kh,
                @LoaiHanhTrinh = @loaiHT,
                @MaKM = @kmUse,
                @NguoiLienHe = @tenHK,
                @SDTLienHe = '0911000001',
                @EmailLienHe = 'booking@skyvn.vn',
                @GhiChu = N'Dữ liệu đơn đặt mẫu',
                @DSVe = @ds;

            -- Phân bổ trạng thái thực tế:
            -- PNR00001..00080: Đã thanh toán (một số quá hạn 72h VAT, số còn lại trong 72h VAT)
            -- PNR00081..00090: Đã thanh toán + Đã Check-in / Hoặc PNR00004 Chờ thanh toán
            -- PNR00091..00100: Hết hạn giữ chỗ / Đã hủy
            IF @b = 4 OR (@b BETWEEN 86 AND 92)
            BEGIN
                -- Để PNR00004 giữ trạng thái Chờ thanh toán với thời hạn 15 phút để test
                UPDATE PhieuDatCho SET HanThanhToan = DATEADD(MINUTE, 15, GETDATE()) WHERE MaDatCho = @pnr;
            END
            ELSE IF @b BETWEEN 93 AND 105
            BEGIN
                UPDATE PhieuDatCho SET TrangThai = N'Hết hạn giữ chỗ', HanThanhToan = DATEADD(MINUTE, -30, GETDATE()) WHERE MaDatCho = @pnr;
                UPDATE VeMayBay SET TrangThai = N'Đã hủy' WHERE MaDatCho = @pnr;
            END
            ELSE
            BEGIN
                DECLARE @hd varchar(15) = 'HD' + RIGHT('00000' + CAST(@b AS varchar), 5);
                DECLARE @pt nvarchar(50) = CASE (@b % 5)
                    WHEN 0 THEN N'VietQR'
                    WHEN 1 THEN N'Ví MoMo'
                    WHEN 2 THEN N'Ví ZaloPay'
                    WHEN 3 THEN N'Thẻ ATM nội địa'
                    ELSE N'VISA/MasterCard'
                END;
                EXEC sp_ThanhToanDonVe @MaHD = @hd, @MaDatCho = @pnr, @MaNV = NULL, @PhuongThuc = @pt, @MaGiaoDich = 'SEED_TXN_';

                -- PNR chia hết cho 10 mô phỏng hóa đơn đã thanh toán quá 72 giờ (96h trước) để test chặn xuất VAT
                IF @b % 10 = 0 AND @b <> 10
                    UPDATE HoaDon SET NgayThanhToan = DATEADD(HOUR, -96, GETDATE()), NgayLap = DATEADD(HOUR, -96, GETDATE()) WHERE MaDatCho = @pnr;

                -- Một số vé đã check-in sẵn
                IF @b IN (1, 2, 12, 15, 22)
                    UPDATE VeMayBay SET TrangThai = N'Đã Check-in' WHERE MaDatCho = @pnr;
            END
        END TRY
        BEGIN CATCH
            PRINT N'Seed loop skip @b=' + CAST(@b AS varchar) + N': ' + ERROR_MESSAGE();
        END CATCH
    END
    SET @b = @b + 1;
END
GO

-- Đánh giá mẫu
INSERT INTO DanhGiaChuyenBay (MaKH, MaChuyenBay, SoSao, NoiDung) VALUES
('KH00001', 'VN120', 5, N'Chuyến bay đúng giờ, tiếp viên chuyên nghiệp.'),
('KH00003', 'VJ201', 4, N'Giá vé hợp lý, check-in online rất nhanh.'),
('KH00008', '0V101', 5, N'Chuyến bay ra Côn Đảo cảnh đẹp tuyệt vời.');
GO

-- 3. NẠP ĐIỂM THƯỞNG SKYMILES & HÀNH KHÁCH LƯU SẴN MẪU
IF NOT EXISTS (SELECT 1 FROM dbo.DiemThuong)
BEGIN
    INSERT INTO dbo.DiemThuong (MaKH, MaDatCho, Diem, Loai, LyDo, NgayTao, HanDung) VALUES
    ('KH00001', 'PNR00001', 4500, N'Tích', N'Tích điểm chặng bay SGN-HAN (VN120)', DATEADD(DAY, -40, GETDATE()), DATEADD(MONTH, 11, CAST(GETDATE() AS date))),
    ('KH00001', 'PNR00036', 5100, N'Tích', N'Tích điểm chuyến bay khứ hồi nội địa', DATEADD(DAY, -15, GETDATE()), DATEADD(MONTH, 12, CAST(GETDATE() AS date))),
    ('KH00002', 'PNR00002', 3500, N'Tích', N'Tích điểm chặng SGN-DAD (VJ201)', DATEADD(DAY, -20, GETDATE()), DATEADD(MONTH, 12, CAST(GETDATE() AS date))),
    ('KH00003', 'PNR00003', 12000, N'Tích', N'Tích điểm Thương gia SGN-VCS & SGN-HAN', DATEADD(DAY, -10, GETDATE()), DATEADD(MONTH, 12, CAST(GETDATE() AS date))),
    ('KH00003', NULL,       9500, N'Tích', N'Thưởng duy trì hội viên Bạch Kim 2026', DATEADD(DAY, -5, GETDATE()), DATEADD(MONTH, 12, CAST(GETDATE() AS date)));
END

IF NOT EXISTS (SELECT 1 FROM dbo.HanhKhachLuuSan)
BEGIN
    INSERT INTO dbo.HanhKhachLuuSan (MaKH, GioiTinh, TenHanhKhach, LoaiHanhKhach, NgaySinh, LoaiGiayTo, SoGiayTo, QuocTich) VALUES
    ('KH00001', N'Nam', N'LE DUYEN AN',     N'Người lớn', '2004-05-15', N'CCCD', '079204000111', N'Việt Nam'),
    ('KH00001', N'Nữ',  N'LE THI MINH THU', N'Người lớn', '2006-03-20', N'CCCD', '079306000999', N'Việt Nam'),
    ('KH00003', N'Nữ',  N'LAM NGOC NHU',    N'Người lớn', '2004-11-10', N'CCCD', '079304000333', N'Việt Nam');
END
GO

-- 4. NẠP >= 30 YÊU CẦU HỦY/ĐỔI VÉ ĐỦ CÁC TRẠNG THÁI + HOÀN TIỀN + PHÂN CÔNG + TIMELINE
IF (SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe) < 30
BEGIN
    DECLARE @ycCount int = (SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe);
    DECLARE @veCursor varchar(25), @giaVe money, @pnrV varchar(15), @khV varchar(10);
    DECLARE @idx int = 1;

    DECLARE cur_Ve CURSOR LOCAL FAST_FORWARD FOR
        SELECT TOP 32 v.MaVe, v.GiaVe, v.MaDatCho, pdc.MaKH
        FROM dbo.VeMayBay v
        JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
        WHERE v.TrangThai IN (N'Đã xuất vé', N'Đã hủy')
          AND NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe yc WHERE yc.MaVe = v.MaVe)
        ORDER BY v.MaVe DESC;

    OPEN cur_Ve;
    FETCH NEXT FROM cur_Ve INTO @veCursor, @giaVe, @pnrV, @khV;
    WHILE @@FETCH_STATUS = 0 AND (@ycCount + @idx) <= 32
    BEGIN
        DECLARE @st nvarchar(30) = CASE (@idx % 7)
            WHEN 1 THEN N'Chờ tiếp nhận'
            WHEN 2 THEN N'Đã tiếp nhận'
            WHEN 3 THEN N'Đang thẩm định'
            WHEN 4 THEN N'Chờ duyệt'
            WHEN 5 THEN N'Chờ chi hoàn'
            WHEN 6 THEN N'Đã hoàn tất'
            ELSE N'Bị từ chối'
        END;
        DECLARE @loai nvarchar(20) = CASE WHEN @idx % 4 = 0 THEN N'Đổi vé' ELSE N'Hủy vé' END;
        DECLARE @nvXL varchar(10) = CASE (@idx % 3) WHEN 0 THEN 'NV004' WHEN 1 THEN 'NV007' ELSE 'NV010' END;
        DECLARE @hoan money = CASE WHEN @loai = N'Hủy vé' THEN ROUND(@giaVe * 0.80, -3) ELSE 0 END;
        DECLARE @phat money = CASE WHEN @loai = N'Hủy vé' THEN @giaVe - @hoan ELSE (SELECT CONVERT(money, GiaTri) FROM dbo.CauHinhHeThong WHERE MaCauHinh = 'PHI_DOI_VE') END;

        INSERT INTO dbo.YeuCauHuyDoiVe
        (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, TaiKhoanNhanHoan, PhanTramHoan, SoTienGoc, PhiPhat, SoTienHoan, TrangThai, MaNVTiepNhan, NgayTiepNhan, MaNVXuLy, MaNVDuyet, NgayDuyet, NgayXuLy, DanhGiaSao, GhiChu)
        VALUES
        (@veCursor, @loai, DATEADD(HOUR, -(@idx * 3), GETDATE()),
         N'Thay đổi kế hoạch công tác đột xuất (Mẫu #' + CAST(@idx AS nvarchar) + N')',
         N'MB Bank 0911000' + RIGHT('000' + CAST(@idx AS varchar), 3) + N' - ' + @khV,
         CASE WHEN @loai = N'Hủy vé' THEN 80 ELSE 0 END, @giaVe, @phat, @hoan, @st,
         CASE WHEN @st <> N'Chờ tiếp nhận' THEN @nvXL ELSE NULL END,
         CASE WHEN @st <> N'Chờ tiếp nhận' THEN DATEADD(HOUR, -(@idx * 2), GETDATE()) ELSE NULL END,
         @nvXL,
         CASE WHEN @st IN (N'Chờ chi hoàn', N'Đã hoàn tất', N'Bị từ chối') THEN 'NV004' ELSE NULL END,
         CASE WHEN @st IN (N'Chờ chi hoàn', N'Đã hoàn tất', N'Bị từ chối') THEN DATEADD(HOUR, -@idx, GETDATE()) ELSE NULL END,
         CASE WHEN @st IN (N'Đã hoàn tất', N'Bị từ chối') THEN DATEADD(MINUTE, -30, GETDATE()) ELSE NULL END,
         CASE WHEN @st = N'Đã hoàn tất' THEN 5 ELSE NULL END,
         N'Hồ sơ mẫu V3 kiểm thử quy trình 8 bước');

        DECLARE @newYC int = SCOPE_IDENTITY();

        INSERT INTO dbo.LichSuXuLyYeuCau (LoaiDoiTuong, MaDoiTuong, LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, TrangThaiMoi, GhiChu, CongKhaiChoKhach)
        VALUES ('HUY_DOI_VE', CAST(@newYC AS varchar), 'KH', @khV, N'Khách hàng ' + @khV, N'Gửi yêu cầu ' + @loai, N'Chờ tiếp nhận', N'Hồ sơ khởi tạo mẫu', 1);

        -- Tạo phân công (cố tình tạo 2 bản ghi quá hạn SLA để kiểm chứng cảnh báo đỏ)
        DECLARE @han datetime = CASE WHEN @idx <= 2 AND @st IN (N'Chờ tiếp nhận', N'Đã tiếp nhận') THEN DATEADD(HOUR, -2, GETDATE()) ELSE DATEADD(HOUR, 18, GETDATE()) END;
        DECLARE @pcSt nvarchar(30) = CASE WHEN @st IN (N'Đã hoàn tất', N'Bị từ chối') THEN N'Hoàn tất' WHEN @han < GETDATE() THEN N'Quá hạn' ELSE N'Đã giao' END;

        INSERT INTO dbo.PhanCongXuLy (LoaiDoiTuong, MaDoiTuong, MaNVPhanCong, MaNVDuocGiao, NgayGiao, HanXuLy, TrangThai, GhiChu)
        VALUES ('HUY_DOI_VE', CAST(@newYC AS varchar), 'NV004', @nvXL, DATEADD(HOUR, -(@idx * 3), GETDATE()), @han, @pcSt, N'Phân công CSKH theo tải V3');

        -- Tạo lệnh hoàn tiền cho trạng thái Chờ chi hoàn / Đã hoàn tất
        IF @loai = N'Hủy vé' AND @st IN (N'Chờ chi hoàn', N'Đã hoàn tất')
        BEGIN
            INSERT INTO dbo.HoanTien (MaYeuCau, MaDatCho, MaVe, SoTienHoan, PhuongThucHoan, TaiKhoanNhan, TrangThai, MaNVChi, MaGiaoDichChi, NgayChi)
            VALUES (@newYC, @pnrV, @veCursor, @hoan, N'Chuyển khoản ngân hàng', N'MB Bank 0911000' + RIGHT('000' + CAST(@idx AS varchar), 3),
                    CASE WHEN @st = N'Đã hoàn tất' THEN N'Đã chi' ELSE N'Chờ chi' END,
                    CASE WHEN @st = N'Đã hoàn tất' THEN 'NV002' ELSE NULL END,
                    CASE WHEN @st = N'Đã hoàn tất' THEN 'REF_MB_' + CAST(@newYC AS varchar) ELSE NULL END,
                    CASE WHEN @st = N'Đã hoàn tất' THEN GETDATE() ELSE NULL END);
        END

        SET @idx = @idx + 1;
        FETCH NEXT FROM cur_Ve INTO @veCursor, @giaVe, @pnrV, @khV;
    END
    CLOSE cur_Ve;
    DEALLOCATE cur_Ve;
END
GO

-- 5. NẠP >= 10 SỰ CỐ CHUYẾN BAY MẪU (HOÃN / ĐỔI GIỜ / HỦY)
IF (SELECT COUNT(*) FROM dbo.SuCoChuyenBay) < 10
BEGIN
    DECLARE @scIdx int = 1, @scCB varchar(20), @scTime datetime;
    DECLARE cur_SC CURSOR LOCAL FAST_FORWARD FOR
        SELECT TOP 10 MaChuyenBay, NgayGioBay
        FROM dbo.ChuyenBay
        WHERE NgayGioBay > DATEADD(DAY, 10, GETDATE())
          AND MaChuyenBay NOT IN (SELECT MaChuyenBay FROM dbo.SuCoChuyenBay)
        ORDER BY NgayGioBay DESC;
    OPEN cur_SC;
    FETCH NEXT FROM cur_SC INTO @scCB, @scTime;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        DECLARE @loaiSC nvarchar(30) = CASE (@scIdx % 3) WHEN 0 THEN N'Đã hủy' WHEN 1 THEN N'Hoãn chuyến' ELSE N'Đổi giờ' END;
        DECLARE @newTime datetime = CASE WHEN @loaiSC = N'Đã hủy' THEN NULL ELSE DATEADD(MINUTE, 90, @scTime) END;
        INSERT INTO dbo.SuCoChuyenBay (MaChuyenBay, LoaiSuCo, GioBayCu, GioBayMoi, SoPhutTre, LyDo, MaNVTao, TrangThai)
        VALUES (@scCB, @loaiSC, @scTime, @newTime, CASE WHEN @loaiSC = N'Đã hủy' THEN 0 ELSE 90 END,
                CASE (@scIdx % 3) WHEN 0 THEN N'Điều chỉnh kế hoạch khai thác mùa thấp điểm' WHEN 1 THEN N'Ảnh hưởng thời tiết xấu tại sân bay đi' ELSE N'Bảo dưỡng kỹ thuật định kỳ tàu bay' END,
                'NV011', N'Đã thông báo');
        SET @scIdx = @scIdx + 1;
        FETCH NEXT FROM cur_SC INTO @scCB, @scTime;
    END
    CLOSE cur_SC;
    DEALLOCATE cur_SC;
END
GO

-- 6. NẠP PHÒNG CHAT MẪU CHO 8 KHÁCH HÀNG (MỖI KHÁCH ĐÚNG 1 PHÒNG UNIQUE)
DECLARE @chatKHs TABLE (MaKH varchar(10), ChuDe nvarchar(80), NV varchar(10), TT nvarchar(30), Q nvarchar(300), A nvarchar(300), Sao int);
INSERT INTO @chatKHs VALUES
('KH00001', N'Hủy / Đổi vé', 'NV004', N'Đang xử lý', N'Chào shop, mình muốn hỏi thủ tục đổi giờ bay PNR00001 ạ?', N'Chào anh Lê Duyên An! Em là Phạm Thị CSKH, em đã kiểm tra PNR00001 và gửi hướng dẫn đổi chuyến miễn phí cho hạng Vàng ngay ạ.', NULL),
('KH00002', N'Thanh toán',   'NV007', N'Đã giải quyết', N'Mình vừa chuyển khoản VietQR xong, khi nào nhận được vé điện tử?', N'Chào anh Đăng Khoa, Thu ngân đã xác nhận giao dịch và xuất E-Ticket cho anh rồi ạ. Anh kiểm tra ở mục Chuyến bay của tôi nhé!', 5),
('KH00003', N'Hành lý',      'NV010', N'Chờ khách', N'Chuyến ra Côn Đảo hạng Thương gia được mang tối đa bao nhiêu kg ký gửi?', N'Chào chị Ngọc Như, gói Thương gia miễn phí 32kg ký gửi và 12kg xách tay ạ. Chị cần mua thêm hành lý đặc biệt không ạ?', NULL),
('KH00004', N'Đặt vé',       'NV004', N'Đã giải quyết', N'Cho mình hỏi em bé 1 tuổi đi cùng bố mẹ có cần mua ghế riêng không?', N'Em bé dưới 2 tuổi ngồi cùng lòng người lớn, giá vé 10% giá cơ bản và miễn thuế phí sân bay ạ.', 5),
('KH00005', N'Hủy / Đổi vé', 'NV007', N'Mới', N'Mình nhập sai 1 chữ cái trong tên đệm trên vé, có sửa được không?', N'Dạ hoàn toàn được ạ! Quy định cho phép sửa lỗi chính tả tối đa 3 ký tự trước khi Check-in. Chị gửi yêu cầu ở mục Tra cứu PNR nhé.', NULL),
('KH00006', N'Thanh toán',   'NV010', N'Đã giải quyết', N'Mình cần xuất hóa đơn VAT cho công ty trong hôm nay.', N'Dạ anh cung cấp Tên công ty + Mã số thuế trong vòng 72 giờ kể từ lúc thanh toán, Thu ngân sẽ cấp số hóa đơn VAT ngay ạ.', 4),
('KH00007', N'Khác',         'NV004', N'Đang xử lý', N'Làm sao đổi điểm SkyMiles sang mã giảm giá vậy ạ?', N'Chào chị Bích Phương, chị vào mục Ưu đãi → chọn số điểm muốn đổi (từ 500 điểm = 50.000đ) để nhận voucher ngay ạ.', NULL),
('KH00008', N'Đặt vé',       'NV007', N'Đã giải quyết', N'Can I use my passport for domestic flights in Vietnam?', N'Yes Mr. John Smith! A valid passport is accepted for all domestic and international SkyVN Air flights.', 5);

DECLARE @cKH varchar(10), @cCD nvarchar(80), @cNV varchar(10), @cTT nvarchar(30), @cQ nvarchar(300), @cA nvarchar(300), @cSao int;
DECLARE cur_Chat CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM @chatKHs;
OPEN cur_Chat;
FETCH NEXT FROM cur_Chat INTO @cKH, @cCD, @cNV, @cTT, @cQ, @cA, @cSao;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.PhongChat WHERE MaKH = @cKH)
    BEGIN
        INSERT INTO dbo.PhongChat (MaKH, TrangThai, MaNVPhuTrach, ChuDe, NgayTao, TinNhanCuoiLuc, TinNhanCuoiNoiDung, DanhGiaSao, PhanHoiDauTienLuc)
        VALUES (@cKH, @cTT, @cNV, @cCD, DATEADD(HOUR, -6, GETDATE()), DATEADD(HOUR, -2, GETDATE()), @cA, @cSao, DATEADD(HOUR, -5, GETDATE()));
        DECLARE @pId int = SCOPE_IDENTITY();
        DECLARE @tenKH nvarchar(60) = (SELECT TenKH FROM dbo.KhachHang WHERE MaKH = @cKH);
        DECLARE @tenNV nvarchar(60) = (SELECT TenNV FROM dbo.NhanVien WHERE MaNV = @cNV);
        INSERT INTO dbo.TinNhanChat (MaPhong, NguoiGuiLoai, MaNguoiGui, TenNguoiGui, NoiDung, NgayGui, DaXem) VALUES
        (@pId, 'KH', @cKH, @tenKH, @cQ, DATEADD(HOUR, -6, GETDATE()), 1),
        (@pId, 'NV', @cNV, @tenNV, @cA, DATEADD(HOUR, -5, GETDATE()), 1);
    END
    FETCH NEXT FROM cur_Chat INTO @cKH, @cCD, @cNV, @cTT, @cQ, @cA, @cSao;
END
CLOSE cur_Chat;
DEALLOCATE cur_Chat;
GO

-- 7. NẠP THÔNG BÁO MẪU & NHẬT KÝ HỆ THỐNG MẪU
IF NOT EXISTS (SELECT 1 FROM dbo.ThongBao)
BEGIN
    INSERT INTO dbo.ThongBao (LoaiNguoiNhan, MaNguoiNhan, LoaiThongBao, TieuDe, NoiDung, DuongDan, MucDo, DaDoc) VALUES
    ('KH', 'KH00001', 'SKYMILES', N'Chúc mừng bạn đạt hạng Hội viên Vàng SkyMiles!', N'Tài khoản Lê Duyên An hiện có 9.600 điểm SkyMiles và được dùng mã ưu đãi GOLDVIP giảm 15%.', '/UuDai', N'Thông tin', 0),
    ('NV', 'NV004',   'PHAN_CONG_HUY_DOI_VE', N'Bạn có yêu cầu hủy/đổi vé mới cần thẩm định', N'Vui lòng kiểm tra hàng đợi Việc của tôi để xử lý đúng hạn SLA 24h.', '/Admin/ViecCuaToi', N'Cảnh báo', 0),
    ('NV', 'NV002',   'PHAN_CONG_HOAN_TIEN',  N'Có lệnh chi hoàn tiền chờ xử lý', N'Các yêu cầu hủy vé đã được CSKH duyệt đang chờ Thu ngân chuyển khoản chi hoàn.', '/Admin/ThuNgan', N'Cảnh báo', 0),
    ('NV', 'NV001',   'CANH_BAO_SLA',         N'Cảnh báo 2 công việc quá hạn SLA', N'Có 2 yêu cầu vượt quá thời gian xử lý cam kết. Vui lòng xem bảng Việc của nhóm để điều phối lại.', '/Admin/ViecCuaToi?tab=team', N'Khẩn', 0);
END

IF NOT EXISTS (SELECT 1 FROM dbo.NhatKyHeThong)
BEGIN
    INSERT INTO dbo.NhatKyHeThong (LoaiNguoiThucHien, MaNguoiThucHien, TenNguoiThucHien, HanhDong, BangTacDong, KhoaBanGhi, GiaTriMoi, DiaChiIP) VALUES
    ('HE_THONG', 'SEED_V4', N'Hệ thống khởi tạo hợp nhất V4_010', 'UNIFIED_V4_010_INIT', 'Database', 'QL_DatVeMayBay', N'{"version":"4.010","tables":46,"roles":6}', '127.0.0.1');
END
GO

-- ====================================================================================================
-- PHẦN 8: RBAC SQL LOGINS & USERS (BẢO MẬT MỨC CSDL)
-- ====================================================================================================
IF NOT EXISTS(SELECT name FROM sys.server_principals WHERE name='airline_admin')   CREATE LOGIN airline_admin   WITH PASSWORD='AdminPassword@2026', CHECK_POLICY=OFF;
IF NOT EXISTS(SELECT name FROM sys.server_principals WHERE name='airline_thungan') CREATE LOGIN airline_thungan WITH PASSWORD='ThuNganPass@2026',  CHECK_POLICY=OFF;
IF NOT EXISTS(SELECT name FROM sys.server_principals WHERE name='airline_banve')   CREATE LOGIN airline_banve   WITH PASSWORD='BanVePass@2026',    CHECK_POLICY=OFF;
IF NOT EXISTS(SELECT name FROM sys.server_principals WHERE name='airline_cskh')    CREATE LOGIN airline_cskh    WITH PASSWORD='CSKHPass@2026',     CHECK_POLICY=OFF;
GO

CREATE USER airline_admin   FOR LOGIN airline_admin;
CREATE USER airline_thungan FOR LOGIN airline_thungan;
CREATE USER airline_banve   FOR LOGIN airline_banve;
CREATE USER airline_cskh    FOR LOGIN airline_cskh;

CREATE ROLE db_admin_role;
CREATE ROLE db_thungan_role;
CREATE ROLE db_banve_role;
CREATE ROLE db_cskh_role;

GRANT CONTROL ON DATABASE::QL_DatVeMayBay TO db_admin_role;
GRANT SELECT, INSERT, UPDATE ON HoaDon TO db_thungan_role;
GRANT SELECT, UPDATE ON PhieuDatCho TO db_thungan_role;
GRANT SELECT ON VeMayBay TO db_thungan_role;
GRANT EXECUTE ON sp_ThanhToanDonVe TO db_thungan_role;
GRANT EXECUTE ON sp_XuatHoaDonTrong72Gio TO db_thungan_role;
GRANT SELECT ON ChuyenBay TO db_banve_role;
GRANT SELECT ON GheNgoi TO db_banve_role;
GRANT SELECT, INSERT, UPDATE ON PhieuDatCho TO db_banve_role;
GRANT SELECT, INSERT, UPDATE ON VeMayBay TO db_banve_role;
GRANT EXECUTE ON sp_TimChuyenQuaCanh TO db_banve_role;
GRANT EXECUTE ON sp_DatVeMayBay_Batch TO db_banve_role;
GRANT SELECT ON KhachHang TO db_cskh_role;
GRANT SELECT, UPDATE ON VeMayBay TO db_cskh_role;
GRANT SELECT, INSERT, UPDATE ON YeuCauHuyDoiVe TO db_cskh_role;

ALTER ROLE db_admin_role   ADD MEMBER airline_admin;
ALTER ROLE db_thungan_role ADD MEMBER airline_thungan;
ALTER ROLE db_banve_role   ADD MEMBER airline_banve;
ALTER ROLE db_cskh_role    ADD MEMBER airline_cskh;
GO

-- ====================================================================================================
-- PHẦN 9: KIỂM ĐẾM ĐỐI TƯỢNG & DỮ LIỆU ĐẦU RA (VERIFICATION V4_010)
-- ====================================================================================================
SELECT 'Tables'            AS LoaiDoiTuong, COUNT(*) AS SoLuong FROM sys.tables
UNION ALL SELECT 'TableTypes',              COUNT(*) FROM sys.table_types WHERE is_user_defined = 1
UNION ALL SELECT 'Views',                   COUNT(*) FROM sys.views
UNION ALL SELECT 'Functions',               COUNT(*) FROM sys.objects WHERE type IN ('FN', 'IF', 'TF')
UNION ALL SELECT 'Triggers',                COUNT(*) FROM sys.triggers WHERE parent_class = 1
UNION ALL SELECT 'StoredProcedures',        COUNT(*) FROM sys.procedures;

SELECT 'HangHangKhong'     AS TenBang, COUNT(*) AS SoBanGhi FROM dbo.HangHangKhong
UNION ALL SELECT 'SanBay',            COUNT(*) FROM dbo.SanBay
UNION ALL SELECT 'TuyenBay',          COUNT(*) FROM dbo.TuyenBay
UNION ALL SELECT 'MayBay',            COUNT(*) FROM dbo.MayBay
UNION ALL SELECT 'HangGhe',           COUNT(*) FROM dbo.HangGhe
UNION ALL SELECT 'GoiGia',            COUNT(*) FROM dbo.GoiGia
UNION ALL SELECT 'GheNgoi',           COUNT(*) FROM dbo.GheNgoi
UNION ALL SELECT 'ChuyenBay',         COUNT(*) FROM dbo.ChuyenBay
UNION ALL SELECT 'DichVuBoSung',      COUNT(*) FROM dbo.DichVuBoSung
UNION ALL SELECT 'VaiTro',            COUNT(*) FROM dbo.VaiTro
UNION ALL SELECT 'NhanVien',          COUNT(*) FROM dbo.NhanVien
UNION ALL SELECT 'KhachHang',         COUNT(*) FROM dbo.KhachHang
UNION ALL SELECT 'KhuyenMai',         COUNT(*) FROM dbo.KhuyenMai
UNION ALL SELECT 'CauHinhHeThong',    COUNT(*) FROM dbo.CauHinhHeThong
UNION ALL SELECT 'CauHinhThuePhi',    COUNT(*) FROM dbo.CauHinhThuePhi
UNION ALL SELECT 'PhieuDatCho',       COUNT(*) FROM dbo.PhieuDatCho
UNION ALL SELECT 'ChangBayDatCho',    COUNT(*) FROM dbo.ChangBayDatCho
UNION ALL SELECT 'VeMayBay',          COUNT(*) FROM dbo.VeMayBay
UNION ALL SELECT 'HoaDon',            COUNT(*) FROM dbo.HoaDon
UNION ALL SELECT 'YeuCauHuyDoiVe',    COUNT(*) FROM dbo.YeuCauHuyDoiVe
UNION ALL SELECT 'HoanTien',          COUNT(*) FROM dbo.HoanTien
UNION ALL SELECT 'SuCoChuyenBay',     COUNT(*) FROM dbo.SuCoChuyenBay
UNION ALL SELECT 'PhongChat',         COUNT(*) FROM dbo.PhongChat
UNION ALL SELECT 'TinNhanChat',       COUNT(*) FROM dbo.TinNhanChat
UNION ALL SELECT 'DanhGiaChuyenBay',  COUNT(*) FROM dbo.DanhGiaChuyenBay
UNION ALL SELECT 'ThongBao',          COUNT(*) FROM dbo.ThongBao
UNION ALL SELECT 'NhatKyHeThong',     COUNT(*) FROM dbo.NhatKyHeThong;

PRINT N'Khởi tạo CSDL hợp nhất QL_DatVeMayBay (V4_010) hoàn tất thành công!';
GO
