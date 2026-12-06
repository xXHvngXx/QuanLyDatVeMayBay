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

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT MaXacThuc, LoaiChungTu, MaThamChieu, TieuDe, NguoiLap, NguoiDuyet, NguoiNhan, TongTien, NgayPhatHanh, DuLieuTomTat
                FROM dbo.ChungTuXacThuc
                WHERE MaXacThuc = @Ma;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Ma", ma.Trim().ToUpperInvariant());
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync())
            {
                ViewBag.Found = false;
                ViewBag.Ma = ma;
                return View();
            }

            ViewBag.Found = true;
            ViewBag.Doc = new Dictionary<string, object?>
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
            return View();
        }
    }
}
