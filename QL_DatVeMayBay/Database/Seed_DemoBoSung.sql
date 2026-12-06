-- =============================================================================
-- SKYVN AIR — DỮ LIỆU DEMO BỔ SUNG (IDEMPOTENT — CHẠY NHIỀU LẦN KHÔNG TRÙNG)
-- Không DROP / DELETE / TRUNCATE dữ liệu sẵn có, không đổi mật khẩu tài khoản.
-- Chạy sau khi đã chạy QL_DatVeMayBay.sql.
-- =============================================================================
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
GO

DECLARE @TuyenSgnHan varchar(15) = (SELECT TOP 1 MaTuyenBay FROM dbo.TuyenBay WHERE MaSanBayDi = 'SGN' AND MaSanBayDen = 'HAN');
DECLARE @TuyenSgnDad varchar(15) = (SELECT TOP 1 MaTuyenBay FROM dbo.TuyenBay WHERE MaSanBayDi = 'SGN' AND MaSanBayDen = 'DAD');
DECLARE @MayBay1     varchar(15) = (SELECT TOP 1 MaMayBay FROM dbo.MayBay WHERE TrangThai <> N'Bảo trì' ORDER BY MaMayBay);
DECLARE @MayBay2     varchar(15) = (SELECT TOP 1 MaMayBay FROM dbo.MayBay WHERE TrangThai <> N'Bảo trì' AND MaMayBay <> @MayBay1 ORDER BY MaMayBay);
IF @MayBay2 IS NULL SET @MayBay2 = @MayBay1;

DECLARE @Ghe1 int = (SELECT TOP 1 MaGhe FROM dbo.GheNgoi WHERE MaMayBay = @MayBay1 AND TrangThai = 1 ORDER BY MaGhe);
DECLARE @Ghe2 int = (SELECT TOP 1 MaGhe FROM dbo.GheNgoi WHERE MaMayBay = @MayBay1 AND TrangThai = 1 AND MaGhe > @Ghe1 ORDER BY MaGhe);
DECLARE @Ghe3 int = (SELECT TOP 1 MaGhe FROM dbo.GheNgoi WHERE MaMayBay = @MayBay2 AND TrangThai = 1 ORDER BY MaGhe);

-- 1. Hai chuyến bay gần đầy ghế (còn 2 ghế) để demo trạng thái sắp đầy / đã đầy
IF NOT EXISTS (SELECT 1 FROM dbo.ChuyenBay WHERE MaChuyenBay = 'DEMO_FULL1') AND @TuyenSgnHan IS NOT NULL AND @MayBay1 IS NOT NULL
BEGIN
    INSERT INTO dbo.ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
    VALUES ('DEMO_FULL1', @TuyenSgnHan, @MayBay1,
            DATEADD(HOUR, 8, CAST(DATEADD(DAY, 7, CAST(GETDATE() AS date)) AS datetime)),
            DATEADD(HOUR, 10, CAST(DATEADD(DAY, 7, CAST(GETDATE() AS date)) AS datetime)),
            120, 1450000, 2, N'Đang mở bán');
END

IF NOT EXISTS (SELECT 1 FROM dbo.ChuyenBay WHERE MaChuyenBay = 'DEMO_FULL2') AND @TuyenSgnDad IS NOT NULL AND @MayBay2 IS NOT NULL
BEGIN
    INSERT INTO dbo.ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai)
    VALUES ('DEMO_FULL2', @TuyenSgnDad, @MayBay2,
            DATEADD(HOUR, 14, CAST(DATEADD(DAY, 10, CAST(GETDATE() AS date)) AS datetime)),
            DATEADD(MINUTE, 920, CAST(DATEADD(DAY, 10, CAST(GETDATE() AS date)) AS datetime)),
            80, 980000, 2, N'Đang mở bán');
END

