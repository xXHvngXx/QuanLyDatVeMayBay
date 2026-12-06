using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers
{
    [Authorize]
    public class ThongBaoController : Controller
    {
        private readonly INotificationService _notification;

        public ThongBaoController(INotificationService notification)
        {
            _notification = notification;
        }

        [HttpGet]
        public async Task<IActionResult> Index(bool? chuaDoc = null, string? mucDo = null)
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            var items = await _notification.LayGanNhatAsync(loai, ma, 100, chuaDoc, mucDo);
            ViewBag.ChuaDoc = chuaDoc;
            ViewBag.MucDo = mucDo ?? "";
            ViewBag.UnreadCount = await _notification.DemChuaDocAsync(loai, ma);
            return View(items);
        }

        [HttpGet]
        public async Task<IActionResult> Latest(int top = 10)
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            var items = await _notification.LayGanNhatAsync(loai, ma, top);
            int unread = await _notification.DemChuaDocAsync(loai, ma);
            return Json(new
            {
                unreadCount = unread,
                items = items.Select(x => new
                {
                    x.MaThongBao,
                    x.TieuDe,
                    x.NoiDung,
                    duongDan = x.DuongDan ?? "/ThongBao",
                    x.MucDo,
                    x.DaDoc,
                    ngayTao = x.NgayTao.ToString("HH:mm dd/MM/yyyy")
                })
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkRead(long id, string? redirectUrl = null)
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            await _notification.DanhDauDaDocAsync(id, loai, ma);
            if (!string.IsNullOrWhiteSpace(redirectUrl) && Url.IsLocalUrl(redirectUrl))
                return Redirect(redirectUrl);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> MarkReadAjax(long id)
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            await _notification.DanhDauDaDocAsync(id, loai, ma);
            int unread = await _notification.DemChuaDocAsync(loai, ma);
            return Json(new { ok = true, unreadCount = unread });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            await _notification.DanhDauTatCaDaDocAsync(loai, ma);
            TempData["Success"] = "Đã đánh dấu tất cả thông báo là đã đọc.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(long id)
        {
            string loai = User.GetUserType() ?? "KH";
            string ma = User.GetUserId() ?? "";
            await _notification.XoaAsync(id, loai, ma);
            TempData["Success"] = "Đã xóa thông báo.";
            return RedirectToAction("Index");
        }
    }
}
