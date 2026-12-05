-- ====================================================================================================
-- MIGRATION V3_003 (WS3): KHUYẾN MÃI NÂNG CAO, LỊCH SỬ DÙNG VOUCHER, CHƯƠNG TRÌNH THÀNH VIÊN SKYMILES
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

-- 1. NÂNG CẤP BẢNG KhuyenMai
IF COL_LENGTH('KhuyenMai', 'LoaiKM') IS NULL           ALTER TABLE dbo.KhuyenMai ADD LoaiKM varchar(30) NOT NULL CONSTRAINT DF_KM_Loai DEFAULT 'PHAN_TRAM';
IF COL_LENGTH('KhuyenMai', 'GiaTriGiam') IS NULL       ALTER TABLE dbo.KhuyenMai ADD GiaTriGiam money NOT NULL CONSTRAINT DF_KM_GiaTri DEFAULT 0;
IF COL_LENGTH('KhuyenMai', 'ApDungChoHang') IS NULL    ALTER TABLE dbo.KhuyenMai ADD ApDungChoHang varchar(50) NULL;
IF COL_LENGTH('KhuyenMai', 'ApDungChoTuyen') IS NULL   ALTER TABLE dbo.KhuyenMai ADD ApDungChoTuyen varchar(100) NULL;
IF COL_LENGTH('KhuyenMai', 'ApDungChoHangGhe') IS NULL ALTER TABLE dbo.KhuyenMai ADD ApDungChoHangGhe varchar(50) NULL;
IF COL_LENGTH('KhuyenMai', 'ApDungChoGoiGia') IS NULL  ALTER TABLE dbo.KhuyenMai ADD ApDungChoGoiGia varchar(50) NULL;
IF COL_LENGTH('KhuyenMai', 'DoiTuong') IS NULL         ALTER TABLE dbo.KhuyenMai ADD DoiTuong nvarchar(40) NOT NULL CONSTRAINT DF_KM_DoiTuong DEFAULT N'Tất cả';
IF COL_LENGTH('KhuyenMai', 'ApDungTheoNgay') IS NULL   ALTER TABLE dbo.KhuyenMai ADD ApDungTheoNgay nvarchar(20) NOT NULL CONSTRAINT DF_KM_TheoNgay DEFAULT N'Ngày đặt';
IF COL_LENGTH('KhuyenMai', 'NgayBayTu') IS NULL        ALTER TABLE dbo.KhuyenMai ADD NgayBayTu date NULL;
IF COL_LENGTH('KhuyenMai', 'NgayBayDen') IS NULL       ALTER TABLE dbo.KhuyenMai ADD NgayBayDen date NULL;
IF COL_LENGTH('KhuyenMai', 'GioiHanMoiKhach') IS NULL  ALTER TABLE dbo.KhuyenMai ADD GioiHanMoiKhach int NOT NULL CONSTRAINT DF_KM_GioiHan DEFAULT 1;
IF COL_LENGTH('KhuyenMai', 'SoLuongDaDung') IS NULL    ALTER TABLE dbo.KhuyenMai ADD SoLuongDaDung int NOT NULL CONSTRAINT DF_KM_DaDung DEFAULT 0;
IF COL_LENGTH('KhuyenMai', 'KhongCongDonVoiKM') IS NULL ALTER TABLE dbo.KhuyenMai ADD KhongCongDonVoiKM bit NOT NULL CONSTRAINT DF_KM_KhongCD DEFAULT 1;
IF COL_LENGTH('KhuyenMai', 'MoTa') IS NULL             ALTER TABLE dbo.KhuyenMai ADD MoTa nvarchar(400) NULL;
IF COL_LENGTH('KhuyenMai', 'DieuKienChiTiet') IS NULL  ALTER TABLE dbo.KhuyenMai ADD DieuKienChiTiet nvarchar(600) NULL;
IF COL_LENGTH('KhuyenMai', 'HinhAnh') IS NULL          ALTER TABLE dbo.KhuyenMai ADD HinhAnh varchar(255) NULL;
GO

