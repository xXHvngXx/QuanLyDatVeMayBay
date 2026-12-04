-- SkyVN V4: xác nhận đổi vé, hoàn tiền và khóa xử lý chuyển khoản.
-- Chọn CSDL đích trước khi chạy migration.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH('dbo.YeuCauHuyDoiVe', 'MaVeMoi') IS NULL
    ALTER TABLE dbo.YeuCauHuyDoiVe ADD MaVeMoi varchar(25) NULL;
IF COL_LENGTH('dbo.YeuCauHuyDoiVe', 'GiaVeMoi') IS NULL
    ALTER TABLE dbo.YeuCauHuyDoiVe ADD GiaVeMoi money NULL, ThueVeMoi money NULL;
GO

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
        DECLARE @Now datetime = GETDATE();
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

CREATE OR ALTER PROCEDURE dbo.sp_HoanTatYeuCauDoiVe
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

CREATE OR ALTER PROCEDURE dbo.sp_XacNhanThanhToanGiaoDich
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

CREATE OR ALTER PROCEDURE dbo.sp_DuyetThanhToanChuyenKhoan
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
