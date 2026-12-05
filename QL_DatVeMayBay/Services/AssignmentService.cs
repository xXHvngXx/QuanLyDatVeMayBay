using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;

namespace QL_DatVeMayBay.Services
{
    public record AssignmentResult(int MaPhanCong, string? MaNVDuocGiao, string? TenNVDuocGiao, DateTime HanXuLy);

    public interface IAssignmentService
    {
        Task<AssignmentResult> PhanCongTuDongAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            int targetRoleId,
            string tieuDeThongBao,
            string noiDungThongBao,
            string duongDanXuLy,
            int? slaMinutesOverride = null,
            string? maNVPhanCong = null,
            bool chiTruongNhom = false);

        Task<AssignmentResult> GiaoLaiThuCongAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string maNVMoi,
            string maNVPhanCong,
            string tenNVPhanCong,
            string? lyDo,
            string duongDanXuLy,
            string? ipAddress = null);

        Task CapNhatTrangThaiAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string trangThaiMoi,
            string? maNVThucHien = null,
            string? ghiChu = null);
    }

    public class AssignmentService : IAssignmentService
    {
        private readonly string _connStr;
        private readonly INotificationService _notification;
        private readonly ITimelineService _timeline;
        private readonly IAuditService _audit;

        public AssignmentService(
            IConfiguration config,
            INotificationService notification,
            ITimelineService timeline,
            IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _notification = notification;
            _timeline = timeline;
            _audit = audit;
        }

        public async Task<AssignmentResult> PhanCongTuDongAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            int targetRoleId,
            string tieuDeThongBao,
            string noiDungThongBao,
            string duongDanXuLy,
            int? slaMinutesOverride = null,
            string? maNVPhanCong = null,
            bool chiTruongNhom = false)
        {
            int slaPhut = slaMinutesOverride ?? DefaultSlaMinutes(loaiDoiTuong);
            DateTime hanXuLy = DateTime.Now.AddMinutes(slaPhut);

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            // Lấy danh sách ứng viên cùng vai trò + số việc đang mở
            string sqlCandidates = @"
                SELECT nv.MaNV, nv.TenNV,
                       (SELECT COUNT(*) FROM dbo.PhanCongXuLy pc
                        WHERE pc.MaNVDuocGiao = nv.MaNV
                          AND pc.TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Chờ khách bổ sung', N'Quá hạn')) AS OpenTasks
                FROM dbo.NhanVien nv
                WHERE nv.TrangThai = 1
                  AND (@ChiTruongNhom = 0 AND nv.RoleID = @Role
                       OR @ChiTruongNhom = 1 AND nv.RoleID = @Role AND nv.LaTruongNhom = 1)
                ORDER BY OpenTasks ASC, nv.MaNV ASC;";
            var candidates = new List<(string MaNV, string TenNV, int OpenTasks)>();
            using (var cmd = new SqlCommand(sqlCandidates, conn))
            {
                cmd.Parameters.AddWithValue("@Role", targetRoleId);
                cmd.Parameters.AddWithValue("@ChiTruongNhom", chiTruongNhom ? 1 : 0);
                using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync())
                    candidates.Add((rd.GetString(0), rd.GetString(1), rd.GetInt32(2)));
            }

            // Fallback về Ban Giám Đốc nếu vai trò chưa có nhân viên hoạt động
            if (candidates.Count == 0)
            {
                using var cmdAdmin = new SqlCommand("SELECT TOP 1 MaNV, TenNV FROM dbo.NhanVien WHERE TrangThai = 1 AND RoleID = 1 ORDER BY MaNV;", conn);
                using var rd = await cmdAdmin.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                    candidates.Add((rd.GetString(0), rd.GetString(1), 0));
            }

            // Ưu tiên nhân viên đang online có ít việc nhất, nếu không có ai online thì lấy người ít việc nhất
            var onlineSet = NotificationHub.GetOnlineStaffIds().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var chosen = candidates
                .OrderByDescending(c => onlineSet.Contains(c.MaNV) ? 1 : 0)
                .ThenBy(c => c.OpenTasks)
                .ThenBy(c => c.MaNV)
                .FirstOrDefault();

            string? maNV = string.IsNullOrEmpty(chosen.MaNV) ? null : chosen.MaNV;
            string? tenNV = string.IsNullOrEmpty(chosen.TenNV) ? null : chosen.TenNV;

            // Đánh dấu phân công cũ (nếu có) thành Chuyển giao
            using (var cmdCloseOld = new SqlCommand(@"
                UPDATE dbo.PhanCongXuLy
                SET TrangThai = N'Chuyển giao'
                WHERE LoaiDoiTuong = @Loai AND MaDoiTuong = @Ma
                  AND TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Quá hạn');", conn))
            {
                cmdCloseOld.Parameters.AddWithValue("@Loai", loaiDoiTuong);
                cmdCloseOld.Parameters.AddWithValue("@Ma", maDoiTuong);
                await cmdCloseOld.ExecuteNonQueryAsync();
            }

            const string insertSql = @"
                INSERT INTO dbo.PhanCongXuLy (LoaiDoiTuong, MaDoiTuong, MaNVPhanCong, MaNVDuocGiao, NgayGiao, HanXuLy, TrangThai, GhiChu)
                OUTPUT INSERTED.MaPhanCong
                VALUES (@Loai, @Ma, @NVGiao, @NVNhan, GETDATE(), @Han, N'Đã giao', @GhiChu);";
            using var cmdIns = new SqlCommand(insertSql, conn);
            cmdIns.Parameters.AddWithValue("@Loai", loaiDoiTuong);
            cmdIns.Parameters.AddWithValue("@Ma", maDoiTuong);
            cmdIns.Parameters.AddWithValue("@NVGiao", (object?)maNVPhanCong ?? DBNull.Value);
            cmdIns.Parameters.AddWithValue("@NVNhan", (object?)maNV ?? DBNull.Value);
            cmdIns.Parameters.AddWithValue("@Han", hanXuLy);
            cmdIns.Parameters.AddWithValue("@GhiChu", $"Phân công tự động theo tải (SLA đến {hanXuLy:HH:mm dd/MM/yyyy})");
            int maPC = Convert.ToInt32(await cmdIns.ExecuteScalarAsync());

            if (!string.IsNullOrEmpty(maNV))
            {
                await _notification.GuiAsync(
                    "NV",
                    maNV,
                    $"PHAN_CONG_{loaiDoiTuong}",
                    tieuDeThongBao,
                    $"{noiDungThongBao} | Hạn xử lý (SLA): {hanXuLy:HH:mm dd/MM/yyyy}.",
                    duongDanXuLy,
                    maDoiTuong,
                    slaPhut <= 15 ? "Khẩn" : "Thông tin");

                await _timeline.AddAsync(
                    loaiDoiTuong,
                    maDoiTuong,
                    "HE_THONG",
                    maNVPhanCong,
                    "Hệ thống phân công SkyVN",
                    $"Phân công xử lý cho nhân viên {tenNV} ({maNV})",
                    "Đã giao",
                    $"Hạn SLA: {hanXuLy:HH:mm dd/MM/yyyy}",
                    congKhaiChoKhach: true);
            }

            return new AssignmentResult(maPC, maNV, tenNV, hanXuLy);
        }

        public async Task<AssignmentResult> GiaoLaiThuCongAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string maNVMoi,
            string maNVPhanCong,
            string tenNVPhanCong,
            string? lyDo,
            string duongDanXuLy,
            string? ipAddress = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            string? oldNV = null;
            DateTime hanXuLy = DateTime.Now.AddMinutes(DefaultSlaMinutes(loaiDoiTuong));
            using (var cmdOld = new SqlCommand(@"
                SELECT TOP 1 MaNVDuocGiao, HanXuLy
                FROM dbo.PhanCongXuLy
                WHERE LoaiDoiTuong = @Loai AND MaDoiTuong = @Ma
                ORDER BY MaPhanCong DESC;", conn))
            {
                cmdOld.Parameters.AddWithValue("@Loai", loaiDoiTuong);
                cmdOld.Parameters.AddWithValue("@Ma", maDoiTuong);
                using var rd = await cmdOld.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    oldNV = rd.IsDBNull(0) ? null : rd.GetString(0);
                    if (rd.GetDateTime(1) > DateTime.Now) hanXuLy = rd.GetDateTime(1);
                }
            }

            string tenNVMoi = maNVMoi;
            int roleNVMoi = 0;
            using (var cmdName = new SqlCommand("SELECT TenNV, RoleID FROM dbo.NhanVien WHERE MaNV = @Ma AND TrangThai = 1;", conn))
            {
                cmdName.Parameters.AddWithValue("@Ma", maNVMoi);
                using var rdN = await cmdName.ExecuteReaderAsync();
                if (!await rdN.ReadAsync()) throw new InvalidOperationException("Nhân viên được giao lại không tồn tại hoặc đã bị khóa.");
                tenNVMoi = rdN.GetString(0);
                roleNVMoi = rdN.GetInt32(1);
            }

            int? requiredRole = loaiDoiTuong.Trim().ToUpperInvariant() switch
            {
                "DUYET_CHUYEN_KHOAN" or "HOAN_TIEN" or "XUAT_VAT" => 2,
                "BAN_VE_QUAY" => 3,
                "HUY_DOI_VE" or "KHIEU_NAI" or "SUA_THONG_TIN" or "CHAT_HO_TRO" => 4,
                "SU_CO_CHUYEN_BAY" => 5,
                "CHECKIN_QUAY" => 6,
                _ => null
            };
            if (requiredRole.HasValue && roleNVMoi != requiredRole.Value)
                throw new InvalidOperationException($"Nhân viên {tenNVMoi} không thuộc đúng bộ phận nghiệp vụ để xử lý loại việc '{loaiDoiTuong}'.");

            using (var cmdUp = new SqlCommand(@"
                UPDATE dbo.PhanCongXuLy
                SET TrangThai = N'Chuyển giao', GhiChu = ISNULL(GhiChu, N'') + N' | Chuyển giao cho ' + @NVMoi
                WHERE LoaiDoiTuong = @Loai AND MaDoiTuong = @Ma
                  AND TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý', N'Chờ khách bổ sung', N'Quá hạn');", conn))
            {
                cmdUp.Parameters.AddWithValue("@NVMoi", maNVMoi);
                cmdUp.Parameters.AddWithValue("@Loai", loaiDoiTuong);
                cmdUp.Parameters.AddWithValue("@Ma", maDoiTuong);
                await cmdUp.ExecuteNonQueryAsync();
            }

            using var cmdIns = new SqlCommand(@"
                INSERT INTO dbo.PhanCongXuLy (LoaiDoiTuong, MaDoiTuong, MaNVPhanCong, MaNVDuocGiao, NgayGiao, HanXuLy, TrangThai, GhiChu)
                OUTPUT INSERTED.MaPhanCong
                VALUES (@Loai, @Ma, @NVGiao, @NVNhan, GETDATE(), @Han, N'Đã giao', @GhiChu);", conn);
            cmdIns.Parameters.AddWithValue("@Loai", loaiDoiTuong);
            cmdIns.Parameters.AddWithValue("@Ma", maDoiTuong);
            cmdIns.Parameters.AddWithValue("@NVGiao", maNVPhanCong);
            cmdIns.Parameters.AddWithValue("@NVNhan", maNVMoi);
            cmdIns.Parameters.AddWithValue("@Han", hanXuLy);
            cmdIns.Parameters.AddWithValue("@GhiChu", string.IsNullOrWhiteSpace(lyDo) ? $"Giao lại bởi {tenNVPhanCong}" : lyDo.Trim());
            int maPC = Convert.ToInt32(await cmdIns.ExecuteScalarAsync());

            await _notification.GuiAsync(
                "NV",
                maNVMoi,
                "CHUYEN_GIAO_CONG_VIEC",
                $"Bạn được giao xử lý {loaiDoiTuong} #{maDoiTuong}",
                $"{tenNVPhanCong} ({maNVPhanCong}) đã giao lại công việc cho bạn. Lý do: {(string.IsNullOrWhiteSpace(lyDo) ? "Điều phối tải công việc" : lyDo.Trim())}.",
                duongDanXuLy,
                maDoiTuong,
                "Cảnh báo");

            if (!string.IsNullOrWhiteSpace(oldNV) && !string.Equals(oldNV, maNVMoi, StringComparison.OrdinalIgnoreCase))
            {
                await _notification.GuiAsync(
                    "NV",
                    oldNV,
                    "CHUYEN_GIAO_CONG_VIEC",
                    $"Công việc {loaiDoiTuong} #{maDoiTuong} đã được chuyển giao",
                    $"{tenNVPhanCong} đã chuyển công việc cho {tenNVMoi} ({maNVMoi}).",
                    duongDanXuLy,
                    maDoiTuong,
                    "Thông tin");
            }

            await _timeline.AddAsync(
                loaiDoiTuong,
                maDoiTuong,
                "NV",
                maNVPhanCong,
                tenNVPhanCong,
                $"Chuyển giao xử lý cho {tenNVMoi} ({maNVMoi})",
                "Đã giao",
                lyDo,
                congKhaiChoKhach: true);

            await _audit.LogAsync("NV", maNVPhanCong, tenNVPhanCong, "REASSIGN_TASK", "PhanCongXuLy", $"{loaiDoiTuong}:{maDoiTuong}",
                new { MaNVCu = oldNV }, new { MaNVMoi = maNVMoi, LyDo = lyDo }, ipAddress);

            return new AssignmentResult(maPC, maNVMoi, tenNVMoi, hanXuLy);
        }

        public async Task CapNhatTrangThaiAsync(
            string loaiDoiTuong,
            string maDoiTuong,
            string trangThaiMoi,
            string? maNVThucHien = null,
            string? ghiChu = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                UPDATE dbo.PhanCongXuLy
                SET TrangThai = @TT,
                    NgayTiepNhan = CASE WHEN @TT IN (N'Đã tiếp nhận', N'Đang xử lý') AND NgayTiepNhan IS NULL THEN GETDATE() ELSE NgayTiepNhan END,
                    NgayHoanTat = CASE WHEN @TT = N'Hoàn tất' THEN GETDATE() ELSE NgayHoanTat END,
                    GhiChu = CASE WHEN @GhiChu IS NOT NULL THEN @GhiChu ELSE GhiChu END
                WHERE MaPhanCong = (
                    SELECT TOP 1 MaPhanCong FROM dbo.PhanCongXuLy
                    WHERE LoaiDoiTuong = @Loai AND MaDoiTuong = @Ma
                      AND TrangThai <> N'Chuyển giao'
                    ORDER BY MaPhanCong DESC
                );";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@TT", trangThaiMoi);
            cmd.Parameters.AddWithValue("@GhiChu", string.IsNullOrWhiteSpace(ghiChu) ? DBNull.Value : ghiChu.Trim());
            cmd.Parameters.AddWithValue("@Loai", loaiDoiTuong);
            cmd.Parameters.AddWithValue("@Ma", maDoiTuong);
            await cmd.ExecuteNonQueryAsync();
        }

        public static int DefaultSlaMinutes(string loaiDoiTuong) => loaiDoiTuong switch
        {
            "CHAT_HO_TRO" => 5,
            "DUYET_CHUYEN_KHOAN" => 240,  // 4 giờ
            "HOAN_TIEN" => 480,           // 8 giờ
            "SUA_THONG_TIN" => 720,       // 12 giờ
            "SU_CO_CHUYEN_BAY" => 120,    // 2 giờ
            "XUAT_VAT" => 240,            // 4 giờ
            _ => 1440                     // 24 giờ cho HUY_DOI_VE
        };
    }

    public class SlaMonitorBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly IConfiguration _config;
        private readonly ILogger<SlaMonitorBackgroundService> _logger;

        public SlaMonitorBackgroundService(IServiceProvider services, IConfiguration config, ILogger<SlaMonitorBackgroundService> logger)
        {
            _services = services;
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ScanOverdueTasksAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi quét SLA quá hạn trong SlaMonitorBackgroundService.");
                }

                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }

        private async Task ScanOverdueTasksAsync(CancellationToken ct)
        {
            string? connStr = _config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connStr)) return;

            var overdue = new List<(int MaPC, string Loai, string MaDT, string? MaNV, DateTime Han, int RoleId)>();
            using (var conn = new SqlConnection(connStr))
            {
                await conn.OpenAsync(ct);
                const string sql = @"
                    SELECT pc.MaPhanCong, pc.LoaiDoiTuong, pc.MaDoiTuong, pc.MaNVDuocGiao, pc.HanXuLy, ISNULL(nv.RoleID, 4) AS RoleID
                    FROM dbo.PhanCongXuLy pc
                    LEFT JOIN dbo.NhanVien nv ON pc.MaNVDuocGiao = nv.MaNV
                    WHERE pc.TrangThai IN (N'Đã giao', N'Đã tiếp nhận', N'Đang xử lý')
                      AND pc.HanXuLy < GETDATE()
                      AND pc.DaCanhBaoQuaHan = 0;";
                using (var cmd = new SqlCommand(sql, conn))
                using (var rd = await cmd.ExecuteReaderAsync(ct))
                {
                    while (await rd.ReadAsync(ct))
                    {
                        overdue.Add((rd.GetInt32(0), rd.GetString(1), rd.GetString(2), rd.IsDBNull(3) ? null : rd.GetString(3), rd.GetDateTime(4), rd.GetInt32(5)));
                    }
                }

                foreach (var item in overdue)
                {
                    using var up = new SqlCommand(
                        "UPDATE dbo.PhanCongXuLy SET TrangThai = N'Quá hạn', DaCanhBaoQuaHan = 1 WHERE MaPhanCong = @Id;", conn);
                    up.Parameters.AddWithValue("@Id", item.MaPC);
                    await up.ExecuteNonQueryAsync(ct);
                }
            }

            if (overdue.Count == 0) return;

            using var scope = _services.CreateScope();
            var notif = scope.ServiceProvider.GetRequiredService<INotificationService>();
            foreach (var item in overdue)
            {
                string link = item.Loai switch
                {
                    "CHAT_HO_TRO" => "/Admin/HoTro",
                    "KHIEU_NAI" => $"/Admin/KhieuNai?id={item.MaDT}",
                    "DUYET_CHUYEN_KHOAN" => "/Admin/ThuNgan",
                    "HOAN_TIEN" => "/Admin/ThuNgan",
                    "HUY_DOI_VE" => "/Admin/YeuCau",
                    "SUA_THONG_TIN" => "/Admin/YeuCau",
                    "SU_CO_CHUYEN_BAY" => "/Admin/VanHanh",
                    _ => "/Admin/ViecCuaToi"
                };

                await notif.GuiChoVaiTroAsync(
                    item.RoleId,
                    "CANH_BAO_SLA",
                    $"CẢNH BÁO QUÁ HẠN SLA: {item.Loai} #{item.MaDT}",
                    $"Công việc giao cho {item.MaNV ?? "Chưa rõ"} đã quá hạn lúc {item.Han:HH:mm dd/MM/yyyy}. Vui lòng kiểm tra và điều phối gấp!",
                    link,
                    item.MaDT,
                    "Khẩn",
                    chiTruongNhom: true);

                if (!string.IsNullOrWhiteSpace(item.MaNV))
                {
                    await notif.GuiAsync(
                        "NV",
                        item.MaNV,
                        "CANH_BAO_SLA",
                        $"Công việc {item.Loai} #{item.MaDT} đã quá hạn SLA!",
                        $"Hạn xử lý là {item.Han:HH:mm dd/MM/yyyy}. Vui lòng xử lý ngay hoặc chuyển giao.",
                        link,
                        item.MaDT,
                        "Khẩn");
                }
            }
        }
    }
}