-- 2. Chuyến bay bị hãng hủy (DEMO_CANCEL) + PNR/Vé + Yêu cầu hoàn 100% chờ duyệt hàng loạt
IF NOT EXISTS (SELECT 1 FROM dbo.ChuyenBay WHERE MaChuyenBay = 'DEMO_CANCEL') AND @TuyenSgnHan IS NOT NULL AND @MayBay2 IS NOT NULL
BEGIN
    INSERT INTO dbo.ChuyenBay (MaChuyenBay, MaTuyenBay, MaMayBay, NgayGioBay, NgayGioDenDK, ThoiGianBay, GiaVeCoBan, SoGheTrong, TrangThai, LyDoHoanHuy)
    VALUES ('DEMO_CANCEL', @TuyenSgnHan, @MayBay2,
            DATEADD(HOUR, 9, CAST(DATEADD(DAY, 12, CAST(GETDATE() AS date)) AS datetime)),
            DATEADD(HOUR, 11, CAST(DATEADD(DAY, 12, CAST(GETDATE() AS date)) AS datetime)),
            120, 1300000, 44, N'Đã hủy', N'Hãng huỷ chuyến DEMO_CANCEL: Điều chỉnh kế hoạch khai thác');
END

IF NOT EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = 'PNRDM_CANC') AND EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = 'KH00001')
BEGIN
    INSERT INTO dbo.PhieuDatCho (MaDatCho, MaKH, NgayDat, HanThanhToan, LoaiHanhTrinh, TongTienGoc, TienGiam, TongTienSauGiam, TrangThai, NguoiLienHe, SDTLienHe, EmailLienHe)
    VALUES ('PNRDM_CANC', 'KH00001', DATEADD(DAY, -2, GETDATE()), DATEADD(MINUTE, 15, DATEADD(DAY, -2, GETDATE())), 'MOT_CHIEU', 1520000, 0, 1520000, N'Đã hủy', N'Lê Duyên An', '0901234567', 'duyenan@gmail.com');
END

IF NOT EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaVe = 'PNRDM_CANC-01') AND @Ghe3 IS NOT NULL
BEGIN
    INSERT INTO dbo.VeMayBay (MaVe, MaDatCho, MaChuyenBay, MaGhe, MaHangGhe, TenHanhKhach, LoaiHanhKhach, LoaiGiayTo, SoGiayTo, GiaVe, TrangThai, HuongBay, ThuTuChang)
    VALUES ('PNRDM_CANC-01', 'PNRDM_CANC', 'DEMO_CANCEL', @Ghe3, 'ECO', N'Lê Duyên An', N'Người lớn', N'CCCD', '079099001122', 1520000, N'Đã hủy', 'DI', 1);
END

IF NOT EXISTS (SELECT 1 FROM dbo.YeuCauHuyDoiVe WHERE MaVe = 'PNRDM_CANC-01' AND DoSuCoChuyenBay = 1)
BEGIN
    INSERT INTO dbo.YeuCauHuyDoiVe (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, DoSuCoChuyenBay, PhanTramHoan, SoTienGoc, PhiPhat, SoTienHoan, TrangThai, MaNVXuLy, GhiChu)
    VALUES ('PNRDM_CANC-01', N'Hủy vé', DATEADD(HOUR, -3, GETDATE()), N'Hãng huỷ chuyến DEMO_CANCEL', 1, 100, 1520000, 0, 1520000, N'Chờ tiếp nhận', 'NV001', N'[HÃNG HỦY CHUYẾN] Tự động tạo yêu cầu hoàn 100%');
END

-- 3. PNR hủy một phần (Còn 1/2 vé hiệu lực + 1 vé đã hoàn tiền) cho KH00001
IF NOT EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = 'PNRDM_PART') AND EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = 'KH00001')
BEGIN
    INSERT INTO dbo.PhieuDatCho (MaDatCho, MaKH, NgayDat, HanThanhToan, LoaiHanhTrinh, TongTienGoc, TienGiam, TongTienSauGiam, TrangThai, NguoiLienHe, SDTLienHe, EmailLienHe)
    VALUES ('PNRDM_PART', 'KH00001', DATEADD(DAY, -1, GETDATE()), DATEADD(MINUTE, 15, DATEADD(DAY, -1, GETDATE())), 'MOT_CHIEU', 1670000, 0, 1670000, N'Đã thanh toán', N'Lê Duyên An', '0901234567', 'duyenan@gmail.com');
END

