using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;

namespace QL_DatVeMayBay.Controllers;

[Authorize(Policy = AuthPolicies.QuanTri)]
public class FlightReviewsController : Controller
{
    [HttpGet("/Admin/DanhGia")]
    public IActionResult Index(int page = 1, int pageSize = 20, int? soSao = null)
    {
        var result = DatabaseHelper.QueryPage("""
            SELECT dg.*, kh.TenKH
            FROM dbo.DanhGiaChuyenBay dg JOIN dbo.KhachHang kh ON dg.MaKH = kh.MaKH
            WHERE (@Stars IS NULL OR dg.SoSao = @Stars)
            ORDER BY dg.NgayDanhGia DESC, dg.MaDanhGia DESC;
            """, page, pageSize, new SqlParameter("@Stars", System.Data.SqlDbType.Int)
            { Value = (object?)soSao ?? DBNull.Value });
        return View(this.ShowPage(result));
    }
}
