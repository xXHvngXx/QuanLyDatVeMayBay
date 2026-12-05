using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Services;
using System.Text.RegularExpressions;

namespace QL_DatVeMayBay.Controllers
{
    public class VerifyController : Controller
    {
        private readonly string _connStr;
        private readonly IBookingService _bookingService;

        public VerifyController(IConfiguration config, IBookingService bookingService)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        private static string MaskName(string? fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName) || fullName == "—") return "—";
            var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1) return parts[0].Length <= 2 ? parts[0] : parts[0][0] + new string('*', parts[0].Length - 1);
            return $"{parts[0]} {string.Join(' ', parts.Skip(1).Take(parts.Length - 2).Select(_ => "***"))} {parts[^1]}".Replace("  ", " ");
        }

        [HttpGet("/Verify/{ma}")]
        public async Task<IActionResult> Index(string ma)
        {
            if (string.IsNullOrWhiteSpace(ma)) return NotFound();
            string ip = ClientIp();
            if (_bookingService.IsLookupRateLimited(ip))
            {
                ViewBag.Found = false;
                ViewBag.RateLimited = true;
                ViewBag.Ma = ma;
                return View();
            }

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT MaXacThuc, LoaiChungTu, MaThamChieu, TieuDe, NguoiLap, NguoiDuyet, NguoiNhan, TongTien, NgayPhatHanh, DuLieuTomTat
                FROM dbo.ChungTuXacThuc
                WHERE MaXacThuc = @Ma;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Ma", ma.Trim().ToUpperInvariant());
            string loaiChungTu, maThamChieu, tomTat;
            Dictionary<string, object?> doc;
            using (var rd = await cmd.ExecuteReaderAsync())
            {
                if (!await rd.ReadAsync())
                {
                    _bookingService.RecordLookupFailure(ip);
                    ViewBag.Found = false;
                    ViewBag.Ma = ma;
                    return View();
                }

                _bookingService.ResetLookupFailure(ip);
                loaiChungTu = rd.GetString(1);
                maThamChieu = rd.GetString(2);
                tomTat = rd.IsDBNull(9) ? "" : rd.GetString(9);
                doc = new Dictionary<string, object?>
                {
                    ["MaXacThuc"] = rd.GetString(0),
                    ["LoaiChungTu"] = loaiChungTu,
                    ["MaThamChieu"] = maThamChieu,
                    ["TieuDe"] = rd.GetString(3),
                    ["NguoiLap"] = rd.IsDBNull(4) ? "—" : rd.GetString(4),
                    ["NguoiDuyet"] = rd.IsDBNull(5) ? "—" : rd.GetString(5),
                    ["NguoiNhan"] = MaskName(rd.IsDBNull(6) ? null : rd.GetString(6)),
                    ["TongTien"] = rd.IsDBNull(7) ? (decimal?)null : rd.GetDecimal(7),
                    ["NgayPhatHanh"] = rd.GetDateTime(8),
                    ["DuLieuTomTat"] = tomTat
                };
            }

            // Đối soát trạng thái trực tiếp tại DB gốc (Claude N7 + ChatGPT 7.2)
            bool isInvalidOrCancelled = false;
            string liveStatus = "Còn hiệu lực";

            if (loaiChungTu == "BOARDING_PASS")
            {
                using var q = new SqlCommand(@"
                    SELECT v.TrangThai, ISNULL(g.SoGhe, N'—'), cb.TrangThai
                    FROM dbo.VeMayBay v
                    JOIN dbo.ChuyenBay cb ON v.MaChuyenBay = cb.MaChuyenBay
                    LEFT JOIN dbo.GheNgoi g ON v.MaGhe = g.MaGhe
                    WHERE v.MaVe = @Ref;", conn);
                q.Parameters.AddWithValue("@Ref", maThamChieu);
                using var liveRd = await q.ExecuteReaderAsync();
                if (!await liveRd.ReadAsync())
                {
                    isInvalidOrCancelled = true;
                    liveStatus = "Không xác thực được (không tìm thấy vé trong hệ thống)";
                }
                else
                {
                    string vState = liveRd.GetString(0);
                    string seat = liveRd.GetString(1);
                    string cbState = liveRd.GetString(2);
                    if (vState is "Đã hủy" or "Đã đổi" || cbState == "Đã hủy")
                    {
                        isInvalidOrCancelled = true;
                        liveStatus = $"Đã mất hiệu lực (Vé: {vState}, Chuyến: {cbState})";
                    }
                    else if (vState != "Đã Check-in")
                    {
                        isInvalidOrCancelled = true;
                        liveStatus = $"Chưa đủ điều kiện lên tàu (Trạng thái vé hiện tại: {vState})";
                    }
                    else
                    {
                        liveStatus = $"{vState} • Ghế hiện tại: {seat} • Chuyến bay: {cbState}";
                    }
                }
            }
            else if (loaiChungTu == "E_TICKET")
            {
                using var q = new SqlCommand(@"
                    SELECT p.TrangThai,
                           (SELECT COUNT(*) FROM dbo.VeMayBay v WHERE v.MaDatCho = p.MaDatCho) AS TongVe,
                           (SELECT COUNT(*) FROM dbo.VeMayBay v WHERE v.MaDatCho = p.MaDatCho AND v.TrangThai IN (N'Đã xuất vé', N'Đã Check-in')) AS VeHieuLuc,
                           (SELECT COUNT(*) FROM dbo.HoaDon hd WHERE hd.MaDatCho = p.MaDatCho AND hd.TrangThai = N'Đã thanh toán') AS CoHoaDon
                    FROM dbo.PhieuDatCho p
                    WHERE p.MaDatCho = @Ref;", conn);
                q.Parameters.AddWithValue("@Ref", maThamChieu);
                using var liveRd = await q.ExecuteReaderAsync();
                if (!await liveRd.ReadAsync())
                {
                    isInvalidOrCancelled = true;
                    liveStatus = "Không xác thực được (không tìm thấy mã đặt chỗ)";
                }
                else
                {
                    string pnrState = liveRd.GetString(0);
                    int tongVe = liveRd.GetInt32(1);
                    int veHieuLuc = liveRd.GetInt32(2);
                    int coHoaDon = liveRd.GetInt32(3);
                    if (pnrState is "Đã hủy" or "Hết hạn giữ chỗ" || coHoaDon == 0 || veHieuLuc == 0)
                    {
                        isInvalidOrCancelled = true;
                        liveStatus = $"Đã mất hiệu lực (Đơn: {pnrState}, Vé còn hiệu lực: {veHieuLuc}/{tongVe})";
                    }
                    else if (veHieuLuc < tongVe)
                    {
                        liveStatus = $"Đơn: {pnrState} • Còn {veHieuLuc}/{tongVe} vé hiệu lực (một phần vé đã hủy/đổi)";
                    }
                    else
                    {
                        liveStatus = $"Đơn: {pnrState} • Đủ {veHieuLuc}/{tongVe} vé hiệu lực";
                    }
                }
            }
            else if (loaiChungTu == "HOA_DON_VAT")
            {
                // JOIN trực tiếp theo MaHD (khắc phục lỗi Cartesian join trên PhieuDatCho)
                using var q = new SqlCommand(@"
                    SELECT p.TrangThai, ISNULL(hd.TrangThaiVAT, N'Chưa yêu cầu'), ISNULL(hd.SoHoaDonVAT, '')
                    FROM dbo.HoaDon hd
                    JOIN dbo.PhieuDatCho p ON p.MaDatCho = hd.MaDatCho
                    WHERE hd.MaHD = @Ref;", conn);
                q.Parameters.AddWithValue("@Ref", maThamChieu);
                using var liveRd = await q.ExecuteReaderAsync();
                if (!await liveRd.ReadAsync())
                {
                    isInvalidOrCancelled = true;
                    liveStatus = "Không xác thực được (không tìm thấy hóa đơn VAT)";
                }
                else
                {
                    string pnrState = liveRd.GetString(0);
                    string vatState = liveRd.GetString(1);
                    string soVat = liveRd.GetString(2);
                    var mPrinted = Regex.Match(tomTat, @"VAT-\d{4}-\d+");
                    bool vatNumberMismatch = mPrinted.Success && !string.IsNullOrEmpty(soVat)
                        && !string.Equals(mPrinted.Value, soVat, StringComparison.OrdinalIgnoreCase);

                    if (pnrState is "Đã hủy" or "Hết hạn giữ chỗ" || vatState == "Đã hủy/điều chỉnh" || vatState != "Đã xuất VAT" || vatNumberMismatch)
                    {
                        isInvalidOrCancelled = true;
                        liveStatus = vatNumberMismatch
                            ? $"Bản in đã bị thay thế (Bản in: {mPrinted.Value}, Hiện hành: {soVat})"
                            : $"Đã hủy hoặc điều chỉnh (Đơn: {pnrState}, VAT: {vatState})";
                    }
                    else
                    {
                        liveStatus = $"Đơn: {pnrState} • VAT: {vatState}" + (string.IsNullOrEmpty(soVat) ? "" : $" ({soVat})");
                    }
                }
            }
            else
            {
                // Các loại chứng từ khác (phiếu thu quầy, biên nhận...) xác thực bản ghi gốc đã tồn tại
                liveStatus = "Chứng từ điện tử hợp lệ (đã đối soát bảng ChungTuXacThuc)";
            }

            ViewBag.Found = true;
            ViewBag.Doc = doc;
            ViewBag.LiveStatus = liveStatus;
            ViewBag.IsInvalidOrCancelled = isInvalidOrCancelled;
            return View();
        }
    }
}
