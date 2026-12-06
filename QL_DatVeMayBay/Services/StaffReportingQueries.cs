using System.Data;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;

namespace QL_DatVeMayBay.Services
{
    internal static class StaffReportingQueries
    {
        public static (DataTable MyTasks, int DoneToday, int OverdueMine, double? AvgRating,
            Dictionary<string, object> RoleMetrics, DataTable? TeamTasks, DataTable? TeamMembers) LoadDashboard(string maNV, int roleId, bool isLead)
        {
            var tasks = DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 80 pc.*, ISNULL(nvG.TenNV, N'Hệ thống tự động') AS TenNVGiao,
                       DATEDIFF(MINUTE, GETDATE(), pc.HanXuLy) AS PhutConLai
                FROM dbo.PhanCongXuLy pc
                LEFT JOIN dbo.NhanVien nvG ON pc.MaNVPhanCong = nvG.MaNV
                WHERE pc.MaNVDuocGiao = @NV AND pc.TrangThai <> N'Chuyển giao'
                ORDER BY CASE WHEN pc.TrangThai = N'Quá hạn' THEN 0 WHEN pc.TrangThai = N'Đã giao' THEN 1 WHEN pc.TrangThai IN (N'Đã tiếp nhận', N'Đang xử lý') THEN 2 ELSE 3 END,
                         pc.HanXuLy ASC;",
                CommandType.Text, new SqlParameter("@NV", maNV));

