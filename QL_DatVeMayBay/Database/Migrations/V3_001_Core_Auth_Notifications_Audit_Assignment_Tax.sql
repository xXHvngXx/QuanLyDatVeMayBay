-- ====================================================================================================
-- MIGRATION V3_001: NỀN TẢNG, BẢO MẬT, THÔNG BÁO, EMAIL QUEUE, NHẬT KÝ, PHÂN CÔNG, SLA, THUẾ PHÍ
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi trên DB hiện có
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. MỞ RỘNG BẢNG VaiTro (THÊM VAI TRÒ 5: QUẢN LÝ VẬN HÀNH & 6: NHÂN VIÊN SÂN BAY)
IF NOT EXISTS (SELECT 1 FROM VaiTro WHERE RoleID = 5)
    INSERT INTO VaiTro (RoleID, TenRole, MoTa)
    VALUES (5, N'Quản Lý Vận Hành', N'Điều hành chuyến bay, xử lý hoãn/hủy chuyến, duyệt ngoại lệ hoàn/đổi vượt hạn mức, phân công công việc');

IF NOT EXISTS (SELECT 1 FROM VaiTro WHERE RoleID = 6)
    INSERT INTO VaiTro (RoleID, TenRole, MoTa)
    VALUES (6, N'Nhân Viên Sân Bay', N'Check-in tại quầy, in boarding pass, ghi nhận hành lý ký gửi, đóng/mở quầy và báo lên tàu');
GO

-- 2. MỞ RỘNG BẢNG NhanVien (TRƯỞNG NHÓM, KHÓA TÀI KHOẢN, CA LÀM VIỆC)
IF COL_LENGTH('NhanVien', 'LaTruongNhom') IS NULL
    ALTER TABLE NhanVien ADD LaTruongNhom bit NOT NULL CONSTRAINT DF_NhanVien_LaTruongNhom DEFAULT 0;
IF COL_LENGTH('NhanVien', 'SoLanSaiMatKhau') IS NULL
    ALTER TABLE NhanVien ADD SoLanSaiMatKhau int NOT NULL CONSTRAINT DF_NhanVien_SoLanSaiMatKhau DEFAULT 0;
IF COL_LENGTH('NhanVien', 'KhoaDenLuc') IS NULL
    ALTER TABLE NhanVien ADD KhoaDenLuc datetime NULL;
IF COL_LENGTH('NhanVien', 'LanDangNhapCuoi') IS NULL
    ALTER TABLE NhanVien ADD LanDangNhapCuoi datetime NULL;
IF COL_LENGTH('NhanVien', 'CaLamViec') IS NULL
    ALTER TABLE NhanVien ADD CaLamViec nvarchar(50) NULL;
GO

-- Cập nhật trưởng nhóm mặc định cho NV hiện có (Admin, Kế toán trưởng, Tổ trưởng bán vé, Chuyên viên CSKH chính)
UPDATE NhanVien SET LaTruongNhom = 1 WHERE MaNV IN ('NV001', 'NV002', 'NV003', 'NV004') AND LaTruongNhom = 0;
GO

-- 3. MỞ RỘNG BẢNG KhachHang (KHÓA ĐĂNG NHẬP, XÁC NHẬN EMAIL, HẠNG THÀNH VIÊN SKYMILE)
IF COL_LENGTH('KhachHang', 'SoLanSaiMatKhau') IS NULL
    ALTER TABLE KhachHang ADD SoLanSaiMatKhau int NOT NULL CONSTRAINT DF_KhachHang_SoLanSaiMatKhau DEFAULT 0;
IF COL_LENGTH('KhachHang', 'KhoaDenLuc') IS NULL
    ALTER TABLE KhachHang ADD KhoaDenLuc datetime NULL;
IF COL_LENGTH('KhachHang', 'LanDangNhapCuoi') IS NULL
    ALTER TABLE KhachHang ADD LanDangNhapCuoi datetime NULL;
