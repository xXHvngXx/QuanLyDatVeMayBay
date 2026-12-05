using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Hubs;
using System.Collections.Concurrent;
using System.Data;

namespace QL_DatVeMayBay.Services
{
    public record ChatRoomInfo(
        int MaPhong,
        string MaKH,
        string TenKH,
        string TrangThai,
        string? MaNVPhuTrach,
        string TenNVPhuTrach,
        string? ChuDe,
        string? MaDatChoLienQuan,
        int SoChuaDocKH,
        int SoChuaDocNV,
        int? DanhGiaSao,
        string? NhanXet,
        DateTime? TinNhanCuoiLuc,
        string? TinNhanCuoiNoiDung);

    public record ChatMessageDto(
        long MaTin,
        int MaPhong,
        string NguoiGuiLoai,
        string? MaNguoiGui,
        string TenNguoiGui,
        string NoiDung,
        string? TepDinhKemUrl,
        string? LoaiTep,
        DateTime NgayGui,
        bool DaXem,
        bool DaThuHoi);

    public interface IChatService
    {
        bool IsRateLimited(string userKey);
        Task<ChatRoomInfo> GetOrCreateCustomerRoomAsync(string maKH, string? chuDe = null, string? maDatCho = null);
        Task<ChatRoomInfo?> GetRoomByIdAsync(int maPhong);
        Task<bool> CanAccessChatRoomAsync(int maPhong, string staffId, bool isTeamLead);
        Task<List<ChatRoomInfo>> GetAllRoomsForStaffAsync(string? filter, string? maNV);
        Task<List<ChatMessageDto>> GetMessagesAsync(int maPhong, long? afterMaTin = null, int take = 50, string? search = null);
        Task<(bool Ok, ChatMessageDto? Msg, string? Error)> SendMessageAsync(
            int maPhong, string nguoiGuiLoai, string maNguoiGui, string tenNguoiGui, string noiDung, string? tepUrl = null, string? loaiTep = null, bool isTeamLead = false);
        Task MarkReadAsync(int maPhong, string viewerType, string? staffId = null, bool isTeamLead = false);
        Task<bool> RecallMessageAsync(long maTin, int maPhong, string actorType, string actorId);
        Task<(bool Ok, string Message)> TakeOverRoomAsync(int maPhong, string maNVMoi, string tenNVMoi, string lyDo, string? ip);
        Task<(bool Ok, string Message)> UpdateRoomStatusAsync(int maPhong, string trangThai, string maNV, string tenNV, string? ip);
        Task<(bool Ok, string Message)> RateRoomAsync(int maPhong, string maKH, int sao, string? nhanXet);
    }

    public class ChatService : IChatService
    {
        private readonly string _connStr;
        private readonly IHubContext<ChatHub> _chatHub;
        private readonly IAssignmentService _assignment;
        private readonly INotificationService _notification;
        private readonly IAuditService _audit;

        // Rate limit: tối đa 20 tin nhắn / phút / người dùng
        private static readonly ConcurrentDictionary<string, List<DateTime>> SendTimestamps = new();

        public ChatService(
            IConfiguration config,
            IHubContext<ChatHub> chatHub,
            IAssignmentService assignment,
            INotificationService notification,
            IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _chatHub = chatHub;
            _assignment = assignment;
            _notification = notification;
            _audit = audit;
        }

        public bool IsRateLimited(string userKey)
        {
            var list = SendTimestamps.GetOrAdd(userKey, _ => new List<DateTime>());
            lock (list)
            {
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-1);
                list.RemoveAll(t => t < cutoff);
                if (list.Count >= 20) return true;
                list.Add(DateTime.UtcNow);
                return false;
            }
        }