-- Cập nhật mô tả mặc định cho các voucher hiện hữu
UPDATE dbo.KhuyenMai SET DoiTuong = N'Thành viên mới', MoTa = N'Dành riêng cho thành viên mới đăng ký SkyVN Air.' WHERE MaKM = 'NEWFLYER' AND MoTa IS NULL;
UPDATE dbo.KhuyenMai SET DoiTuong = N'Sinh viên', MoTa = N'Ưu đãi tiếp sức mùa thi & du lịch sinh viên.' WHERE MaKM = 'STUDENTFLY' AND MoTa IS NULL;
UPDATE dbo.KhuyenMai SET DoiTuong = N'Doanh nghiệp', MoTa = N'Chiết khấu đặt vé công tác dành cho khách hàng doanh nghiệp.' WHERE MaKM = 'CORPFIRST' AND MoTa IS NULL;
UPDATE dbo.KhuyenMai SET ApDungChoHangGhe = 'BUS', MoTa = N'Ưu đãi đặc quyền khoang Thương gia.' WHERE MaKM = 'VIPBAY' AND MoTa IS NULL;
GO

-- Thêm voucher mẫu các loại mới (SO_TIEN_CO_DINH, FLASH_SALE, MIEN_PHI_DICH_VU)
IF NOT EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM = 'GIAM200K')
    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, DoiTuong, MoTa, DieuKienChiTiet, TrangThai)
    VALUES ('GIAM200K', N'Giảm thẳng 200.000đ mọi chặng nội địa', 'SO_TIEN_CO_DINH', 0, 200000, 200000, 1200000, '2026-01-01', '2027-12-31', 500, 2, N'Tất cả', N'Trừ trực tiếp 200.000đ cho đơn từ 1.200.000đ.', N'Áp dụng tất cả chặng bay nội địa, tối đa 2 lần/khách.', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM = 'FLASHSGN')
    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, ApDungChoTuyen, DoiTuong, MoTa, DieuKienChiTiet, TrangThai)
    VALUES ('FLASHSGN', N'Flash Sale Đường bay Vàng SGN ↔ HAN', 'FLASH_SALE', 25, 0, 600000, 1000000, '2026-01-01', '2027-12-31', 100, 1, 'SGN-HAN,HAN-SGN', N'Tất cả', N'Siêu giảm giá 25% tối đa 600k riêng tuyến TP.HCM ↔ Hà Nội.', N'Chỉ áp dụng cho tuyến SGN-HAN và HAN-SGN, số lượng có hạn 100 lượt.', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM = 'GOLDVIP')
    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, DoiTuong, MoTa, DieuKienChiTiet, TrangThai)
    VALUES ('GOLDVIP', N'Đặc quyền Hội viên Vàng & Bạch Kim', 'PHAN_TRAM', 15, 0, 1200000, 1500000, '2026-01-01', '2027-12-31', 300, 5, N'Hạng Vàng trở lên', N'Giảm 15% cho hội viên SkyMiles hạng Vàng và Bạch kim.', N'Yêu cầu hạng thành viên Vàng hoặc Bạch kim.', 1);
GO

