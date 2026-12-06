using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class FlightOpsController : Controller
    {
        [HttpGet("/TrangThaiChuyenBay")]
        public IActionResult TrangThaiChuyenBay(string? maChuyenBay = null, DateTime? ngay = null, string? sanBayDi = null, string? sanBayDen = null)
        {
            DateTime filterDate = ngay?.Date ?? DateTime.Today;
            var dt = FlightOperationsQueries.GetFlightStatus(maChuyenBay, filterDate, sanBayDi, sanBayDen);

            ViewBag.ChuyenBays = dt;
            ViewBag.MaChuyenBay = maChuyenBay ?? "";
            ViewBag.Ngay = filterDate.ToString("yyyy-MM-dd");
            ViewBag.SanBayDi = sanBayDi ?? "";
            ViewBag.SanBayDen = sanBayDen ?? "";
            ViewBag.SanBays = FlightOperationsQueries.GetAirports();
            return View();
        }
    }
}
