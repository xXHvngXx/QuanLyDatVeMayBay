-- V4_009: Voucher, bảo hiểm mô phỏng và tiếp nhận khiếu nại.
IF COL_LENGTH('dbo.KhuyenMai','MaKHApDung') IS NULL
    ALTER TABLE dbo.KhuyenMai ADD MaKHApDung varchar(10) NULL
        CONSTRAINT FK_KhuyenMai_KhachApDung REFERENCES dbo.KhachHang(MaKH);
GO
IF OBJECT_ID('dbo.CK_LichSuDungKM_TrangThai_V4', 'C') IS NULL
BEGIN
    DECLARE @OldCheck sysname = (SELECT name FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.LichSuDungKhuyenMai') AND definition LIKE N'%Hoàn lại%');
    IF @OldCheck IS NOT NULL
        EXEC(N'ALTER TABLE dbo.LichSuDungKhuyenMai DROP CONSTRAINT ' + @OldCheck);
    ALTER TABLE dbo.LichSuDungKhuyenMai ADD CONSTRAINT CK_LichSuDungKM_TrangThai_V4
        CHECK (TrangThai IN (N'Đang giữ',N'Đã dùng',N'Hoàn lại'));
END;
GO
BEGIN TRANSACTION;
DECLARE @LegacyHeld TABLE (MaKM varchar(20));
UPDATE ls SET TrangThai = N'Đang giữ'
OUTPUT inserted.MaKM INTO @LegacyHeld
FROM dbo.LichSuDungKhuyenMai ls
JOIN dbo.PhieuDatCho p ON p.MaDatCho = ls.MaDatCho
WHERE ls.TrangThai = N'Đã dùng' AND p.TrangThai IN (N'Chờ thanh toán', N'Chờ duyệt thanh toán');
UPDATE km SET SoLuongDaDung = CASE WHEN SoLuongDaDung >= c.SL THEN SoLuongDaDung - c.SL ELSE 0 END,
    TrangThai = CASE WHEN km.SoLuong = 0 AND km.TrangThai = 0 THEN 1 ELSE km.TrangThai END
FROM dbo.KhuyenMai km JOIN (SELECT MaKM, COUNT(*) SL FROM @LegacyHeld GROUP BY MaKM) c ON c.MaKM = km.MaKM;
COMMIT;
GO
CREATE OR ALTER TRIGGER dbo.tr_VoucherTheoThanhToan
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
IF OBJECT_ID('dbo.CK_DichVuBoSung_LoaiDV_V4', 'C') IS NULL
BEGIN
    DECLARE @OldServiceCheck sysname = (SELECT name FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.DichVuBoSung') AND definition LIKE N'%Suất ăn%');
    IF @OldServiceCheck IS NOT NULL
        EXEC(N'ALTER TABLE dbo.DichVuBoSung DROP CONSTRAINT ' + @OldServiceCheck);
    ALTER TABLE dbo.DichVuBoSung ADD CONSTRAINT CK_DichVuBoSung_LoaiDV_V4
        CHECK (LoaiDV IN (N'Hành lý',N'Suất ăn',N'Chọn ghế',N'Phòng chờ',N'Ưu tiên',N'Bảo hiểm'));
END;
IF NOT EXISTS (SELECT 1 FROM dbo.DichVuBoSung WHERE MaDV = 'BH01')
    INSERT dbo.DichVuBoSung (MaDV,TenDV,LoaiDV,DonGia,MoTa,GioiHanGioTruocBay)
    VALUES ('BH01',N'Bảo hiểm chuyến bay (mô phỏng)',N'Bảo hiểm',65000,N'Dịch vụ mẫu phục vụ đồ án.',3);
GO
IF OBJECT_ID('dbo.KhieuNai','U') IS NULL
BEGIN
    CREATE TABLE dbo.KhieuNai (
        MaKhieuNai int IDENTITY PRIMARY KEY,
        MaKH varchar(10) NOT NULL REFERENCES dbo.KhachHang(MaKH),
        MaDatCho varchar(15) NULL REFERENCES dbo.PhieuDatCho(MaDatCho),
        MaVe varchar(25) NULL REFERENCES dbo.VeMayBay(MaVe),
        ChuDe nvarchar(100) NOT NULL,
        NoiDung nvarchar(1500) NOT NULL,
        TrangThai nvarchar(20) NOT NULL DEFAULT N'Chờ tiếp nhận'
            CHECK (TrangThai IN (N'Chờ tiếp nhận',N'Đang xử lý',N'Đã phản hồi')),
        MaNV varchar(10) NULL REFERENCES dbo.NhanVien(MaNV),
        PhanHoi nvarchar(1500) NULL,
        MaKM varchar(20) NULL REFERENCES dbo.KhuyenMai(MaKM),
        NgayGui datetime NOT NULL DEFAULT GETDATE(),
        NgayTiepNhan datetime NULL,
        NgayPhanHoi datetime NULL
    );
    CREATE INDEX IX_KhieuNai_TrangThai ON dbo.KhieuNai(TrangThai, NgayGui DESC);
    CREATE INDEX IX_KhieuNai_Khach ON dbo.KhieuNai(MaKH, NgayGui DESC);
END;
GO
CREATE OR ALTER VIEW dbo.vw_GheGiuChoDoiVe AS
SELECT y.MaChuyenBayMoi, y.MaGheMoi, y.MaYeuCau
FROM dbo.YeuCauHuyDoiVe y
JOIN dbo.GiaoDichThanhToan g ON g.MaGiaoDich = y.MaGiaoDichThuThem
WHERE y.TrangThai = N'Chờ thanh toán thêm' AND g.LoaiGiaoDich = 'DOI_VE'
  AND (g.TrangThai = N'Chờ duyệt' OR (g.TrangThai = N'Chờ thanh toán' AND g.HanThanhToan >= GETDATE()));
GO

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
                RAISERROR(N'Mã khuyến mãi không tồn tại, đã tạm dừng hoặc đã hết hạn!', 16, 1);
            IF @ConLai <= 0
                RAISERROR(N'Mã khuyến mãi đã hết lượt sử dụng!', 16, 1);
            IF @TongTienGoc < @ToiThieu
                RAISERROR(N'Đơn hàng chưa đạt giá trị tối thiểu để áp dụng mã khuyến mãi này!', 16, 1);

            -- Kiểm tra giới hạn số lần dùng trên mỗi khách hàng
            DECLARE @DaDungByKH int = (SELECT COUNT(*) FROM dbo.LichSuDungKhuyenMai WHERE MaKM = @MaKM AND MaKH = @MaKH AND TrangThai IN (N'Đang giữ', N'Đã dùng'));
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

            IF NULLIF(@ApHangGhe, '') IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM @DSVe ds
                JOIN STRING_SPLIT(@ApHangGhe, ',') classes ON TRIM(classes.value) = ds.MaHangGhe
                WHERE ds.MaGhe IS NOT NULL)
                RAISERROR(N'Mã khuyến mãi không áp dụng cho hạng vé đã chọn!', 16, 1);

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
CREATE OR ALTER PROCEDURE dbo.sp_TuDongHuyDonGiuChoHetHan_Cursor
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ReleasedSeats TABLE (MaChuyenBay varchar(20), MaGhe int, MaDatCho varchar(15), MaGiaoDich varchar(100));
    DECLARE @MaDatCho varchar(15);

    DECLARE cur_DonHetHan CURSOR LOCAL FAST_FORWARD FOR
        SELECT MaDatCho
        FROM dbo.PhieuDatCho WITH (UPDLOCK, READPAST)
        WHERE TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE();

    OPEN cur_DonHetHan;
    FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;

    WHILE @@FETCH_STATUS = 0
    BEGIN
        BEGIN TRANSACTION;
        IF EXISTS (SELECT 1 FROM dbo.PhieuDatCho WITH (UPDLOCK, HOLDLOCK) WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE())
        BEGIN
            INSERT INTO @ReleasedSeats (MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich)
            SELECT v.MaChuyenBay, v.MaGhe, @MaDatCho, (
                SELECT TOP (1) g.MaGiaoDich FROM dbo.GiaoDichThanhToan g
                WHERE g.MaDatCho = @MaDatCho AND g.LoaiGiaoDich = 'VE_MAY_BAY' AND g.TrangThai = N'Chờ thanh toán'
                ORDER BY g.NgayTao DESC, g.MaGiaoDich DESC)
            FROM dbo.VeMayBay v
            WHERE v.MaDatCho = @MaDatCho AND v.MaGhe IS NOT NULL AND v.TrangThai = N'Đã đặt chỗ';

            UPDATE dbo.PhieuDatCho SET TrangThai = N'Hết hạn giữ chỗ' WHERE MaDatCho = @MaDatCho;
            UPDATE dbo.VeMayBay SET TrangThai = N'Đã hủy' WHERE MaDatCho = @MaDatCho AND TrangThai = N'Đã đặt chỗ';
            UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Hết hạn', NgayCapNhat = GETDATE()
            WHERE MaDatCho = @MaDatCho AND TrangThai = N'Chờ thanh toán';

        END
        COMMIT TRANSACTION;

        FETCH NEXT FROM cur_DonHetHan INTO @MaDatCho;
    END;

    CLOSE cur_DonHetHan;
    DEALLOCATE cur_DonHetHan;

    BEGIN TRANSACTION;
    DECLARE @ExpiredExchange TABLE (MaGiaoDich varchar(100) PRIMARY KEY);
    UPDATE dbo.GiaoDichThanhToan SET TrangThai = N'Hết hạn', NgayCapNhat = GETDATE()
    OUTPUT inserted.MaGiaoDich INTO @ExpiredExchange
    WHERE LoaiGiaoDich = 'DOI_VE' AND TrangThai = N'Chờ thanh toán' AND HanThanhToan < GETDATE();

    DECLARE @ExpiredRequest TABLE (MaYeuCau int);
    UPDATE y SET TrangThai = N'Khách đã hủy yêu cầu', GhiChu = N'Hết hạn thanh toán phụ phí đổi vé'
    OUTPUT inserted.MaYeuCau INTO @ExpiredRequest
    FROM dbo.YeuCauHuyDoiVe y JOIN @ExpiredExchange e ON e.MaGiaoDich = y.MaGiaoDichThuThem
    WHERE y.TrangThai = N'Chờ thanh toán thêm';

    INSERT @ReleasedSeats (MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich)
    SELECT y.MaChuyenBayMoi, y.MaGheMoi, v.MaDatCho, y.MaGiaoDichThuThem
    FROM @ExpiredRequest e JOIN dbo.YeuCauHuyDoiVe y ON y.MaYeuCau = e.MaYeuCau
    JOIN dbo.VeMayBay v ON v.MaVe = y.MaVe
    WHERE y.MaGheMoi IS NOT NULL;
    COMMIT;

    SELECT MaChuyenBay, MaGhe, MaDatCho, MaGiaoDich FROM @ReleasedSeats;
END;
GO
CREATE OR ALTER PROCEDURE sp_GuiMinhChungChuyenKhoan
    @MaGiaoDich varchar(100),
    @AnhUrl     nvarchar(300),
    @GhiChu     nvarchar(255) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    BEGIN TRANSACTION;
    BEGIN TRY
        DECLARE @MaDatCho varchar(15), @LoaiGD varchar(20), @TrangThai nvarchar(30), @HanTT datetime;
        SELECT @MaDatCho = MaDatCho, @LoaiGD = LoaiGiaoDich, @TrangThai = TrangThai, @HanTT = HanThanhToan
        FROM GiaoDichThanhToan WITH (UPDLOCK, HOLDLOCK)
        WHERE MaGiaoDich = @MaGiaoDich;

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
IF OBJECT_ID('dbo.CK_PhanCongXuLy_Loai_V4', 'C') IS NULL
BEGIN
    DECLARE @OldAssignmentCheck sysname = (SELECT name FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.PhanCongXuLy') AND definition LIKE '%CHAT_HO_TRO%');
    IF @OldAssignmentCheck IS NOT NULL
        EXEC(N'ALTER TABLE dbo.PhanCongXuLy DROP CONSTRAINT ' + @OldAssignmentCheck);
    ALTER TABLE dbo.PhanCongXuLy ADD CONSTRAINT CK_PhanCongXuLy_Loai_V4 CHECK (LoaiDoiTuong IN
        ('HUY_DOI_VE','HOAN_TIEN','DUYET_CHUYEN_KHOAN','SUA_THONG_TIN','CHAT_HO_TRO','SU_CO_CHUYEN_BAY','XUAT_VAT','KHIEU_NAI'));
END;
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
