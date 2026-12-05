-- ====================================================================================================
-- MIGRATION V3_007 (WS8): NẠP DỮ LIỆU MẪU V3 ĐẦY ĐỦ 6 VAI TRÒ, 55 KHÁCH, CHAT, 30+ YÊU CẦU, 10 SỰ CỐ, TIMELINE, AUDIT
-- Idempotent: Có thể chạy lặp lại nhiều lần không lỗi và không nhân đôi dữ liệu
-- ====================================================================================================
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE QL_DatVeMayBay;
GO

DECLARE @SeedPwd varchar(255) = 'PBKDF2$100000$U2t5Vk5BaXJTZWVkU2FsdA==$BjWNFuGa3Nz4jy9WtKiIWKuIp8nqlHvOCWe4VVo9TqY=';

-- 1. BỔ SUNG NHÂN SỰ CHO ĐỦ 6 VAI TRÒ (MỖI VAI TRÒ >= 2 NGƯỜI, CÓ TRƯỞNG NHÓM & CA LÀM VIỆC)
IF NOT EXISTS (SELECT 1 FROM dbo.NhanVien WHERE MaNV = 'NV011')
    INSERT INTO dbo.NhanVien (MaNV, TenNV, SDT, Email, ChucVu, Luong, TaiKhoan, MatKhau, RoleID, LaTruongNhom, CaLamViec, TrangThai)
    VALUES ('NV011', N'Nguyễn Hữu Vận Hành', '0901000011', 'vanhanh@airline.vn',   N'Trưởng phòng Điều hành Bay', 21000000, 'vanhanh',   @SeedPwd, 5, 1, N'Ca hành chính', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.NhanVien WHERE MaNV = 'NV012')
    INSERT INTO dbo.NhanVien (MaNV, TenNV, SDT, Email, ChucVu, Luong, TaiKhoan, MatKhau, RoleID, LaTruongNhom, CaLamViec, TrangThai)
    VALUES ('NV012', N'Trần Quốc Điều Độ',   '0901000012', 'vanhanh02@airline.vn', N'Chuyên viên Điều hành Bay',  17000000, 'vanhanh02', @SeedPwd, 5, 0, N'Ca chiều', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.NhanVien WHERE MaNV = 'NV013')
    INSERT INTO dbo.NhanVien (MaNV, TenNV, SDT, Email, ChucVu, Luong, TaiKhoan, MatKhau, RoleID, LaTruongNhom, CaLamViec, TrangThai)
    VALUES ('NV013', N'Lê Thị Sân Bay',      '0901000013', 'sanbay@airline.vn',    N'Trưởng ca Thủ tục Sân bay',  14500000, 'sanbay',    @SeedPwd, 6, 1, N'Ca sáng', 1);

IF NOT EXISTS (SELECT 1 FROM dbo.NhanVien WHERE MaNV = 'NV014')
    INSERT INTO dbo.NhanVien (MaNV, TenNV, SDT, Email, ChucVu, Luong, TaiKhoan, MatKhau, RoleID, LaTruongNhom, CaLamViec, TrangThai)
    VALUES ('NV014', N'Phạm Minh Cổng Bay',  '0901000014', 'sanbay02@airline.vn',  N'Nhân viên Thủ tục Sân bay',  11500000, 'sanbay02',  @SeedPwd, 6, 0, N'Ca chiều', 1);

UPDATE dbo.NhanVien SET CaLamViec = ISNULL(CaLamViec, CASE WHEN RoleID IN (1,5) THEN N'Ca hành chính' WHEN RIGHT(MaNV,1) IN ('1','2','3','4') THEN N'Ca sáng' ELSE N'Ca chiều' END);
GO

-- 2. MỞ RỘNG KHÁCH HÀNG LÊN 55 HỒ SƠ ĐỦ HẠNG THÀNH VIÊN SKYMILES (Thường / Bạc / Vàng / Bạch kim)
DECLARE @SeedPwd2 varchar(255) = 'PBKDF2$100000$U2t5Vk5BaXJTZWVkU2FsdA==$BjWNFuGa3Nz4jy9WtKiIWKuIp8nqlHvOCWe4VVo9TqY=';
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
       @SeedPwd2, N'Trung tâm ' + n.Tinh, N'Việt Nam',
       '07920100' + RIGHT('0000' + CAST(n.Idx AS varchar), 4),
       N'Việt Nam', n.Hang, n.Diem, 0
FROM @names n
WHERE NOT EXISTS (SELECT 1 FROM dbo.KhachHang kh WHERE kh.MaKH = 'KH' + RIGHT('00000' + CAST(n.Idx AS varchar), 5));

-- Nâng hạng & điểm mẫu cho các tài khoản demo chính (duyenan, dangkhoa, ngocnhu)
UPDATE dbo.KhachHang SET HangThanhVien = N'Vàng', TongDiem = 9600 WHERE MaKH = 'KH00001' AND TongDiem = 0;
UPDATE dbo.KhachHang SET HangThanhVien = N'Bạc', TongDiem = 3500 WHERE MaKH = 'KH00002' AND TongDiem = 0;
UPDATE dbo.KhachHang SET HangThanhVien = N'Bạch kim', TongDiem = 21500 WHERE MaKH = 'KH00003' AND TongDiem = 0;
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
        DECLARE @phat money = CASE WHEN @loai = N'Hủy vé' THEN @giaVe - @hoan ELSE 350000 END;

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
    ('HE_THONG', 'SEED_V3', N'Hệ thống khởi tạo V3', 'MIGRATION_V3_COMPLETE', 'Database', 'QL_DatVeMayBay', N'{"version":"3.0","roles":6}', '127.0.0.1');
END
GO

PRINT N'Migration V3_007 (Seed dữ liệu mẫu V3) hoàn tất thành công!';
GO
