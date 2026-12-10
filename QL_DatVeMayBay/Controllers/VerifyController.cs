using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Controllers
{
    public class VerifyController : Controller
    {
        private readonly string _connStr;

        public VerifyController(IConfiguration config)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        [HttpGet("/Verify/{ma}")]
        public async Task<IActionResult> Index(string ma)
        {
            if (string.IsNullOrWhiteSpace(ma)) return NotFound();
            string code = ma.Trim().ToUpperInvariant();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            Dictionary<string, object?>? doc = null;
            const string sql = @"
                SELECT MaXacThuc, LoaiChungTu, MaThamChieu, TieuDe, NguoiLap, NguoiDuyet, NguoiNhan, TongTien, NgayPhatHanh, DuLieuTomTat
                FROM dbo.ChungTuXacThuc
                WHERE MaXacThuc = @Ma;";
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@Ma", code);
                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    doc = new Dictionary<string, object?>
                    {
                        ["MaXacThuc"] = rd.GetString(0),
                        ["LoaiChungTu"] = rd.GetString(1),
                        ["MaThamChieu"] = rd.GetString(2),
                        ["TieuDe"] = rd.GetString(3),
                        ["NguoiLap"] = rd.IsDBNull(4) ? "—" : rd.GetString(4),
                        ["NguoiDuyet"] = rd.IsDBNull(5) ? "—" : rd.GetString(5),
                        ["NguoiNhan"] = rd.IsDBNull(6) ? "—" : rd.GetString(6),
                        ["TongTien"] = rd.IsDBNull(7) ? (decimal?)null : rd.GetDecimal(7),
                        ["NgayPhatHanh"] = rd.GetDateTime(8),
                        ["DuLieuTomTat"] = rd.IsDBNull(9) ? "" : rd.GetString(9)
                    };
                }
            }

            if (doc == null)
            {
                // Hỗ trợ kiểm tra nhanh nếu người dùng tra trực tiếp bằng Mã vé (VE...) hoặc Mã đặt chỗ (PNR...)
                using var cmdTicket = new SqlCommand(@"
                    SELECT TOP 1 v.MaVe, v.MaDatCho, v.TenHanhKhach, v.TrangThai, p.TrangThai AS TrangThaiPNR
                    FROM dbo.VeMayBay v
                    JOIN dbo.PhieuDatCho p ON v.MaDatCho = p.MaDatCho
                    WHERE v.MaVe = @Ma OR v.MaDatCho = @Ma;", conn);
                cmdTicket.Parameters.AddWithValue("@Ma", code);
                using var rdt = await cmdTicket.ExecuteReaderAsync();
                if (await rdt.ReadAsync())
                {
                    string ttVe = rdt.GetString(3);
                    string ttPnr = rdt.GetString(4);
                    bool revoked = ttVe is "Đã hủy" or "Đã đổi" || ttPnr is "Đã hủy" or "Hết hạn giữ chỗ";
                    ViewBag.Found = true;
                    ViewBag.IsRevoked = revoked;
                    ViewBag.RevokedReason = revoked
                        ? $"Vé / đơn đặt chỗ {code} hiện đang ở trạng thái '{(ttVe is "Đã hủy" or "Đã đổi" ? ttVe : ttPnr)}' và KHÔNG CÒN HIỆU LỰC."
                        : null;
                    ViewBag.Doc = new Dictionary<string, object?>
                    {
                        ["MaXacThuc"] = code,
                        ["LoaiChungTu"] = "VE_MAY_BAY",
                        ["MaThamChieu"] = rdt.GetString(1),
                        ["TieuDe"] = revoked ? "VÉ MÁY BAY ĐÃ HỦY / HẾT HIỆU LỰC" : "VÉ MÁY BAY ĐIỆN TỬ",
                        ["NguoiLap"] = "Hệ thống SkyVN Air",
                        ["NguoiDuyet"] = ttPnr,
                        ["NguoiNhan"] = rdt.GetString(2),
                        ["TongTien"] = null,
                        ["NgayPhatHanh"] = DateTime.Now,
                        ["DuLieuTomTat"] = $"Mã vé: {rdt.GetString(0)} | Trạng thái vé: {ttVe} | Trạng thái PNR: {ttPnr}"
                    };
                    return View();
                }

                ViewBag.Found = false;
                ViewBag.Ma = ma;
                return View();
            }

            // Đối soát trạng thái trực tiếp trong DB để tránh chứng từ/vé đã hủy vẫn hiển thị còn hiệu lực
            string loai = doc["LoaiChungTu"]?.ToString() ?? "";
            string maRef = doc["MaThamChieu"]?.ToString() ?? "";
            bool isRevoked = false;
            string? revokedReason = null;

            if (!string.IsNullOrWhiteSpace(maRef) && loai is "E_TICKET" or "BOARDING_PASS" or "ITINERARY")
            {
                using var chk = new SqlCommand(@"
                    SELECT
                        (SELECT TOP 1 TrangThai FROM dbo.PhieuDatCho WHERE MaDatCho = @Ref) AS PnrStatus,
                        (SELECT COUNT(*) FROM dbo.VeMayBay WHERE MaDatCho = @Ref AND TrangThai NOT IN (N'Đã hủy', N'Đã đổi')) AS ActiveTicketsInPnr,
                        (SELECT TOP 1 TrangThai FROM dbo.VeMayBay WHERE MaVe = @Ref) AS TicketStatus;", conn);
                chk.Parameters.AddWithValue("@Ref", maRef);
                using var rdc = await chk.ExecuteReaderAsync();
                if (await rdc.ReadAsync())
                {
                    string? pnrSt = rdc.IsDBNull(0) ? null : rdc.GetString(0);
                    int activeInPnr = rdc.IsDBNull(1) ? 0 : rdc.GetInt32(1);
                    string? veSt = rdc.IsDBNull(2) ? null : rdc.GetString(2);

                    if (veSt is "Đã hủy" or "Đã đổi")
                    {
                        isRevoked = true;
                        revokedReason = $"Vé {maRef} đã chuyển sang trạng thái '{veSt}' và KHÔNG CÒN HIỆU LỰC sử dụng.";
                    }
                    else if (pnrSt is "Đã hủy" or "Hết hạn giữ chỗ" || (pnrSt != null && activeInPnr == 0))
                    {
                        isRevoked = true;
                        revokedReason = $"Đơn đặt chỗ {maRef} đã bị hủy hoặc không còn vé hiệu lực — chứng từ này KHÔNG CÒN GIÁ TRỊ.";
                    }
                }
            }

            ViewBag.Found = true;
            ViewBag.IsRevoked = isRevoked;
            ViewBag.RevokedReason = revokedReason;
            ViewBag.Doc = doc;
            return View();
        }
    }
}