-- 2. BẢNG LichSuDungKhuyenMai (RÀNG BUỘC 1 KHÁCH KHÔNG DÙNG QUÁ GIỚI HẠN + HOÀN LƯỢT KHI HỦY)
IF OBJECT_ID('dbo.LichSuDungKhuyenMai', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.LichSuDungKhuyenMai
    (
        MaLichSu   int IDENTITY(1,1) NOT NULL,
        MaKM       varchar(20)       NOT NULL,
        MaKH       varchar(10)       NOT NULL,
        MaDatCho   varchar(15)       NOT NULL,
        SoTienGiam money             NOT NULL DEFAULT 0,
        NgayDung   datetime          NOT NULL DEFAULT GETDATE(),
        TrangThai  nvarchar(20)      NOT NULL DEFAULT N'Đã dùng'
                   CHECK (TrangThai IN (N'Đã dùng', N'Hoàn lại')),
        CONSTRAINT PK_LichSuDungKM PRIMARY KEY (MaLichSu),
        CONSTRAINT FK_LSDKM_KM  FOREIGN KEY (MaKM)     REFERENCES dbo.KhuyenMai(MaKM),
        CONSTRAINT FK_LSDKM_KH  FOREIGN KEY (MaKH)     REFERENCES dbo.KhachHang(MaKH),
        CONSTRAINT FK_LSDKM_PDC FOREIGN KEY (MaDatCho) REFERENCES dbo.PhieuDatCho(MaDatCho)
    );
    CREATE NONCLUSTERED INDEX IX_LSDKM_Check ON dbo.LichSuDungKhuyenMai (MaKM, MaKH, TrangThai);
END
GO

-- 3. BẢNG DiemThuong (CHƯƠNG TRÌNH THÀNH VIÊN SKYMILES)
IF OBJECT_ID('dbo.DiemThuong', 'U') IS NULL
BEGIN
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
END
GO

-- 4. CẬP NHẬT sp_DatVeMayBay_Batch ĐỂ KIỂM TRA VOUCHER CHẶT CHẼ Ở SERVER + GHI LichSuDungKhuyenMai
CREATE OR ALTER PROCEDURE dbo.sp_DatVeMayBay_Batch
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
            DECLARE @LoaiKM varchar(30), @PhanTram decimal(5,2), @GiaTriGiam money, @GiamMax money, @ToiThieu money,
                    @ConLai int, @GioiHanKhach int, @ApHang varchar(50), @ApTuyen varchar(100), @ApHangGhe varchar(50),
                    @DoiTuong nvarchar(40), @NgayBayTu date, @NgayBayDen date;

            SELECT @LoaiKM = LoaiKM, @PhanTram = PhanTramGiam, @GiaTriGiam = GiaTriGiam, @GiamMax = GiamToiDa,
                   @ToiThieu = DonHangToiThieu, @ConLai = SoLuong, @GioiHanKhach = GioiHanMoiKhach,
                   @ApHang = ApDungChoHang, @ApTuyen = ApDungChoTuyen, @ApHangGhe = ApDungChoHangGhe,
                   @DoiTuong = DoiTuong, @NgayBayTu = NgayBayTu, @NgayBayDen = NgayBayDen
            FROM dbo.KhuyenMai WITH (UPDLOCK)
            WHERE MaKM = @MaKM AND TrangThai = 1 AND CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc;

            IF @ConLai IS NULL
                RAISERROR(N'Mã khuyến mãi không tồn tại, đã tạm dừng hoặc đã hết hạn!', 16, 1);
            IF @ConLai <= 0
                RAISERROR(N'Mã khuyến mãi đã hết lượt sử dụng!', 16, 1);
            IF @TongTienGoc < @ToiThieu
                RAISERROR(N'Đơn hàng chưa đạt giá trị tối thiểu để áp dụng mã khuyến mãi này!', 16, 1);

            -- Kiểm tra giới hạn số lần dùng trên mỗi khách hàng
            DECLARE @DaDungByKH int = (SELECT COUNT(*) FROM dbo.LichSuDungKhuyenMai WHERE MaKM = @MaKM AND MaKH = @MaKH AND TrangThai = N'Đã dùng');
            IF @DaDungByKH >= ISNULL(@GioiHanKhach, 1)
                RAISERROR(N'Bạn đã sử dụng mã khuyến mãi này đạt giới hạn cho phép!', 16, 1);

            -- Kiểm tra đối tượng hội viên
            IF @DoiTuong = N'Hạng Vàng trở lên'
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = @MaKH AND HangThanhVien IN (N'Vàng', N'Bạch kim'))
                    RAISERROR(N'Mã khuyến mãi này chỉ áp dụng cho hội viên hạng Vàng hoặc Bạch kim!', 16, 1);
            END
            ELSE IF @DoiTuong = N'Doanh nghiệp'
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = @MaKH AND LoaiKhachHang = N'Doanh nghiệp')
                    RAISERROR(N'Mã khuyến mãi này chỉ áp dụng cho khách hàng Doanh nghiệp!', 16, 1);
            END

            -- Kiểm tra điều kiện tuyến bay (nếu có)
            IF @ApTuyen IS NOT NULL AND LTRIM(RTRIM(@ApTuyen)) <> ''
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM @DSVe ds
                    JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay
                    WHERE CHARINDEX(cb.MaTuyenBay, @ApTuyen) > 0
                )
                    RAISERROR(N'Mã khuyến mãi không áp dụng cho tuyến bay bạn đã chọn!', 16, 1);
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
                    RAISERROR(N'Mã khuyến mãi không áp dụng cho hãng hàng không đã chọn!', 16, 1);
            END

            -- Kiểm tra ngày bay áp dụng (nếu có)
            IF @NgayBayTu IS NOT NULL AND EXISTS (SELECT 1 FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE CAST(cb.NgayGioBay AS date) < @NgayBayTu)
                RAISERROR(N'Ngày bay không nằm trong thời gian áp dụng của mã khuyến mãi!', 16, 1);
            IF @NgayBayDen IS NOT NULL AND EXISTS (SELECT 1 FROM @DSVe ds JOIN dbo.ChuyenBay cb ON ds.MaChuyenBay = cb.MaChuyenBay WHERE CAST(cb.NgayGioBay AS date) > @NgayBayDen)
                RAISERROR(N'Ngày bay vượt quá thời gian áp dụng của mã khuyến mãi!', 16, 1);

            IF @LoaiKM = 'SO_TIEN_CO_DINH'
                SET @TienGiam = @GiaTriGiam;
            ELSE
                SET @TienGiam = ROUND(@TongTienGoc * (@PhanTram / 100.0), -3);

            IF @GiamMax > 0 AND @TienGiam > @GiamMax SET @TienGiam = @GiamMax;
            IF @TienGiam > @TongTienGoc SET @TienGiam = @TongTienGoc;

            UPDATE dbo.KhuyenMai
            SET SoLuong = SoLuong - 1,
                SoLuongDaDung = SoLuongDaDung + 1,
                TrangThai = CASE WHEN SoLuong - 1 <= 0 THEN 0 ELSE TrangThai END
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
            VALUES (@AppliedKM, @MaKH, @MaDatCho, @TienGiam, GETDATE(), N'Đã dùng');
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