IF COL_LENGTH('KhachHang', 'EmailDaXacNhan') IS NULL
    ALTER TABLE KhachHang ADD EmailDaXacNhan bit NOT NULL CONSTRAINT DF_KhachHang_EmailDaXacNhan DEFAULT 1;
IF COL_LENGTH('KhachHang', 'HangThanhVien') IS NULL
    ALTER TABLE KhachHang ADD HangThanhVien nvarchar(20) NOT NULL CONSTRAINT DF_KhachHang_HangThanhVien DEFAULT N'Thường';
IF COL_LENGTH('KhachHang', 'TongDiem') IS NULL
    ALTER TABLE KhachHang ADD TongDiem int NOT NULL CONSTRAINT DF_KhachHang_TongDiem DEFAULT 0;
IF COL_LENGTH('KhachHang', 'LyDoKhoa') IS NULL
    ALTER TABLE KhachHang ADD LyDoKhoa nvarchar(255) NULL;
GO

-- 4. BẢNG TokenBaoMat (QUÊN MẬT KHẨU 30 PHÚT & XÁC NHẬN EMAIL)
IF OBJECT_ID('dbo.TokenBaoMat', 'U') IS NULL
BEGIN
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
END
GO

-- 5. BẢNG CauHinhHeThong (THAM SỐ NGHIỆP VỤ & SLA)
IF OBJECT_ID('dbo.CauHinhHeThong', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CauHinhHeThong
    (
        MaCauHinh  varchar(50)   NOT NULL,
        GiaTri     nvarchar(200) NOT NULL,
        MoTa       nvarchar(300) NULL,
        NgayCapNhat datetime     NOT NULL DEFAULT GETDATE(),
        NguoiCapNhat varchar(10) NULL,
        CONSTRAINT PK_CauHinhHeThong PRIMARY KEY (MaCauHinh)
    );
END
GO

MERGE dbo.CauHinhHeThong AS t
USING (VALUES
    ('DongBanTruocPhut',    N'60',        N'Số phút đóng bán vé trước giờ khởi hành'),
    ('DongCheckInOnlinePhut',N'60',       N'Số phút đóng check-in online trước giờ khởi hành'),
    ('DongCheckInQuayPhut', N'40',        N'Số phút đóng quầy check-in sân bay nội địa trước giờ bay'),
    ('QuayDauTauPhut',      N'45',        N'Thời gian quay đầu tàu bay tối thiểu giữa 2 chuyến (phút)'),
    ('NguongDuyetHoanTien', N'5000000',   N'Ngưỡng số tiền hoàn (VNĐ) vượt mức yêu cầu Trưởng nhóm/Vận hành duyệt'),
    ('SlaTiepNhanPhut',     N'120',       N'SLA tiếp nhận yêu cầu mới (phút)'),
    ('SlaHuyDoiGio',        N'24',        N'SLA hoàn tất yêu cầu hủy/đổi vé (giờ)'),
    ('SlaDuyetCkGio',       N'4',         N'SLA duyệt minh chứng chuyển khoản (giờ)'),
    ('SlaSuaThongTinGio',   N'12',        N'SLA xử lý yêu cầu sửa thông tin vé (giờ)'),
    ('SlaChatPhut',         N'5',         N'SLA phản hồi tin nhắn chat đầu tiên (phút)'),
    ('GiaMinNoiDia',        N'390000',    N'Giá vé cơ bản tối thiểu tuyến nội địa (VNĐ)'),
    ('GiaMinQuocTe',        N'1200000',   N'Giá vé cơ bản tối thiểu tuyến quốc tế (VNĐ)'),
    ('GiaMaxCoBan',         N'25000000',  N'Giá vé cơ bản tối đa (VNĐ)'),
    ('PhiDoiEco',           N'350000',    N'Phí đổi vé cố định hạng Phổ thông (VNĐ)'),
    ('SoLanSaiToiDa',       N'5',         N'Số lần đăng nhập sai tối đa trước khi khóa tạm'),
    ('ThoiGianKhoaPhut',    N'15',        N'Thời gian khóa tạm tài khoản khi đăng nhập sai (phút)')
) AS s(MaCauHinh, GiaTri, MoTa)
ON t.MaCauHinh = s.MaCauHinh
WHEN NOT MATCHED THEN
    INSERT (MaCauHinh, GiaTri, MoTa) VALUES (s.MaCauHinh, s.GiaTri, s.MoTa);
GO

-- 6. BẢNG CauHinhThuePhi (THỐNG NHẤT THUẾ PHÍ TOÀN HỆ THỐNG)
IF OBJECT_ID('dbo.CauHinhThuePhi', 'U') IS NULL
BEGIN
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
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.CauHinhThuePhi WHERE Loai = 'NOI_DIA' AND DoiTuong = N'Người lớn' AND TrangThai = 1)
BEGIN
    INSERT INTO dbo.CauHinhThuePhi (Loai, DoiTuong, SoTien, TuNgay, DenNgay, TrangThai, GhiChu) VALUES
    ('NOI_DIA', N'Người lớn', 220000, '2026-01-01', NULL, 1, N'PSC 100k + Soi chiếu an ninh 20k + Quản trị/VAT 100k'),
    ('NOI_DIA', N'Trẻ em',    110000, '2026-01-01', NULL, 1, N'50% thuế phí sân bay người lớn nội địa'),
    ('NOI_DIA', N'Em bé',          0, '2026-01-01', NULL, 1, N'Miễn thuế phí sân bay cho em bé dưới 2 tuổi'),
    ('QUOC_TE', N'Người lớn', 550000, '2026-01-01', NULL, 1, N'Thuế phí cảng hàng không quốc tế & an ninh'),
    ('QUOC_TE', N'Trẻ em',    275000, '2026-01-01', NULL, 1, N'50% thuế phí người lớn tuyến quốc tế'),
    ('QUOC_TE', N'Em bé',          0, '2026-01-01', NULL, 1, N'Miễn thuế phí cho em bé dưới 2 tuổi');