IF NOT EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaVe = 'PNRDM_PART-01') AND @Ghe1 IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ChuyenBay WHERE MaChuyenBay = 'DEMO_FULL1')
BEGIN
    INSERT INTO dbo.VeMayBay (MaVe, MaDatCho, MaChuyenBay, MaGhe, MaHangGhe, TenHanhKhach, LoaiHanhKhach, LoaiGiayTo, SoGiayTo, GiaVe, TrangThai, HuongBay, ThuTuChang)
    VALUES ('PNRDM_PART-01', 'PNRDM_PART', 'DEMO_FULL1', @Ghe1, 'ECO', N'Lê Duyên An', N'Người lớn', N'CCCD', '079099001122', 1670000, N'Đã xuất vé', 'DI', 1);
END

IF NOT EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaVe = 'PNRDM_PART-02') AND @Ghe2 IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ChuyenBay WHERE MaChuyenBay = 'DEMO_FULL1')
BEGIN
    INSERT INTO dbo.VeMayBay (MaVe, MaDatCho, MaChuyenBay, MaGhe, MaHangGhe, TenHanhKhach, LoaiHanhKhach, LoaiGiayTo, SoGiayTo, GiaVe, TrangThai, HuongBay, ThuTuChang)
    VALUES ('PNRDM_PART-02', 'PNRDM_PART', 'DEMO_FULL1', @Ghe2, 'ECO', N'Trần Gia Huy', N'Người lớn', N'CCCD', '079099005566', 1670000, N'Đã hủy', 'DI', 1);
END

DECLARE @YcPartId int = (SELECT TOP 1 MaYeuCau FROM dbo.YeuCauHuyDoiVe WHERE MaVe = 'PNRDM_PART-02');
IF @YcPartId IS NULL AND EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaVe = 'PNRDM_PART-02')
BEGIN
    INSERT INTO dbo.YeuCauHuyDoiVe (MaVe, LoaiYeuCau, NgayYeuCau, LyDo, TaiKhoanNhanHoan, DoSuCoChuyenBay, PhanTramHoan, SoTienGoc, PhiPhat, SoTienHoan, TrangThai, MaNVXuLy, MaNVDuyet, NgayDuyet, NgayXuLy)
    VALUES ('PNRDM_PART-02', N'Hủy vé', DATEADD(HOUR, -12, GETDATE()), N'Thay đổi lịch công tác (mẫu hủy 1 phần)', N'MB Bank 0901234567', 0, 80, 1670000, 334000, 1336000, N'Đã hoàn tất', 'NV004', 'NV004', DATEADD(HOUR, -10, GETDATE()), DATEADD(HOUR, -8, GETDATE()));
    SET @YcPartId = SCOPE_IDENTITY();
END

IF @YcPartId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.HoanTien WHERE MaYeuCau = @YcPartId)
BEGIN
    INSERT INTO dbo.HoanTien (MaYeuCau, MaDatCho, MaVe, SoTienHoan, PhuongThucHoan, TaiKhoanNhan, TrangThai, MaNVChi, MaGiaoDichChi, NgayTao, NgayChi, GhiChu)
    VALUES (@YcPartId, 'PNRDM_PART', 'PNRDM_PART-02', 1336000, N'Chuyển khoản ngân hàng', N'MB Bank 0901234567', N'Đã chi', 'NV002', 'REF_DEMO_PART02', DATEADD(HOUR, -10, GETDATE()), DATEADD(HOUR, -8, GETDATE()), N'Chi hoàn mẫu hủy 1 phần');
END

-- Giữ lại đúng số ghế trống = 2 cho DEMO_FULL1
UPDATE dbo.ChuyenBay SET SoGheTrong = 2 WHERE MaChuyenBay = 'DEMO_FULL1';

-- 4. Yêu cầu sửa thông tin vé (2 trạng thái: Chờ tiếp nhận & Đã duyệt & cập nhật)
IF NOT EXISTS (SELECT 1 FROM dbo.YeuCauSuaThongTin WHERE MaDatCho = 'PNRDM_PART' AND LoaiSua = N'Sửa họ tên')
   AND EXISTS (SELECT 1 FROM dbo.VeMayBay WHERE MaVe = 'PNRDM_PART-01')