-- Cập nhật Cursor dọn đơn giữ chỗ hết hạn: hoàn lại lượt mã khuyến mãi khi đơn hết hạn!
CREATE OR ALTER PROCEDURE dbo.sp_TuDongHuyDonGiuChoHetHan_Cursor
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ReleasedSeats TABLE (MaChuyenBay varchar(20), MaGhe int, MaDatCho varchar(15));
    DECLARE @MaDatCho varchar(15), @MaKMRefund varchar(20);

    DECLARE cur_DonHetHan CURSOR LOCAL FAST_FORWARD FOR
        SELECT MaDatCho
        FROM dbo.PhieuDatCho WITH (UPDLOCK, READPAST)
        WHERE TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE();

    OPEN cur_DonHetHan;
    FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        BEGIN TRANSACTION;
        IF EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE())
        BEGIN
            INSERT INTO @ReleasedSeats (MaChuyenBay, MaGhe, MaDatCho)
            SELECT v.MaChuyenBay, v.MaGhe, @MaDatCho
            FROM dbo.VeMayBay v
            WHERE v.MaDatCho = @MaDatCho AND v.MaGhe IS NOT NULL AND v.TrangThai = N'Đã đặt chỗ';

            SELECT @MaKMRefund = MaKM FROM dbo.PhieuDatCho WHERE MaDatCho = @MaDatCho;

            UPDATE dbo.PhieuDatCho SET TrangThai = N'Hết hạn giữ chỗ' WHERE MaDatCho = @MaDatCho;
            UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã đặt chỗ';
            UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Hết hạn', NgayCapNhat = GETDATE()
            WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán';

            -- Hoàn lượt dùng Voucher
            IF @MaKMRefund IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.LichSuDungKhuyenMai WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã dùng')
            BEGIN
                UPDATE dbo.LichSuDungKhuyenMai SET TrangThai = N'Hoàn lại' WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã dùng';
                UPDATE dbo.KhuyenMai
                SET SoLuong = SoLuong + 1,
                    SoLuongDaDung = CASE WHEN SoLuongDaDung > 0 THEN SoLuongDaDung - 1 ELSE 0 END,
                    TrangThai = CASE WHEN NgayKetThuc >= CAST(GETDATE() AS date) THEN 1 ELSE TrangThai END
                WHERE MaKM = @MaKMRefund;
            END
        END
        COMMIT TRANSACTION;

        FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;
    END;

    CLOSE cur_DonHetHan;
    DEALLOCATE cur_DonHetHan;

    SELECT MaChuyenBay, MaGhe, MaDatCho FROM @ReleasedSeats;
END;
GO

PRINT N'Migration V3_003 (WS3) hoàn tất thành công!';
GO