            int done = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE MaNVDuocGiao = @NV AND TrangThai = N'Hoàn tất' AND CAST(NgayHoanTat AS date) = CAST(GETDATE() AS date);",
                CommandType.Text, new SqlParameter("@NV", maNV)));
            int overdue = Convert.ToInt32(DatabaseHelper.ExecuteScalar(
                "SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE MaNVDuocGiao = @NV AND TrangThai = N'Quá hạn';",
                CommandType.Text, new SqlParameter("@NV", maNV)));
            object? avgObj = DatabaseHelper.ExecuteScalar(
                "SELECT AVG(CAST(DanhGiaSao AS float)) FROM dbo.YeuCauHuyDoiVe WHERE (MaNVXuLy = @NV OR MaNVDuyet = @NV) AND DanhGiaSao IS NOT NULL;",
                CommandType.Text, new SqlParameter("@NV", maNV));
            double? rating = (avgObj == null || avgObj == DBNull.Value) ? (double?)null : Convert.ToDouble(avgObj);

            // WS-E: Chỉ số ưu tiên "Hôm nay tôi phải làm gì?" theo từng vai trò (1..6)
            var m = new Dictionary<string, object>();
            if (roleId == 1) // Ban Giám Đốc
            {
                m["DoanhThuThang"] = Convert.ToDecimal(DatabaseHelper.ExecuteScalar("SELECT ISNULL(SUM(TongTien), 0) FROM dbo.HoaDon WHERE MONTH(NgayThanhToan)=MONTH(GETDATE()) AND YEAR(NgayThanhToan)=YEAR(GETDATE());"));
                m["QuaHanToanHeThong"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhanCongXuLy WHERE TrangThai = N'Quá hạn';"));
                m["ChoDuyetNgoaiLe"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe WHERE TrangThai = N'Chờ duyệt';"));
                m["EmailLoi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.HangDoiEmail WHERE TrangThai = N'Lỗi';"));
                m["TaiKhoanKhoa"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.KhachHang WHERE TrangThaiKhoa = 1 OR (KhoaDenLuc IS NOT NULL AND KhoaDenLuc > GETDATE());"));
                m["DeNghiCapQuyen"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ThongBao WHERE LoaiThongBao = 'YEU_CAU_CAP_QUYEN' AND DaDoc = 0;"));
            }
            else if (roleId == 2) // Thu ngân
            {
                m["CKChoDuyet"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.GiaoDichThanhToan WHERE TrangThai = N'Chờ duyệt';"));
                m["HoanTienChoChi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.HoanTien WHERE TrangThai = N'Chờ chi';"));
                object? caMo = DatabaseHelper.ExecuteScalar("SELECT TOP 1 MaKetCa FROM dbo.KetCaThuNgan WHERE MaNV = @NV AND TrangThai = N'Đang mở ca' ORDER BY MaKetCa DESC;", CommandType.Text, new SqlParameter("@NV", maNV));
                m["MaCaDangMo"] = (caMo == null || caMo == DBNull.Value) ? 0 : Convert.ToInt32(caMo);
            }
            else if (roleId == 3) // Bán vé
            {
                m["VeQuayHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' AND CAST(NgayDat AS date) = CAST(GETDATE() AS date);"));
                m["TongThuQuayHomNay"] = Convert.ToDecimal(DatabaseHelper.ExecuteScalar("SELECT ISNULL(SUM(TongTienSauGiam), 0) FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' AND CAST(NgayDat AS date) = CAST(GETDATE() AS date);"));
                m["PnrQuayGanNhat"] = DatabaseHelper.ExecuteScalar("SELECT TOP 1 MaDatCho FROM dbo.PhieuDatCho WHERE KenhDat = N'QUẦY' ORDER BY NgayDat DESC;")?.ToString() ?? "";
            }
            else if (roleId == 4) // CSKH
            {
                m["YeuCauChoXuLy"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauHuyDoiVe WHERE TrangThai IN (N'Chờ tiếp nhận', N'Đã tiếp nhận', N'Đang thẩm định', N'Chờ duyệt');"));
                m["ChatChuaTraLoi"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.PhongChat WHERE TrangThai IN (N'Chờ tiếp nhận', N'Đang hỗ trợ');"));
                m["SuaThongTinCho"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.YeuCauSuaThongTin WHERE TrangThai = N'Chờ duyệt';"));
            }
            else if (roleId == 5) // Quản lý Vận hành
            {
                m["ChuyenBayHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE CAST(NgayGioBay AS date) = CAST(GETDATE() AS date);"));
                m["SuCoDangMo"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.SuCoChuyenBay WHERE TrangThai <> N'Đã đóng';"));
                m["ChuyenHoanHuy"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE TrangThai IN (N'Hoãn chuyến', N'Đã hủy');"));
            }
            else if (roleId == 6) // Nhân viên Sân bay
            {
                m["ChuyenSapBay6h"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.ChuyenBay WHERE NgayGioBay BETWEEN DATEADD(HOUR, -1, GETDATE()) AND DATEADD(HOUR, 6, GETDATE());"));
                m["VeDaCheckInHomNay"] = Convert.ToInt32(DatabaseHelper.ExecuteScalar("SELECT COUNT(*) FROM dbo.VeMayBay WHERE TrangThai = N'Đã Check-in' AND CAST(ISNULL(NgayCheckIn, GETDATE()) AS date) = CAST(GETDATE() AS date);"));
            }

            DataTable? teamTasks = null, teamMembers = null;
            if (isLead)
            {
                teamTasks = DatabaseHelper.ExecuteQuery(@"
                    SELECT TOP 100 pc.*, ISNULL(nvN.TenNV, N'Chưa giao') AS TenNVNhan, nvN.RoleID,
                           DATEDIFF(MINUTE, GETDATE(), pc.HanXuLy) AS PhutConLai
                    FROM dbo.PhanCongXuLy pc
                    LEFT JOIN dbo.NhanVien nvN ON pc.MaNVDuocGiao = nvN.MaNV
                    WHERE pc.TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Chờ khách bổ sung', N'Quá hạn')
                      AND (@Role = 1 OR @Role = 5 OR nvN.RoleID = @Role)
                    ORDER BY CASE WHEN pc.TrangThai = N'Quá hạn' THEN 0 ELSE 1 END, pc.HanXuLy ASC;",
                    CommandType.Text, new SqlParameter("@Role", roleId));

                teamMembers = DatabaseHelper.ExecuteQuery(@"
                    SELECT nv.MaNV, nv.TenNV, vt.TenRole
                    FROM dbo.NhanVien nv JOIN dbo.VaiTro vt ON nv.RoleID = vt.RoleID
                    WHERE nv.TrangThai = 1 AND (@Role = 1 OR @Role = 5 OR nv.RoleID = @Role)
                    ORDER BY nv.RoleID, nv.TenNV;",
                    CommandType.Text, new SqlParameter("@Role", roleId));
            }
            return (tasks, done, overdue, rating, m, teamTasks, teamMembers);
        }

        public static DataTable GetRequestDetails(int id) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.SoGiayTo, v.LoaiGiayTo, v.MaChuyenBay, v.NgayGioBay,
                       v.MaSanBayDi, v.MaSanBayDen, v.SoGhe, v.TenHangGhe, v.TrangThaiVe,
                       kh.MaKH, kh.TenKH, kh.SDT, kh.Email, kh.HangThanhVien,
                       ISNULL(nvTN.TenNV, N'—') AS TenNVTiepNhan,
                       ISNULL(nvXL.TenNV, N'Chưa giao') AS TenNVXuLy,
                       ISNULL(nvD.TenNV, N'—') AS TenNVDuyet
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                JOIN dbo.KhachHang kh ON pdc.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nvTN ON yc.MaNVTiepNhan = nvTN.MaNV
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                WHERE yc.MaYeuCau = @Id;",
                CommandType.Text, new SqlParameter("@Id", id));

        public static DataTable GetRefund(int id) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT ht.*, ISNULL(nv.TenNV, N'Chưa chi') AS TenNVChi
                FROM dbo.HoanTien ht LEFT JOIN dbo.NhanVien nv ON ht.MaNVChi = nv.MaNV
                WHERE ht.MaYeuCau = @Id;", CommandType.Text, new SqlParameter("@Id", id));

        public static DataTable GetSupportStaff() =>
            DatabaseHelper.ExecuteQuery("SELECT MaNV, TenNV FROM dbo.NhanVien WHERE TrangThai = 1 AND RoleID IN (1, 4, 5) ORDER BY TenNV;");

        public static DataTable GetRequestDocument(int id) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT yc.*, v.MaDatCho, v.TenHanhKhach, v.MaChuyenBay, v.NgayGioBay, v.MaSanBayDi, v.MaSanBayDen, v.SoGhe,
                       ISNULL(nvTN.TenNV + N' (' + yc.MaNVTiepNhan + N')', ISNULL(nvXL.TenNV + N' (' + yc.MaNVXuLy + N')', N'Chưa tiếp nhận')) AS NguoiTiepNhan,
                       ISNULL(nvD.TenNV + N' (' + yc.MaNVDuyet + N')', N'Chờ phê duyệt') AS NguoiDuyet,
                       ISNULL(nvChi.TenNV + N' (' + ht.MaNVChi + N')', N'Chưa chi hoàn') AS ThuNganChi,
                       ht.MaGiaoDichChi, ht.NgayChi
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.vw_ChiTietVeVaHanhKhach v ON yc.MaVe = v.MaVe
                LEFT JOIN dbo.NhanVien nvTN ON yc.MaNVTiepNhan = nvTN.MaNV
                LEFT JOIN dbo.NhanVien nvXL ON yc.MaNVXuLy = nvXL.MaNV
                LEFT JOIN dbo.NhanVien nvD  ON yc.MaNVDuyet = nvD.MaNV
                LEFT JOIN dbo.HoanTien ht   ON ht.MaYeuCau = yc.MaYeuCau
                LEFT JOIN dbo.NhanVien nvChi ON ht.MaNVChi = nvChi.MaNV
                WHERE yc.MaYeuCau = @Id;", CommandType.Text, new SqlParameter("@Id", id));

        public static DataTable GetSalesFlights() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 60 MaChuyenBay, MaTuyenBay, MaSanBayDi, MaSanBayDen, NgayGioBay, GiaVeCoBan, SoGheTrong
                FROM dbo.vw_DanhSachChuyenBayChiTiet
                WHERE TrangThaiChuyenBay = N'Đang mở bán' AND SoGheTrong > 0 AND NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                ORDER BY NgayGioBay ASC;");

        public static DataTable GetCounterSales() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 30 pdc.MaDatCho, pdc.NgayDat, pdc.NguoiLienHe, pdc.SDTLienHe, pdc.TongTienSauGiam, pdc.TrangThai, pdc.MaNV_TaoDon,
                       ISNULL(nv.TenNV, N'Online') AS TenNVBan
                FROM dbo.PhieuDatCho pdc
                LEFT JOIN dbo.NhanVien nv ON pdc.MaNV_TaoDon = nv.MaNV
                WHERE pdc.KenhDat = N'QUẦY'
                ORDER BY pdc.NgayDat DESC;");

        public static DataTable GetSalesByStaff() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT nv.MaNV, nv.TenNV, COUNT(pdc.MaDatCho) AS SoDon, ISNULL(SUM(pdc.TongTienSauGiam), 0) AS DoanhSo
                FROM dbo.NhanVien nv
                LEFT JOIN dbo.PhieuDatCho pdc ON pdc.MaNV_TaoDon = nv.MaNV AND pdc.TrangThai = N'Đã thanh toán'
                WHERE nv.RoleID = 3
                GROUP BY nv.MaNV, nv.TenNV;");

        public static DataTable GetCashReceipt(string maDatCho) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT pdc.*, hd.MaHD, hd.TongTien, hd.PhuongThuc, hd.NgayThanhToan,
                       ISNULL(nv.TenNV + N' (' + pdc.MaNV_TaoDon + N')', N'Nhân viên Bán vé') AS NguoiThu
                FROM dbo.PhieuDatCho pdc
                LEFT JOIN dbo.HoaDon hd ON pdc.MaDatCho = hd.MaDatCho
                LEFT JOIN dbo.NhanVien nv ON pdc.MaNV_TaoDon = nv.MaNV
                WHERE pdc.MaDatCho = @PNR;", CommandType.Text, new SqlParameter("@PNR", maDatCho));

        public static DataTable GetShifts() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 40 kc.*, nv.TenNV, ISNULL(nvX.TenNV, N'Chưa xác nhận') AS TenNguoiXacNhan
                FROM dbo.KetCaThuNgan kc
                JOIN dbo.NhanVien nv ON kc.MaNV = nv.MaNV
                LEFT JOIN dbo.NhanVien nvX ON kc.NguoiXacNhan = nvX.MaNV
                ORDER BY kc.GioMoCa DESC;");

        public static DataTable GetShiftSummary(int id) =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT kc.*, nv.TenNV, ISNULL(nvX.TenNV + N' (' + kc.NguoiXacNhan + N')', N'Chờ xác nhận') AS NguoiXacNhanTen
                FROM dbo.KetCaThuNgan kc
                JOIN dbo.NhanVien nv ON kc.MaNV = nv.MaNV
                LEFT JOIN dbo.NhanVien nvX ON kc.NguoiXacNhan = nvX.MaNV
                WHERE kc.MaKetCa = @Id;", CommandType.Text, new SqlParameter("@Id", id));

        public static DataTable GetAirportFlights() =>
            DatabaseHelper.ExecuteQuery(@"
                SELECT TOP 50 MaChuyenBay, MaTuyenBay, NgayGioBay, CongRaTau, QuayCheckIn, TrangThai
                FROM dbo.ChuyenBay
                WHERE NgayGioBay >= DATEADD(HOUR, -3, GETDATE()) AND NgayGioBay <= DATEADD(DAY, 7, GETDATE())
                ORDER BY NgayGioBay ASC;");

        public static DataTable SearchAirportPassengers(string? maChuyenBay, string? tuKhoa) =>
            DatabaseHelper.ExecuteQuery(@"
                    SELECT v.*, vm.HanhLyKyGuiThucTeKg, vm.PhiQuaCuoc, ISNULL(nv.TenNV, N'Online') AS TenNVCheckIn
                    FROM dbo.vw_ChiTietVeVaHanhKhach v
                    JOIN dbo.VeMayBay vm ON v.MaVe = vm.MaVe
                    LEFT JOIN dbo.NhanVien nv ON vm.MaNV_CheckIn = nv.MaNV
                    WHERE (@CB IS NULL OR @CB = '' OR v.MaChuyenBay = @CB)
                      AND (@TK IS NULL OR @TK = '' OR v.MaDatCho LIKE '%' + @TK + '%' OR v.MaVe LIKE '%' + @TK + '%' OR v.TenHanhKhach LIKE N'%' + @TK + N'%' OR v.SoGiayTo LIKE '%' + @TK + '%')
                    ORDER BY v.TrangThaiVe, v.SoGhe;",
                    CommandType.Text,
                    new SqlParameter("@CB", string.IsNullOrWhiteSpace(maChuyenBay) ? DBNull.Value : maChuyenBay.Trim().ToUpperInvariant()),
                    new SqlParameter("@TK", string.IsNullOrWhiteSpace(tuKhoa) ? DBNull.Value : tuKhoa.Trim()));

        public static int ToggleStaff(string maNV) =>
            DatabaseHelper.ExecuteNonQuery("UPDATE NhanVien SET TrangThai = CASE WHEN TrangThai = 1 THEN 0 ELSE 1 END WHERE MaNV = @MaNV",
                CommandType.Text, new SqlParameter("@MaNV", maNV));

        public static DataTable GetRoles() =>
            DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.VaiTro ORDER BY RoleID;");

        public static int ToggleCustomerLock(string maKH, string? lyDoKhoa) =>
            DatabaseHelper.ExecuteNonQuery(@"
                UPDATE dbo.KhachHang
                SET TrangThaiKhoa = CASE WHEN TrangThaiKhoa = 1 THEN 0 ELSE 1 END,
                    LyDoKhoa = CASE WHEN TrangThaiKhoa = 0 THEN @LyDo ELSE NULL END,
                    KhoaDenLuc = NULL, SoLanSaiMatKhau = 0
                WHERE MaKH = @Ma;",
                CommandType.Text,
                new SqlParameter("@LyDo", string.IsNullOrWhiteSpace(lyDoKhoa) ? "Khóa bởi Ban Giám Đốc" : lyDoKhoa.Trim()),
                new SqlParameter("@Ma", maKH));

        public static async Task<string> SaveStaffAsync(string _connStr, bool create, string? maNV, string tenNV,
            string taiKhoan, string? email, string? sdt, string? chucVu, decimal luong, int roleID, bool laTruongNhom,
            string? caLamViec, string? matKhauMoi)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction(IsolationLevel.Serializable);
            const string statement = """
                IF NOT EXISTS (SELECT 1 FROM dbo.VaiTro WHERE RoleID=@Role)
                    THROW 51150,N'Vai trò không tồn tại.',1;
                IF EXISTS (SELECT 1 FROM dbo.NhanVien WHERE TaiKhoan=@TK AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51151,N'Tài khoản đã được sử dụng.',1;
                IF @Email IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.NhanVien WHERE Email=@Email AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51152,N'Email đã được sử dụng.',1;
                IF @SDT IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.NhanVien WHERE SDT=@SDT AND (@Ma IS NULL OR MaNV<>@Ma))
                    THROW 51153,N'Số điện thoại đã được sử dụng.',1;

                IF @Ma IS NULL
                BEGIN
                    DECLARE @Next int;
                    SELECT @Next=ISNULL(MAX(TRY_CONVERT(int,SUBSTRING(MaNV,3,8))),0)+1 FROM dbo.NhanVien WITH (UPDLOCK,HOLDLOCK);
                    SET @Ma = 'NV'+CASE WHEN @Next<1000 THEN RIGHT('000'+CONVERT(varchar(8),@Next),3) ELSE CONVERT(varchar(8),@Next) END;
                    INSERT dbo.NhanVien (MaNV,TenNV,SDT,Email,ChucVu,Luong,TaiKhoan,MatKhau,RoleID,LaTruongNhom,CaLamViec)
                    VALUES (@Ma,@Ten,@SDT,@Email,@CV,@Luong,@TK,@Pwd,@Role,@Lead,@Ca);
                END
                ELSE
                BEGIN
                    UPDATE dbo.NhanVien SET TenNV=@Ten, SDT=@SDT, Email=@Email, ChucVu=@CV, Luong=@Luong,
                       TaiKhoan=@TK, RoleID=@Role, LaTruongNhom=@Lead, CaLamViec=@Ca, MatKhau=COALESCE(@Pwd,MatKhau)
                    WHERE MaNV=@Ma;
                    IF @@ROWCOUNT=0 THROW 51154,N'Không tìm thấy hồ sơ nhân sự.',1;
                END;
                SELECT @Ma;
                """;
            using var cmd = new SqlCommand(statement, conn, tx);
            cmd.Parameters.Add("@Ma", SqlDbType.VarChar, 10).Value = create ? DBNull.Value : maNV!;
            cmd.Parameters.AddWithValue("@Ten", tenNV);
            cmd.Parameters.AddWithValue("@TK", taiKhoan);
            cmd.Parameters.AddWithValue("@Role", roleID);
            cmd.Parameters.AddWithValue("@Lead", laTruongNhom);
            cmd.Parameters.Add("@Luong", SqlDbType.Money).Value = luong;
            cmd.Parameters.Add("@Email", SqlDbType.VarChar, 100).Value = (object?)email ?? DBNull.Value;
            cmd.Parameters.Add("@SDT", SqlDbType.VarChar, 15).Value = (object?)sdt ?? DBNull.Value;
            cmd.Parameters.Add("@CV", SqlDbType.NVarChar, 50).Value = string.IsNullOrWhiteSpace(chucVu) ? DBNull.Value : chucVu.Trim();
            cmd.Parameters.Add("@Ca", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(caLamViec) ? DBNull.Value : caLamViec.Trim();
            cmd.Parameters.Add("@Pwd", SqlDbType.VarChar, 255).Value = string.IsNullOrWhiteSpace(matKhauMoi)
                ? DBNull.Value : PasswordHasherService.HashPassword(matKhauMoi);
            string id = (string)(await cmd.ExecuteScalarAsync())!;
            tx.Commit();
            return id;
        }
    }
}