BEGIN
    INSERT INTO dbo.YeuCauSuaThongTin (MaVe, MaDatCho, MaKH, LoaiSua, GiaTriCu, GiaTriMoi, LyDo, TrangThai, MaNVXuLy, NgayYeuCau)
    VALUES ('PNRDM_PART-01', 'PNRDM_PART', 'KH00001', N'Sửa họ tên', N'Lê Duyên An', N'Lê Duyên Anh', N'Sửa sai 1 ký tự tên theo CCCD', N'Chờ tiếp nhận', 'NV004', DATEADD(HOUR, -2, GETDATE()));
END

IF NOT EXISTS (SELECT 1 FROM dbo.YeuCauSuaThongTin WHERE MaDatCho = 'PNR00001' AND LoaiSua = N'Sửa liên hệ đơn')
   AND EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = 'PNR00001')
BEGIN
    INSERT INTO dbo.YeuCauSuaThongTin (MaVe, MaDatCho, MaKH, LoaiSua, GiaTriCu, GiaTriMoi, LyDo, TrangThai, MaNVXuLy, NgayYeuCau, NgayXuLy, GhiChuXuLy)
    VALUES (NULL, 'PNR00001', 'KH00001', N'Sửa liên hệ đơn', N'0901234567', N'0909888777', N'Cập nhật số điện thoại nhận thông báo', N'Đã duyệt & cập nhật', 'NV004', DATEADD(DAY, -3, GETDATE()), DATEADD(DAY, -2, GETDATE()), N'Đã đối chiếu CCCD hợp lệ');
END

-- 5. Khuyến mãi đã tắt (TrangThai = 0)
IF NOT EXISTS (SELECT 1 FROM dbo.KhuyenMai WHERE MaKM = 'DEMO_OFF26')
BEGIN
    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, SoLuong, GioiHanMoiKhach, NgayBatDau, NgayKetThuc, TrangThai, MoTa)
    VALUES ('DEMO_OFF26', N'Ưu đãi tạm ngưng (Mẫu đã tắt)', 'PHAN_TRAM', 15, 0, 200000, 500000, 100, 1, DATEADD(DAY, -30, GETDATE()), DATEADD(DAY, 30, GETDATE()), 0, N'Chương trình mẫu ở trạng thái đã tắt để demo quản trị khuyến mãi.');
END

-- 6. Doanh thu trải đều 5 tháng trước (cộng tháng hiện tại = 6 tháng cho biểu đồ báo cáo)
DECLARE @m int = 1;
WHILE @m <= 5
BEGIN
    DECLARE @pCode varchar(15) = 'PNRDM_M' + CAST(@m AS varchar(2));
    DECLARE @hCode varchar(15) = 'HDDM_M' + CAST(@m AS varchar(2));
    DECLARE @dtPast datetime = DATEADD(MONTH, -@m, GETDATE());
    DECLARE @amt money = 2200000 + (@m * 450000);

    IF NOT EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = @pCode) AND EXISTS (SELECT 1 FROM dbo.KhachHang WHERE MaKH = 'KH00002')
    BEGIN
        INSERT INTO dbo.PhieuDatCho (MaDatCho, MaKH, NgayDat, HanThanhToan, LoaiHanhTrinh, TongTienGoc, TienGiam, TongTienSauGiam, TrangThai, NguoiLienHe, SDTLienHe, EmailLienHe)
        VALUES (@pCode, 'KH00002', @dtPast, DATEADD(MINUTE, 15, @dtPast), 'MOT_CHIEU', @amt, 0, @amt, N'Đã thanh toán', N'Trần Ngọc Như', '0902345678', 'ngocnhu@gmail.com');
    END

    IF NOT EXISTS (SELECT 1 FROM dbo.HoaDon WHERE MaHD = @hCode) AND EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaDatCho = @pCode)
    BEGIN
        INSERT INTO dbo.HoaDon (MaHD, MaDatCho, MaNV, NgayLap, TienVe, TienDichVu, TongTien, PhuongThuc, MaGiaoDichNganHang, NgayThanhToan, TrangThai, DaXuatHoaDon, LoaiHoaDonVAT)
        VALUES (@hCode, @pCode, 'NV002', @dtPast, @amt, 0, @amt, N'VietQR', 'DEMO_M' + CAST(@m AS varchar(2)), @dtPast, N'Đã thanh toán', 1, N'Cá nhân');
    END

    SET @m = @m + 1;
END
GO
PRINT N'=== Seed_DemoBoSung.sql HOAN TAT (IDEMPOTENT) ===';
GO
