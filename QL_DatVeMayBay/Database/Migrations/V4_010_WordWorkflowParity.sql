-- Đối chiếu nghiệp vụ V4_010. Chọn CSDL đích trước khi chạy.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER FUNCTION fn_DemSoGheTrongTheoHang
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

CREATE OR ALTER PROCEDURE sp_TimChuyenQuaCanh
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

IF OBJECT_ID('dbo.CK_HoaDon_PhuongThuc_V4','C') IS NULL
BEGIN
    DECLARE @Constraint sysname = (SELECT name FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('dbo.HoaDon') AND definition LIKE N'%VISA/MasterCard%');
    IF @Constraint IS NOT NULL
        EXEC(N'ALTER TABLE dbo.HoaDon DROP CONSTRAINT '+ @Constraint);
    ALTER TABLE dbo.HoaDon ADD CONSTRAINT CK_HoaDon_PhuongThuc_V4 CHECK
        (PhuongThuc IN (N'Tiền mặt', N'Chuyển khoản ngân hàng (VietQR)', N'VietQR', N'Ví MoMo', N'Ví ZaloPay',
                       N'Thẻ ATM nội địa', N'VISA/MasterCard', N'Internet Banking', N'VNPay'));
END;
GO
IF COL_LENGTH('dbo.HoaDon','ThueSuatGTGT') IS NULL
    ALTER TABLE dbo.HoaDon ADD ThueSuatGTGT decimal(5,2) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM dbo.CauHinhHeThong WHERE MaCauHinh = 'VAT_DEMO_RATE')
    INSERT dbo.CauHinhHeThong(MaCauHinh,GiaTri,MoTa)
    VALUES ('VAT_DEMO_RATE','10',N'Thuế suất GTGT mô phỏng trên chứng từ đồ án.');
GO
IF TYPE_ID('dbo.VoucherTicket_Type') IS NULL
    EXEC(N'CREATE TYPE dbo.VoucherTicket_Type AS TABLE (MaChuyenBay varchar(20), MaHangGhe varchar(10), MaGhe int NULL);');
GO
CREATE OR ALTER PROCEDURE dbo.sp_TinhVoucherSkyVN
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
CREATE OR ALTER PROCEDURE dbo.sp_DoiVoucherDonCho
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
CREATE OR ALTER PROCEDURE sp_GuiMinhChungChuyenKhoan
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
CREATE OR ALTER PROCEDURE dbo.sp_KetThucDonCho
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
CREATE OR ALTER PROCEDURE dbo.sp_ThanhToanMoPhong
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

CREATE OR ALTER TRIGGER dbo.tr_HoaDonThueSuatMoPhong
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

IF COL_LENGTH('dbo.KhieuNai','PhanLoai') IS NULL
    ALTER TABLE dbo.KhieuNai ADD PhanLoai nvarchar(30) NOT NULL
        CONSTRAINT DF_KhieuNai_PhanLoai DEFAULT N'Khác'
        CONSTRAINT CK_KhieuNai_PhanLoai CHECK (PhanLoai IN (N'Chuyến bay',N'Thanh toán',N'Hành lý',N'Chất lượng dịch vụ',N'Khác'));
IF COL_LENGTH('dbo.KhieuNai','KetQua') IS NULL
    ALTER TABLE dbo.KhieuNai ADD KetQua nvarchar(30) NULL
        CONSTRAINT CK_KhieuNai_KetQua CHECK (KetQua IN (N'Đã giải đáp',N'Cấp voucher',N'Từ chối bồi hoàn'));
GO

-- Liên hệ nhân sự là tùy chọn. Ràng buộc duy nhất chỉ áp dụng khi có giá trị.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.NhanVien') AND name='UX_NhanVien_Email_IfSet')
BEGIN
    DECLARE @Drop nvarchar(max);
    SELECT @Drop=STRING_AGG(CONVERT(nvarchar(max), 'ALTER TABLE dbo.NhanVien DROP CONSTRAINT '+QUOTENAME(k.name)), ';')
    FROM sys.key_constraints k
    JOIN sys.index_columns ic ON ic.object_id=k.parent_object_id AND ic.index_id=k.unique_index_id AND ic.key_ordinal=1
    JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
    WHERE k.parent_object_id=OBJECT_ID('dbo.NhanVien') AND k.type='UQ' AND c.name IN ('Email','SDT')
      AND NOT EXISTS(SELECT 1 FROM sys.index_columns i2 WHERE i2.object_id=ic.object_id AND i2.index_id=ic.index_id AND i2.key_ordinal>1);
    IF @Drop IS NOT NULL EXEC sys.sp_executesql @Drop;
    CREATE UNIQUE INDEX UX_NhanVien_Email_IfSet ON dbo.NhanVien(Email) WHERE Email IS NOT NULL;
    CREATE UNIQUE INDEX UX_NhanVien_SDT_IfSet ON dbo.NhanVien(SDT) WHERE SDT IS NOT NULL;
END;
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
CREATE OR ALTER FUNCTION dbo.fn_TinhTienHoanTraHuyVe (@MaVe varchar(25))
RETURNS @KetQua TABLE (GiaVeGoc money, GioConLai decimal(10,2), PhanTramHoan decimal(5,2), SoTienHoan money, PhiPhat money)
AS
BEGIN
    INSERT @KetQua SELECT GiaVeGoc,GioConLai,PhanTramHoan,SoTienHoan,PhiPhat
    FROM dbo.fn_TinhTienHoanTaiThoiDiem(@MaVe,GETDATE());
    RETURN;
END;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.DichVuBoSung WHERE MaDV='BG15')
    INSERT dbo.DichVuBoSung(MaDV,TenDV,LoaiDV,DonGia,MoTa,GioiHanGioTruocBay,TrangThai)
    VALUES ('BG15',N'Hành lý ký gửi 15kg',N'Hành lý',150000,N'Gói hành lý ký gửi 15kg trong danh mục đồ án.',3,1);
GO
CREATE OR ALTER TRIGGER dbo.tr_HuyDichVuDonKetThuc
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