        public async Task<ChatRoomInfo> GetOrCreateCustomerRoomAsync(string maKH, string? chuDe = null, string? maDatCho = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            int maPhong = 0;
            bool isNew = false;
            string? currentNV = null;

            using (var cmd = new SqlCommand("sp_GetOrCreatePhongChat", conn))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@MaKH", maKH);
                cmd.Parameters.AddWithValue("@ChuDe", string.IsNullOrWhiteSpace(chuDe) ? DBNull.Value : chuDe.Trim());
                cmd.Parameters.AddWithValue("@MaDatCho", string.IsNullOrWhiteSpace(maDatCho) ? DBNull.Value : maDatCho.Trim().ToUpperInvariant());
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    maPhong = Convert.ToInt32(rd["MaPhong"]);
                    isNew = Convert.ToBoolean(rd["IsNewRoom"]);
                    currentNV = rd["MaNVPhuTrach"] == DBNull.Value ? null : rd["MaNVPhuTrach"].ToString();
                }
            }

            if (isNew || string.IsNullOrEmpty(currentNV))
            {
                var assign = await _assignment.PhanCongTuDongAsync(
                    "CHAT_HO_TRO", maPhong.ToString(), targetRoleId: 4,
                    $"Phòng chat hỗ trợ mới #{maPhong} (Khách {maKH})",
                    $"Khách hàng {maKH} mở hộp chat hỗ trợ" + (string.IsNullOrWhiteSpace(chuDe) ? "" : $" — Chủ đề: {chuDe}") + ".",
                    $"/Admin/HoTro?maPhong={maPhong}",
                    slaMinutesOverride: 5);

                if (!string.IsNullOrEmpty(assign.MaNVDuocGiao))
                {
                    using var up = new SqlCommand("UPDATE dbo.PhongChat SET MaNVPhuTrach = @NV WHERE MaPhong = @Id;", conn);
                    up.Parameters.AddWithValue("@NV", assign.MaNVDuocGiao);
                    up.Parameters.AddWithValue("@Id", maPhong);
                    await up.ExecuteNonQueryAsync();
                }

                if (isNew)
                {
                    string greeting = DateTime.Now.Hour is < 7 or >= 22
                        ? "Xin chào Quý khách! Hiện đang ngoài giờ hành chính (07:00–22:00), tin nhắn của Quý khách đã được lưu và chuyên viên CSKH sẽ phản hồi ngay đầu ca."
                        : $"Chào mừng Quý khách đến với Hỗ trợ trực tuyến SkyVN Air! Chuyên viên CSKH {assign.TenNVDuocGiao ?? "trực ca"} sẽ phản hồi trong vòng 5 phút.";
                    await InsertSystemMessageInternalAsync(conn, maPhong, greeting);
                }
            }

            return (await GetRoomByIdAsync(maPhong))!;
        }

        public async Task<ChatRoomInfo?> GetRoomByIdAsync(int maPhong)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT p.MaPhong, p.MaKH, kh.TenKH, p.TrangThai, p.MaNVPhuTrach, ISNULL(nv.TenNV, N'') AS TenNV,
                       p.ChuDe, p.MaDatChoLienQuan, p.SoChuaDocKH, p.SoChuaDocNV, p.DanhGiaSao, p.NhanXet,
                       p.TinNhanCuoiLuc, p.TinNhanCuoiNoiDung
                FROM dbo.PhongChat p
                JOIN dbo.KhachHang kh ON p.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nv ON p.MaNVPhuTrach = nv.MaNV
                WHERE p.MaPhong = @Id;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Id", maPhong);
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync()) return null;
            return MapRoom(rd);
        }

        public async Task<bool> CanAccessChatRoomAsync(int maPhong, string staffId, bool isTeamLead)
        {
            var room = await GetRoomByIdAsync(maPhong);
            if (room == null) return false;
            if (isTeamLead) return true;
            return string.IsNullOrEmpty(room.MaNVPhuTrach)
                || string.Equals(room.MaNVPhuTrach, staffId, StringComparison.OrdinalIgnoreCase);
        }

        private static string? SanitizeChatAttachmentUrl(string? tepUrl)
        {
            if (string.IsNullOrWhiteSpace(tepUrl)) return null;
            string u = tepUrl.Trim();
            if (!u.StartsWith("/uploads/chat/", StringComparison.OrdinalIgnoreCase)) return null;
            if (u.Contains("..") || u.Contains('\\') || u.Contains('?') || u.Contains('#') || u.Contains(':')) return null;
            string fileName = u["/uploads/chat/".Length..];
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Contains('/') || fileName.Length > 120) return null;
            return "/uploads/chat/" + fileName;
        }

        private static string? SanitizeChatAttachmentMime(string? loaiTep)
        {
            if (string.IsNullOrWhiteSpace(loaiTep)) return null;
            return loaiTep.Trim().ToLowerInvariant() switch
            {
                "image/png" or "image/jpeg" or "image/jpg" or "image/webp" or "image/gif" => loaiTep.Trim().ToLowerInvariant(),
                _ => null
            };
        }

        public async Task<List<ChatRoomInfo>> GetAllRoomsForStaffAsync(string? filter, string? maNV)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string where = filter switch
            {
                "MINE" => "WHERE p.MaNVPhuTrach = @NV AND p.TrangThai <> N'Đã giải quyết'",
                "UNASSIGNED" => "WHERE p.MaNVPhuTrach IS NULL",
                "WAITING" => "WHERE p.TrangThai = N'Chờ khách'",
                "RESOLVED" => "WHERE p.TrangThai = N'Đã giải quyết'",
                _ => ""
            };
            string sql = $@"
                SELECT TOP 100 p.MaPhong, p.MaKH, kh.TenKH, p.TrangThai, p.MaNVPhuTrach, ISNULL(nv.TenNV, N'') AS TenNV,
                       p.ChuDe, p.MaDatChoLienQuan, p.SoChuaDocKH, p.SoChuaDocNV, p.DanhGiaSao, p.NhanXet,
                       p.TinNhanCuoiLuc, p.TinNhanCuoiNoiDung
                FROM dbo.PhongChat p
                JOIN dbo.KhachHang kh ON p.MaKH = kh.MaKH
                LEFT JOIN dbo.NhanVien nv ON p.MaNVPhuTrach = nv.MaNV
                {where}
                ORDER BY CASE WHEN p.TrangThai = N'Mới' THEN 0 WHEN p.SoChuaDocNV > 0 THEN 1 ELSE 2 END,
                         ISNULL(p.TinNhanCuoiLuc, p.NgayTao) DESC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@NV", maNV ?? "");
            var list = new List<ChatRoomInfo>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync()) list.Add(MapRoom(rd));
            return list;
        }

        public async Task<List<ChatMessageDto>> GetMessagesAsync(int maPhong, long? afterMaTin = null, int take = 50, string? search = null)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string sql = afterMaTin.HasValue
                ? @"SELECT MaTin, MaPhong, NguoiGuiLoai, MaNguoiGui, ISNULL(TenNguoiGui, N'Hệ thống'), NoiDung, TepDinhKemUrl, LoaiTep, NgayGui, DaXem, DaThuHoi
                    FROM dbo.TinNhanChat
                    WHERE MaPhong = @P AND MaTin > @After
                    ORDER BY MaTin ASC;"
                : $@"SELECT * FROM (
                        SELECT TOP ({Math.Clamp(take, 10, 200)})
                               MaTin, MaPhong, NguoiGuiLoai, MaNguoiGui, ISNULL(TenNguoiGui, N'Hệ thống') AS TenNguoiGui,
                               NoiDung, TepDinhKemUrl, LoaiTep, NgayGui, DaXem, DaThuHoi
                        FROM dbo.TinNhanChat
                        WHERE MaPhong = @P
                          AND (@Search IS NULL OR @Search = '' OR NoiDung LIKE N'%' + @Search + N'%')
                        ORDER BY MaTin DESC
                    ) t ORDER BY t.MaTin ASC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@P", maPhong);
            cmd.Parameters.AddWithValue("@After", afterMaTin ?? 0);
            cmd.Parameters.AddWithValue("@Search", string.IsNullOrWhiteSpace(search) ? DBNull.Value : search.Trim());

            var list = new List<ChatMessageDto>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                bool recalled = rd.GetBoolean(10);
                list.Add(new ChatMessageDto(
                    rd.GetInt64(0), rd.GetInt32(1), rd.GetString(2),
                    rd.IsDBNull(3) ? null : rd.GetString(3),
                    rd.GetString(4),
                    recalled ? "[Tin nhắn đã được thu hồi]" : rd.GetString(5),
                    recalled || rd.IsDBNull(6) ? null : rd.GetString(6),
                    recalled || rd.IsDBNull(7) ? null : rd.GetString(7),
                    rd.GetDateTime(8), rd.GetBoolean(9), recalled));
            }
            return list;
        }

        public async Task<(bool Ok, ChatMessageDto? Msg, string? Error)> SendMessageAsync(
            int maPhong, string nguoiGuiLoai, string maNguoiGui, string tenNguoiGui, string noiDung, string? tepUrl = null, string? loaiTep = null, bool isTeamLead = false)
        {
            string? safeTepUrl = SanitizeChatAttachmentUrl(tepUrl);
            string? safeLoaiTep = safeTepUrl == null ? null : (SanitizeChatAttachmentMime(loaiTep) ?? "image/jpeg");
            if (!string.IsNullOrWhiteSpace(tepUrl) && safeTepUrl == null)
                return (false, null, "Đường dẫn tệp đính kèm không hợp lệ.");

            string cleanText = (noiDung ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanText) && string.IsNullOrWhiteSpace(safeTepUrl))
                return (false, null, "Nội dung tin nhắn không được để trống.");
            if (cleanText.Length > 2000)
                return (false, null, "Tin nhắn tối đa 2.000 ký tự.");
            if (IsRateLimited($"{nguoiGuiLoai}_{maNguoiGui}"))
                return (false, null, "Bạn gửi tin quá nhanh (tối đa 20 tin/phút). Vui lòng đợi giây lát.");

            if (string.IsNullOrWhiteSpace(cleanText)) cleanText = "[Đính kèm hình ảnh]";

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var room = await GetRoomByIdAsync(maPhong);
            if (room == null) return (false, null, "Phòng chat không tồn tại.");

            if (nguoiGuiLoai == "NV" && !isTeamLead
                && !string.IsNullOrEmpty(room.MaNVPhuTrach)
                && !string.Equals(room.MaNVPhuTrach, maNguoiGui, StringComparison.OrdinalIgnoreCase))
            {
                return (false, null, "Phòng chat này đang do chuyên viên CSKH khác phụ trách. Vui lòng dùng chức năng Tiếp quản (TakeOver) nếu cần xử lý thay.");
            }
            tepUrl = safeTepUrl;
            loaiTep = safeLoaiTep;

            long maTin;
            using (var ins = new SqlCommand(@"
                INSERT INTO dbo.TinNhanChat (MaPhong, NguoiGuiLoai, MaNguoiGui, TenNguoiGui, NoiDung, TepDinhKemUrl, LoaiTep, NgayGui, DaXem, DaThuHoi)
                OUTPUT INSERTED.MaTin
                VALUES (@P, @Loai, @Ma, @Ten, @ND, @Tep, @LoaiTep, GETDATE(), 0, 0);", conn))
            {
                ins.Parameters.AddWithValue("@P", maPhong);
                ins.Parameters.AddWithValue("@Loai", nguoiGuiLoai);
                ins.Parameters.AddWithValue("@Ma", maNguoiGui);
                ins.Parameters.AddWithValue("@Ten", tenNguoiGui);
                ins.Parameters.AddWithValue("@ND", cleanText);
                ins.Parameters.AddWithValue("@Tep", (object?)tepUrl ?? DBNull.Value);
                ins.Parameters.AddWithValue("@LoaiTep", (object?)loaiTep ?? DBNull.Value);
                maTin = Convert.ToInt64(await ins.ExecuteScalarAsync());
            }

            string preview = cleanText.Length > 120 ? cleanText[..120] + "…" : cleanText;
            if (nguoiGuiLoai == "KH")
            {
                // Nếu phòng đã giải quyết và khách nhắn tiếp -> tự mở lại đúng phòng duy nhất đó!
                using var up = new SqlCommand(@"
                    UPDATE dbo.PhongChat
                    SET TinNhanCuoiLuc = GETDATE(),
                        TinNhanCuoiNoiDung = @Preview,
                        SoChuaDocNV = SoChuaDocNV + 1,
                        TrangThai = CASE WHEN TrangThai IN (N'Đã giải quyết', N'Chờ khách') THEN N'Đang xử lý' ELSE TrangThai END
                    WHERE MaPhong = @P;", conn);
                up.Parameters.AddWithValue("@Preview", preview);
                up.Parameters.AddWithValue("@P", maPhong);
                await up.ExecuteNonQueryAsync();

                if (!string.IsNullOrEmpty(room.MaNVPhuTrach))
                {
                    await _notification.GuiAsync("NV", room.MaNVPhuTrach, "TIN_NHAN_CHAT",
                        $"Tin nhắn mới từ {tenNguoiGui} (Phòng #{maPhong})",
                        preview, $"/Admin/HoTro?maPhong={maPhong}", maPhong.ToString());
                }
            }
            else if (nguoiGuiLoai == "NV")
            {
                using var up = new SqlCommand(@"
                    UPDATE dbo.PhongChat
                    SET TinNhanCuoiLuc = GETDATE(),
                        TinNhanCuoiNoiDung = @Preview,
                        SoChuaDocKH = SoChuaDocKH + 1,
                        TrangThai = CASE WHEN TrangThai = N'Mới' THEN N'Đang xử lý' ELSE TrangThai END,
                        PhanHoiDauTienLuc = ISNULL(PhanHoiDauTienLuc, GETDATE()),
                        MaNVPhuTrach = ISNULL(MaNVPhuTrach, @NV)
                    WHERE MaPhong = @P;", conn);
                up.Parameters.AddWithValue("@Preview", preview);
                up.Parameters.AddWithValue("@NV", maNguoiGui);
                up.Parameters.AddWithValue("@P", maPhong);
                await up.ExecuteNonQueryAsync();

                await _assignment.CapNhatTrangThaiAsync("CHAT_HO_TRO", maPhong.ToString(), "Đang xử lý", maNguoiGui);
                await _notification.GuiAsync("KH", room.MaKH, "TIN_NHAN_CHAT",
                    $"CSKH {tenNguoiGui} vừa phản hồi bạn",
                    preview, "/HoTro", maPhong.ToString());
            }

            var dto = new ChatMessageDto(maTin, maPhong, nguoiGuiLoai, maNguoiGui, tenNguoiGui, cleanText, tepUrl, loaiTep, DateTime.Now, false, false);

            var wirePayload = new
            {
                maTin = dto.MaTin,
                maPhong = dto.MaPhong,
                nguoiGuiLoai = dto.NguoiGuiLoai,
                maNguoiGui = dto.MaNguoiGui,
                tenNguoiGui = dto.TenNguoiGui,
                noiDung = dto.NoiDung,
                tepDinhKemUrl = dto.TepDinhKemUrl,
                ngayGui = dto.NgayGui.ToString("HH:mm dd/MM"),
                daXem = dto.DaXem,
                daThuHoi = dto.DaThuHoi
            };

            await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("ReceiveMessage", wirePayload);
            await _chatHub.Clients.Group("STAFF_SUPPORT").SendAsync("InboxUpdated", new { maPhong, preview, nguoiGuiLoai, tenNguoiGui, ngayGui = DateTime.Now.ToString("HH:mm") });

            return (true, dto, null);
        }

        public async Task MarkReadAsync(int maPhong, string viewerType, string? staffId = null, bool isTeamLead = false)
        {
            if (viewerType == "NV" && !string.IsNullOrEmpty(staffId))
            {
                if (!await CanAccessChatRoomAsync(maPhong, staffId, isTeamLead))
                    return;
            }
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            string senderToMark = viewerType == "KH" ? "NV" : "KH";
            using (var cmd = new SqlCommand(@"
                UPDATE dbo.TinNhanChat
                SET DaXem = 1, NgayXem = GETDATE()
                WHERE MaPhong = @P AND NguoiGuiLoai = @Sender AND DaXem = 0;", conn))
            {
                cmd.Parameters.AddWithValue("@P", maPhong);
                cmd.Parameters.AddWithValue("@Sender", senderToMark);
                await cmd.ExecuteNonQueryAsync();
            }

            string col = viewerType == "KH" ? "SoChuaDocKH" : "SoChuaDocNV";
            using (var up = new SqlCommand($"UPDATE dbo.PhongChat SET {col} = 0 WHERE MaPhong = @P;", conn))
            {
                up.Parameters.AddWithValue("@P", maPhong);
                await up.ExecuteNonQueryAsync();
            }

            await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("MessagesRead", new { maPhong, viewerType });
        }

        public async Task<bool> RecallMessageAsync(long maTin, int maPhong, string actorType, string actorId)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                UPDATE dbo.TinNhanChat
                SET DaThuHoi = 1
                WHERE MaTin = @Id AND MaPhong = @P AND NguoiGuiLoai = @Loai AND MaNguoiGui = @Actor;", conn);
            cmd.Parameters.AddWithValue("@Id", maTin);
            cmd.Parameters.AddWithValue("@P", maPhong);
            cmd.Parameters.AddWithValue("@Loai", actorType);
            cmd.Parameters.AddWithValue("@Actor", actorId);
            int affected = await cmd.ExecuteNonQueryAsync();
            if (affected > 0)
            {
                await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("MessageRecalled", new { maPhong, maTin });
                return true;
            }
            return false;
        }

        public async Task<(bool Ok, string Message)> TakeOverRoomAsync(int maPhong, string maNVMoi, string tenNVMoi, string lyDo, string? ip)
        {
            if (string.IsNullOrWhiteSpace(lyDo))
                return (false, "Vui lòng nhập lý do tiếp quản phòng chat.");

            var room = await GetRoomByIdAsync(maPhong);
            if (room == null) return (false, "Không tìm thấy phòng chat.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using (var up = new SqlCommand("UPDATE dbo.PhongChat SET MaNVPhuTrach = @NV, TrangThai = N'Đang xử lý' WHERE MaPhong = @P;", conn))
            {
                up.Parameters.AddWithValue("@NV", maNVMoi);
                up.Parameters.AddWithValue("@P", maPhong);
                await up.ExecuteNonQueryAsync();
            }

            string sysText = $"Nhân viên {tenNVMoi} ({maNVMoi}) đã tiếp quản phòng hỗ trợ"
                + (string.IsNullOrEmpty(room.TenNVPhuTrach) ? "" : $" từ {room.TenNVPhuTrach}")
                + $". Lý do: {lyDo.Trim()}";
            await InsertSystemMessageInternalAsync(conn, maPhong, sysText);

            await _assignment.GiaoLaiThuCongAsync("CHAT_HO_TRO", maPhong.ToString(), maNVMoi, maNVMoi, tenNVMoi, lyDo, $"/Admin/HoTro?maPhong={maPhong}", ip);
            await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("RoomAssigned", new { maPhong, maNV = maNVMoi, tenNV = tenNVMoi, message = sysText });
            await _chatHub.Clients.Group("STAFF_SUPPORT").SendAsync("InboxUpdated", new { maPhong, preview = sysText, nguoiGuiLoai = "HE_THONG", tenNguoiGui = "Hệ thống", ngayGui = DateTime.Now.ToString("HH:mm") });

            return (true, $"Bạn đã tiếp quản phòng chat #{maPhong}.");
        }

        public async Task<(bool Ok, string Message)> UpdateRoomStatusAsync(int maPhong, string trangThai, string maNV, string tenNV, string? ip)
        {
            if (trangThai is not ("Mới" or "Đang xử lý" or "Chờ khách" or "Đã giải quyết"))
                return (false, "Trạng thái không hợp lệ.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using (var up = new SqlCommand("UPDATE dbo.PhongChat SET TrangThai = @TT WHERE MaPhong = @P;", conn))
            {
                up.Parameters.AddWithValue("@TT", trangThai);
                up.Parameters.AddWithValue("@P", maPhong);
                await up.ExecuteNonQueryAsync();
            }

            if (trangThai == "Đã giải quyết")
            {
                await _assignment.CapNhatTrangThaiAsync("CHAT_HO_TRO", maPhong.ToString(), "Hoàn tất", maNV, "Đã giải quyết hội thoại");
                await InsertSystemMessageInternalAsync(conn, maPhong, $"Chuyên viên {tenNV} đã đánh dấu phiên hỗ trợ là 'Đã giải quyết'. Quý khách có thể đánh giá chất lượng 1–5 sao hoặc nhắn tiếp bất kỳ lúc nào.");
            }

            await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("RoomStatusChanged", new { maPhong, trangThai });
            await _audit.LogAsync("NV", maNV, tenNV, "CHAT_STATUS_CHANGED", "PhongChat", maPhong.ToString(), null, new { trangThai }, ip);
            return (true, $"Đã cập nhật trạng thái phòng #{maPhong} -> {trangThai}.");
        }

        public async Task<(bool Ok, string Message)> RateRoomAsync(int maPhong, string maKH, int sao, string? nhanXet)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var up = new SqlCommand("UPDATE dbo.PhongChat SET DanhGiaSao = @Sao, NhanXet = @NX WHERE MaPhong = @P AND MaKH = @KH;", conn);
            up.Parameters.AddWithValue("@Sao", Math.Clamp(sao, 1, 5));
            up.Parameters.AddWithValue("@NX", string.IsNullOrWhiteSpace(nhanXet) ? DBNull.Value : nhanXet.Trim());
            up.Parameters.AddWithValue("@P", maPhong);
            up.Parameters.AddWithValue("@KH", maKH);
            int affected = await up.ExecuteNonQueryAsync();
            return affected > 0 ? (true, "Cảm ơn Quý khách đã đánh giá chất lượng hỗ trợ!") : (false, "Không thể gửi đánh giá.");
        }

        private async Task InsertSystemMessageInternalAsync(SqlConnection conn, int maPhong, string content)
        {
            long maTin;
            using (var ins = new SqlCommand(@"
                INSERT INTO dbo.TinNhanChat (MaPhong, NguoiGuiLoai, MaNguoiGui, TenNguoiGui, NoiDung, NgayGui, DaXem, DaThuHoi)
                OUTPUT INSERTED.MaTin
                VALUES (@P, 'HE_THONG', NULL, N'Hệ thống SkyVN', @ND, GETDATE(), 1, 0);", conn))
            {
                ins.Parameters.AddWithValue("@P", maPhong);
                ins.Parameters.AddWithValue("@ND", content);
                maTin = Convert.ToInt64(await ins.ExecuteScalarAsync());
            }

            await _chatHub.Clients.Group($"CHAT_{maPhong}").SendAsync("ReceiveMessage", new
            {
                maTin,
                maPhong,
                nguoiGuiLoai = "HE_THONG",
                tenNguoiGui = "Hệ thống SkyVN",
                noiDung = content,
                ngayGui = DateTime.Now.ToString("HH:mm dd/MM"),
                daXem = true,
                daThuHoi = false
            });
        }

        private static ChatRoomInfo MapRoom(SqlDataReader rd) => new(
            rd.GetInt32(0), rd.GetString(1), rd.GetString(2), rd.GetString(3),
            rd.IsDBNull(4) ? null : rd.GetString(4), rd.GetString(5),
            rd.IsDBNull(6) ? null : rd.GetString(6), rd.IsDBNull(7) ? null : rd.GetString(7),
            rd.GetInt32(8), rd.GetInt32(9),
            rd.IsDBNull(10) ? null : rd.GetInt32(10), rd.IsDBNull(11) ? null : rd.GetString(11),
            rd.IsDBNull(12) ? null : rd.GetDateTime(12), rd.IsDBNull(13) ? null : rd.GetString(13));
    }
}