END
GO

-- Cập nhật hàm fn_TinhChiTietGiaVe đọc trực tiếp từ bảng CauHinhThuePhi
CREATE OR ALTER FUNCTION dbo.fn_TinhChiTietGiaVe
(
    @GiaCoBan      money,
    @MaHangGhe     varchar(10),
    @LoaiHanhKhach nvarchar(20),
    @LaQuocTe      bit = 0
)
RETURNS @Result TABLE
(
    GiaSauHang   money,
    HeSoLoaiHK   decimal(4,2),
    TienVe       money,
    ThuePhi      money,
    TongCong     money
)
AS
BEGIN
    DECLARE @GiaSauHang money = dbo.fn_TinhGiaVeThucTe(@GiaCoBan, @MaHangGhe);
    DECLARE @HeSoHK decimal(4,2) = CASE
        WHEN @LoaiHanhKhach = N'Trẻ em' THEN 0.90
        WHEN @LoaiHanhKhach = N'Em bé'  THEN 0.10
        ELSE 1.00
    END;
    DECLARE @TienVe money = CASE
        WHEN @LoaiHanhKhach = N'Em bé' THEN CASE WHEN ROUND(@GiaCoBan * 0.10, -3) < 100000 THEN 100000 ELSE ROUND(@GiaCoBan * 0.10, -3) END
        ELSE ROUND(@GiaSauHang * @HeSoHK, -3)
    END;

    DECLARE @LoaiTuyen varchar(20) = CASE WHEN @LaQuocTe = 1 THEN 'QUOC_TE' ELSE 'NOI_DIA' END;
    DECLARE @ThuePhi money = NULL;

    SELECT TOP 1 @ThuePhi = SoTien
    FROM dbo.CauHinhThuePhi
    WHERE Loai = @LoaiTuyen
      AND DoiTuong = @LoaiHanhKhach
      AND TrangThai = 1
      AND TuNgay <= CAST(GETDATE() AS date)
      AND (DenNgay IS NULL OR DenNgay >= CAST(GETDATE() AS date))
    ORDER BY TuNgay DESC, MaCauHinh DESC;

    IF @ThuePhi IS NULL
    BEGIN
        DECLARE @ThueBase money = CASE WHEN @LaQuocTe = 1 THEN 550000 ELSE 220000 END;
        SET @ThuePhi = CASE
            WHEN @LoaiHanhKhach = N'Em bé'  THEN 0
            WHEN @LoaiHanhKhach = N'Trẻ em' THEN ROUND(@ThueBase * 0.50, -3)
            ELSE @ThueBase
        END;
    END

    INSERT INTO @Result VALUES (@GiaSauHang, @HeSoHK, @TienVe, @ThuePhi, @TienVe + @ThuePhi);
    RETURN;
