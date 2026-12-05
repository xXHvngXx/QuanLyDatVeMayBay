using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class HoTroController : Controller
    {
        private readonly IChatService _chat;
        private readonly IPdfDocumentService _pdf;
        private readonly IWebHostEnvironment _env;

        public HoTroController(IChatService chat, IPdfDocumentService pdf, IWebHostEnvironment env)
        {
            _chat = chat;
            _pdf = pdf;
            _env = env;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // =========================================================================
        // 1. PHÍA KHÁCH HÀNG: TRANG HỖ TRỢ TOÀN MÀN HÌNH (/HoTro) & WIDGET API
        // =========================================================================
        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/HoTro")]
        public async Task<IActionResult> Index(string? chuDe = null, string? pnr = null, string? q = null)
        {
            string maKH = User.GetUserId()!;
            var room = await _chat.GetOrCreateCustomerRoomAsync(maKH, chuDe, pnr);
            await _chat.MarkReadAsync(room.MaPhong, "KH");
            var messages = await _chat.GetMessagesAsync(room.MaPhong, null, 100, q);

            ViewBag.Room = room;
            ViewBag.Messages = messages;
            ViewBag.Search = q ?? "";
            ViewBag.MyBookings = DatabaseHelper.ExecuteQuery(
                "SELECT TOP 10 MaDatCho, TrangThaiDonHang, NgayDat FROM dbo.vw_LichSuDatVeKhachHang WHERE MaKH = @KH ORDER BY NgayDat DESC;",
                CommandType.Text, new SqlParameter("@KH", maKH));
            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpGet("/HoTro/WidgetInit")]
        public async Task<IActionResult> WidgetInit(string? chuDe = null, string? pnr = null)
        {
            string maKH = User.GetUserId()!;
            var room = await _chat.GetOrCreateCustomerRoomAsync(maKH, chuDe, pnr);
            var msgs = await _chat.GetMessagesAsync(room.MaPhong, null, 40);
            return Json(new
            {
                room = new
                {
                    room.MaPhong,
                    room.TrangThai,
                    room.TenNVPhuTrach,
                    room.ChuDe,
                    room.MaDatChoLienQuan,
                    room.SoChuaDocKH
                },
                messages = msgs.Select(m => new
                {
                    m.MaTin,
                    m.NguoiGuiLoai,
                    m.TenNguoiGui,
                    m.NoiDung,
                    m.TepDinhKemUrl,
                    ngayGui = m.NgayGui.ToString("HH:mm dd/MM"),
                    m.DaXem,
                    m.DaThuHoi
                })
            });
        }

        [Authorize]
        [HttpGet("/HoTro/SyncMessages")]
        public async Task<IActionResult> SyncMessages(int? maPhong, long? afterMaTin)
        {
            int targetRoom;
            if (User.IsCustomer())
            {
                // Chống IDOR: Khách chỉ đồng bộ phòng của chính mình!
                var ownRoom = await _chat.GetOrCreateCustomerRoomAsync(User.GetUserId()!);
                if (maPhong.HasValue && maPhong.Value != ownRoom.MaPhong)
                    return Forbid();
                targetRoom = ownRoom.MaPhong;
            }
            else if (User.HasStaffRole(4))
            {
                if (!maPhong.HasValue) return BadRequest();
                if (!await _chat.CanAccessChatRoomAsync(maPhong.Value, User.GetUserId()!, User.IsTeamLead()))
                    return Forbid();
                targetRoom = maPhong.Value;
            }
            else return Forbid();

            var msgs = await _chat.GetMessagesAsync(targetRoom, afterMaTin, 60);
            return Json(msgs.Select(m => new
            {
                m.MaTin,
                m.MaPhong,
                m.NguoiGuiLoai,
                m.TenNguoiGui,
                m.NoiDung,
                m.TepDinhKemUrl,
                ngayGui = m.NgayGui.ToString("HH:mm dd/MM"),
                m.DaXem,
                m.DaThuHoi
            }));
        }

        [Authorize]
        [HttpPost("/HoTro/UploadImage")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadImage(IFormFile? file)
        {
            if (file == null || file.Length == 0) return BadRequest(new { error = "Chưa chọn ảnh." });
            if (file.Length > 5 * 1024 * 1024) return BadRequest(new { error = "Dung lượng ảnh tối đa 5MB." });

            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp"))
                return BadRequest(new { error = "Chỉ hỗ trợ ảnh .jpg, .png, .webp." });

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            byte[] bytes = ms.ToArray();
            bool validMagic =
                (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) ||
                (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) ||
                (bytes.Length >= 12 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
                    && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P');
            if (!validMagic) return BadRequest(new { error = "Chữ ký tệp không phải ảnh hợp lệ." });

            string dir = Path.Combine(_env.WebRootPath, "uploads", "chat");
            Directory.CreateDirectory(dir);
            string name = $"{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{ext}";
            await System.IO.File.WriteAllBytesAsync(Path.Combine(dir, name), bytes);
            return Json(new { ok = true, url = $"/uploads/chat/{name}", mime = file.ContentType });
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/HoTro/Rate")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Rate(int soSao, string? nhanXet)
        {
            var room = await _chat.GetOrCreateCustomerRoomAsync(User.GetUserId()!);
            var (ok, msg) = await _chat.RateRoomAsync(room.MaPhong, User.GetUserId()!, soSao, nhanXet);
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("Index");
        }

        // =========================================================================
        // 2. PHÍA CSKH & ADMIN: HỘP THƯ 2 CỘT (/Admin/HoTro)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpGet("/Admin/HoTro")]
        public async Task<IActionResult> AdminInbox(int? maPhong = null, string filter = "ALL")
        {
            string maNV = User.GetUserId()!;
            var rooms = await _chat.GetAllRoomsForStaffAsync(filter, maNV);
            ViewBag.Rooms = rooms;
            ViewBag.Filter = filter;
            ViewBag.QuickReplies = DatabaseHelper.ExecuteQuery("SELECT * FROM dbo.MauTraLoiNhanh WHERE TrangThai = 1 ORDER BY MaMau;");

            int? selectedId = maPhong ?? rooms.FirstOrDefault()?.MaPhong;
            if (selectedId.HasValue)
            {
                var active = await _chat.GetRoomByIdAsync(selectedId.Value);
                if (active != null)
                {
                    await _chat.MarkReadAsync(active.MaPhong, "NV");
                    ViewBag.ActiveRoom = active;
                    ViewBag.Messages = await _chat.GetMessagesAsync(active.MaPhong, null, 100);
                    ViewBag.CustomerInfo = DatabaseHelper.ExecuteQuery(
                        "SELECT MaKH, TenKH, SDT, Email, LoaiKhachHang, HangThanhVien, TongDiem FROM dbo.KhachHang WHERE MaKH = @KH;",
                        CommandType.Text, new SqlParameter("@KH", active.MaKH));
                    ViewBag.CustomerBookings = DatabaseHelper.ExecuteQuery(
                        "SELECT TOP 6 MaDatCho, TrangThaiDonHang, TongTienSauGiam, NgayDat FROM dbo.vw_LichSuDatVeKhachHang WHERE MaKH = @KH ORDER BY NgayDat DESC;",
                        CommandType.Text, new SqlParameter("@KH", active.MaKH));
                }
            }

            // Báo cáo chất lượng CSKH cho Ban Giám Đốc / Trưởng nhóm
            ViewBag.SupportStats = DatabaseHelper.ExecuteQuery(@"
                SELECT nv.MaNV, nv.TenNV,
                       COUNT(p.MaPhong) AS SoPhongPhuTrach,
                       AVG(CAST(DATEDIFF(MINUTE, p.NgayTao, p.PhanHoiDauTienLuc) AS float)) AS PhutPhanHoiTB,
                       AVG(CAST(p.DanhGiaSao AS float)) AS DiemHaiLongTB
                FROM dbo.NhanVien nv
                LEFT JOIN dbo.PhongChat p ON p.MaNVPhuTrach = nv.MaNV
                WHERE nv.RoleID = 4
                GROUP BY nv.MaNV, nv.TenNV;");

            return View();
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/HoTro/TakeOver")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TakeOver(int maPhong, string lyDo)
        {
            var (ok, msg) = await _chat.TakeOverRoomAsync(maPhong, User.GetUserId()!, User.GetDisplayName(), lyDo, ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("AdminInbox", new { maPhong });
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpPost("/Admin/HoTro/UpdateStatus")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int maPhong, string trangThai)
        {
            var (ok, msg) = await _chat.UpdateRoomStatusAsync(maPhong, trangThai, User.GetUserId()!, User.GetDisplayName(), ClientIp());
            TempData[ok ? "Success" : "Error"] = msg;
            return RedirectToAction("AdminInbox", new { maPhong });
        }

        [Authorize(Policy = AuthPolicies.CSKH)]
        [HttpGet("/Admin/HoTro/ExportPdf/{maPhong:int}")]
        public async Task<IActionResult> ExportTranscriptPdf(int maPhong)
        {
            var room = await _chat.GetRoomByIdAsync(maPhong);
            if (room == null) return NotFound();
            var msgs = await _chat.GetMessagesAsync(maPhong, null, 200);

            var rows = msgs.Select(m => new List<string>
            {
                m.NgayGui.ToString("HH:mm dd/MM"),
                $"{m.TenNguoiGui} ({m.NguoiGuiLoai})",
                m.NoiDung
            }).ToList();

            var model = new PdfDocumentModel
            {
                LoaiChungTu = "BIEN_BAN_HO_TRO",
                MaThamChieu = $"CHAT-{maPhong}",
                TieuDe = "BIÊN BẢN HỘI THOẠI HỖ TRỢ KHÁCH HÀNG",
                PhuDe = $"Phòng #{maPhong} • Khách hàng {room.TenKH} ({room.MaKH})",
                NguoiLap = $"{User.GetDisplayName()} ({User.GetUserId()})",
                NguoiDuyet = string.IsNullOrEmpty(room.TenNVPhuTrach) ? "Bộ phận CSKH SkyVN" : $"{room.TenNVPhuTrach} ({room.MaNVPhuTrach})",
                NguoiNhan = room.TenKH,
                BaseVerifyUrl = $"{Request.Scheme}://{Request.Host}",
                ThongTinChung = new()
                {
                    ("Mã phòng chat", $"#{maPhong}"),
                    ("Khách hàng", $"{room.TenKH} ({room.MaKH})"),
                    ("NV CSKH phụ trách", string.IsNullOrEmpty(room.TenNVPhuTrach) ? "Chưa phân công" : $"{room.TenNVPhuTrach} ({room.MaNVPhuTrach})"),
                    ("Chủ đề / PNR", $"{room.ChuDe ?? "Chung"} / {room.MaDatChoLienQuan ?? "—"}"),
                    ("Trạng thái", room.TrangThai),
                    ("Đánh giá khách", room.DanhGiaSao.HasValue ? $"{room.DanhGiaSao}/5 sao — {room.NhanXet}" : "Chưa đánh giá")
                },
                TableHeaders = new() { "Thời gian", "Người gửi", "Nội dung tin nhắn" },
                TableRows = rows
            };

            var (bytes, _) = await _pdf.GenerateAsync(model);
            return File(bytes, "application/pdf", $"HoiThoaiHoTro_Phong{maPhong}.pdf");
        }
    }
}
