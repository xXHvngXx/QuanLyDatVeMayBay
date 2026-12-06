using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers
{
    public class UuDaiController : Controller
    {
        private readonly IPromotionLoyaltyService _promoService;
        private readonly PromotionCatalogService _catalog;
        private readonly IAuditService _audit;

        public UuDaiController(IPromotionLoyaltyService promoService, IAuditService audit, PromotionCatalogService catalog)
        {
            _promoService = promoService;
            _audit = audit;
            _catalog = catalog;
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/UuDai/LuuVoucher")]
        [ValidateAntiForgeryToken]
        public IActionResult SaveVoucher(string? maKM)
        {
            string code = maKM?.Trim().ToUpperInvariant() ?? "";
            bool ok = code.Length is > 0 and <= 20 && SavedVoucherService.Save(User.GetUserId()!, code);
            TempData[ok ? "Success" : "Error"] = ok ? "Đã lưu voucher." : "Mã ưu đãi không còn khả dụng.";
            return RedirectToAction(nameof(Index));
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [HttpGet("/UuDai")]
        public IActionResult Index()
        {
            var dt = _catalog.GetAvailablePromotions(User.IsCustomer() ? User.GetUserId() : null);
            ViewBag.Vouchers = dt;

            if (User.IsCustomer())
            {
                string maKH = User.GetUserId()!;
                var dtKh = _catalog.GetMembership(maKH);
                if (dtKh.Rows.Count > 0)
                {
                    ViewBag.HangThanhVien = dtKh.Rows[0]["HangThanhVien"].ToString();
                    ViewBag.TongDiem = Convert.ToInt32(dtKh.Rows[0]["TongDiem"]);
                }
                ViewBag.LichSuDiem = _catalog.GetPointHistory(maKH);
            }
            return View();
        }

        [Authorize(Policy = AuthPolicies.KhachHang)]
        [HttpPost("/UuDai/DoiDiem")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DoiDiem(int soDiem)
        {
            var (ok, msg, _) = await _promoService.RedeemPointsForVoucherAsync(User.GetUserId()!, soDiem, ClientIp());
            if (ok) TempData["Success"] = msg; else TempData["Error"] = msg;
            return RedirectToAction("Index");
        }

        [HttpGet("/UuDai/KiemTraMa")]
        public async Task<IActionResult> KiemTraMa(decimal tongTien, string? maTuyenBay = null, string? maHang = null)
        {
            string? maKH = User.IsCustomer() ? User.GetUserId() : null;
            var list = await _promoService.EvaluateVouchersForOrderAsync(maKH, tongTien, maTuyenBay, maHang);
            return Json(list);
        }

        // =========================================================================
        // ADMIN: QUẢN TRỊ KHUYẾN MÃI & BÁO CÁO HIỆU QUẢ (/Admin/KhuyenMai)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/KhuyenMai")]
        public IActionResult AdminIndex(string? q, string? sua, string sort = "default", int page = 1, int pageSize = 20)
        {
            sort = StaffQueueService.NormalizeSort(sort);
            ViewBag.Query = q;
            ViewBag.Sort = sort;
            ViewBag.EnableSort = true;
            ViewBag.Edit = string.IsNullOrWhiteSpace(sua) ? null : _catalog.FindPromotion(sua);
            ViewBag.Promos = this.ShowPage(_catalog.GetAdminPromotions(q, page, pageSize, sort));
            return View();
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhuyenMai/Save")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePromo(
            string maKM, string tenKM, string loaiKM, decimal phanTramGiam, decimal giaTriGiam,
            decimal giamToiDa, decimal donHangToiThieu, int soLuong, int gioiHanMoiKhach,
            DateTime ngayBatDau, DateTime ngayKetThuc, string? apDungChoTuyen, string? apDungChoHang,
            string? doiTuong, string? moTa, string? q)
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(maKM) || maKM.Trim().Length > 20 ||
                string.IsNullOrWhiteSpace(tenKM) || tenKM.Trim().Length > 120 || soLuong < 0 ||
                gioiHanMoiKhach < 1 || ngayBatDau.Year < 1753 || ngayKetThuc < ngayBatDau ||
                loaiKM is not ("PHAN_TRAM" or "SO_TIEN_CO_DINH" or "FLASH_SALE" or "MIEN_PHI_DICH_VU") ||
                phanTramGiam is < 0 or > 100 || giaTriGiam < 0 || giamToiDa < 0 || donHangToiThieu < 0 ||
                apDungChoTuyen?.Length > 100 || apDungChoHang?.Length > 50 || doiTuong?.Length > 40 || moTa?.Length > 400)
            {
                TempData["Error"] = "Kiểm tra khoảng ngày, giá trị giảm, số lượt và các trường của ưu đãi.";
                return RedirectToAction(nameof(AdminIndex), new { q });
            }
            string code = maKM.Trim().ToUpperInvariant();
            _catalog.SavePromotion(code, tenKM, loaiKM, phanTramGiam, giaTriGiam, giamToiDa, donHangToiThieu, soLuong, gioiHanMoiKhach, ngayBatDau, ngayKetThuc, apDungChoTuyen, apDungChoHang, doiTuong, moTa);

            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_PROMO_V3", "KhuyenMai", code, null,
                new { tenKM, loaiKM, phanTramGiam, giaTriGiam, ngayBatDau, ngayKetThuc }, ClientIp());
            TempData["Success"] = $"Đã lưu chương trình khuyến mãi {code}!";
            return RedirectToAction(nameof(AdminIndex), new { q });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhuyenMai/Toggle")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePromo(string maKM, string? q)
        {
            _catalog.TogglePromotion(maKM);
            await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_PROMO", "KhuyenMai", maKM, null, null, ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái mã {maKM}.";
            return RedirectToAction(nameof(AdminIndex), new { q });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhuyenMai/Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePromo(string maKM, string? q, string? returnUrl)
        {
            int count;
            try
            {
                count = _catalog.DeleteUnusedPromotion(maKM);
            }
            catch (SqlException ex) when (ex.Number == 547) { count = 0; }
            if (count > 0)
                await _audit.LogAsync("NV", User.GetUserId(), User.GetDisplayName(), "DELETE_UNUSED_PROMO", "KhuyenMai",
                    maKM, null, null, ClientIp());
            TempData[count > 0 ? "Success" : "Error"] = count > 0 ? $"Đã xóa mã {maKM}." :
                "Mã đã có hồ sơ liên quan. Dùng tạm dừng để ngừng áp dụng.";
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(AdminIndex), new { q });
        }

    }
}