END;
GO

-- 7. BẢNG ThongBao (IN-APP + REALTIME SIGNALR)
IF OBJECT_ID('dbo.ThongBao', 'U') IS NULL
BEGIN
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
END
GO

-- 8. BẢNG HangDoiEmail (SMTP HOẶC MÔ PHỎNG DEMO)
IF OBJECT_ID('dbo.HangDoiEmail', 'U') IS NULL
BEGIN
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
END
GO

-- 9. BẢNG NhatKyHeThong (AUDIT LOG TOÀN HỆ THỐNG)
IF OBJECT_ID('dbo.NhatKyHeThong', 'U') IS NULL
BEGIN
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
END
GO

-- 10. BẢNG PhanCongXuLy (PHÂN CÔNG CÔNG VIỆC + SLA DÙNG CHUNG)
IF OBJECT_ID('dbo.PhanCongXuLy', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PhanCongXuLy
    (
        MaPhanCong      int IDENTITY(1,1) NOT NULL,
        LoaiDoiTuong    varchar(40)       NOT NULL
                        CHECK (LoaiDoiTuong IN ('HUY_DOI_VE', 'HOAN_TIEN', 'DUYET_CHUYEN_KHOAN', 'SUA_THONG_TIN', 'CHAT_HO_TRO', 'SU_CO_CHUYEN_BAY', 'XUAT_VAT')),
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
        CONSTRAINT FK_PCXL_NVGiao FOREIGN KEY (MaNVPhanCong) REFERENCES NhanVien(MaNV),
        CONSTRAINT FK_PCXL_NVNhan FOREIGN KEY (MaNVDuocGiao) REFERENCES NhanVien(MaNV)
    );
    CREATE NONCLUSTERED INDEX IX_PCXL_Assignee ON dbo.PhanCongXuLy (MaNVDuocGiao, TrangThai, HanXuLy);
    CREATE NONCLUSTERED INDEX IX_PCXL_Object   ON dbo.PhanCongXuLy (LoaiDoiTuong, MaDoiTuong, TrangThai);
END
GO

-- 11. BẢNG LichSuXuLyYeuCau (TIMELINE DÙNG CHUNG)
IF OBJECT_ID('dbo.LichSuXuLyYeuCau', 'U') IS NULL
BEGIN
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
END
GO

-- 12. BẢNG ChungTuXacThuc (XÁC THỰC MÃ QR CHỨNG TỪ /Verify/{ma})
IF OBJECT_ID('dbo.ChungTuXacThuc', 'U') IS NULL
BEGIN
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
END
GO

-- 13. CẬP NHẬT SP ĐĂNG NHẬP KHÁCH HÀNG (TRẢ VỀ CẢ TRẠNG THÁI KHÓA ĐỂ XỬ LÝ LOCKOUT CHUẨN)
CREATE OR ALTER PROCEDURE dbo.sp_DangNhapKhachHang (@TaiKhoan varchar(100))
AS
BEGIN
    SET NOCOUNT ON;
    SELECT kh.*
    FROM dbo.KhachHang kh
    WHERE (kh.Email = @TaiKhoan OR kh.SDT = @TaiKhoan);
END;
GO

PRINT N'Migration V3_001 hoàn tất thành công!';
GO
