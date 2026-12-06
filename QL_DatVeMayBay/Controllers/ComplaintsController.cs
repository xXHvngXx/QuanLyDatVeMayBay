using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers;

public sealed class ComplaintsController(ComplaintDataService data, IAssignmentService assignments,
    INotificationService notifications, ITimelineService timeline, IAuditService audit) : Controller
{
    private const string Type = "KHIEU_NAI";
    public static IReadOnlyList<string> Categories { get; } = ["Chuyến bay", "Thanh toán", "Hành lý", "Chất lượng dịch vụ", "Khác"];

    [Authorize(Policy = AuthPolicies.KhachHang)]
    [HttpGet("/HoTro/KhieuNai")]
    public IActionResult Mine(int? id, string? maDatCho, string? maVe)
    {
        string customer = User.GetUserId()!;
        ViewBag.Bookings = data.GetBookings(customer);
        ViewBag.SelectedBooking = maDatCho;
        ViewBag.SelectedTicket = maVe;
        var complaints = data.GetComplaints(customer, id);
        return View(complaints);
    }

    [Authorize(Policy = AuthPolicies.KhachHang)]
    [HttpPost("/HoTro/KhieuNai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string? chuDe, string? noiDung, string? maDatCho, string? maVe, string? phanLoai)
    {
        string customer = User.GetUserId()!;
        chuDe = chuDe?.Trim();
        noiDung = noiDung?.Trim();
        maDatCho = Code(maDatCho);
        maVe = Code(maVe);
        if (string.IsNullOrEmpty(chuDe) || chuDe.Length > 100 || string.IsNullOrEmpty(noiDung) || noiDung.Length > 1500
            || maDatCho?.Length > 15 || maVe?.Length > 25 || !Categories.Contains(phanLoai ?? ""))
        {
            TempData["Error"] = "Vui lòng nhập chủ đề và nội dung hợp lệ.";
            return RedirectToAction(nameof(Mine), new { maDatCho, maVe });
        }

        if (await data.SubmitAsync(customer, chuDe, noiDung, maDatCho, maVe, phanLoai) is not int id)
        {
            TempData["Error"] = "Mã vé hoặc mã đặt chỗ không thuộc tài khoản của bạn.";
            return RedirectToAction(nameof(Mine));
        }

        string reference = id.ToString();
        await timeline.AddAsync(Type, reference, "KH", customer, User.GetDisplayName(), "Gửi khiếu nại", "Chờ tiếp nhận");
        await assignments.PhanCongTuDongAsync(Type, reference, 4, $"Khiếu nại #{id}",
            "Có một khiếu nại mới cần tiếp nhận.", $"/Admin/KhieuNai?id={id}");
        await LogAsync("KH", "SUBMIT_COMPLAINT", id, new { maDatCho, maVe });
        TempData["Success"] = $"Đã gửi khiếu nại #{id}.";
        return RedirectToAction(nameof(Mine), new { id });
    }

    [Authorize(Policy = AuthPolicies.CSKH)]
    [HttpGet("/Admin/KhieuNai")]
    public IActionResult Queue(int? id, string? trangThai, string? phanLoai, int page = 1, int pageSize = 20)
    {
        ViewBag.Status = trangThai;
        ViewBag.Id = id;
        ViewBag.Category = phanLoai;
        var rows = this.ShowPage(data.GetQueue(id, trangThai, phanLoai, page, pageSize));
        var selected = rows.AsEnumerable().FirstOrDefault(r => Equals(r["MaKhieuNai"], id));
        if (selected != null && !selected.IsNull("MaDatCho"))
        {
            ViewBag.BookingHistory = data.GetBookingHistory(selected["MaDatCho"].ToString()!);
        }
        return View(rows);
    }

    [Authorize(Policy = AuthPolicies.CSKH)]
    [HttpPost("/Admin/KhieuNai/TiepNhan")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Accept(int id) => UpdateAsync(id, null, null, null, resolve: false);

    [Authorize(Policy = AuthPolicies.CSKH)]
    [HttpPost("/Admin/KhieuNai/PhanHoi")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(int id, string? phanHoi, long? giaTriVoucher, string? ketQua)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(phanHoi) || phanHoi.Trim().Length > 1500
            || ketQua is not ("Đã giải đáp" or "Cấp voucher" or "Từ chối bồi hoàn")
            || giaTriVoucher is < 0 or > 10_000_000 || (ketQua == "Cấp voucher") != (giaTriVoucher > 0))
        {
            TempData["Error"] = "Kiểm tra lại nội dung phản hồi và số tiền voucher (tối đa 10.000.000đ).";
            return RedirectToAction(nameof(Queue), new { id });
        }
        return await UpdateAsync(id, phanHoi.Trim(), giaTriVoucher, ketQua, resolve: true);
    }

    private async Task<IActionResult> UpdateAsync(int id, string? reply, long? credit, string? outcome, bool resolve)
    {
        string staff = User.GetUserId()!;
        string? voucher = credit > 0 ? $"KN{id}-{Guid.NewGuid().ToString("N")[..7]}".ToUpperInvariant() : null;
        if (await data.UpdateAsync(id, reply, credit, outcome, resolve, staff, User.IsTeamLead(), voucher) is not string customer)
        {
            TempData["Error"] = "Khiếu nại đã thay đổi hoặc được giao cho nhân viên khác.";
            return RedirectToAction(nameof(Queue), new { id });
        }

        string reference = id.ToString();
        string status = resolve ? "Đã phản hồi" : "Đang xử lý";
        await timeline.AddAsync(Type, reference, "NV", staff, User.GetDisplayName(), resolve ? "Phản hồi khiếu nại" : "Tiếp nhận khiếu nại", status);
        await LogAsync("NV", resolve ? "RESOLVE_COMPLAINT" : "ACCEPT_COMPLAINT", id, new { status, voucher, outcome });
        await notifications.GuiAsync("KH", customer, Type, $"Khiếu nại #{id}: {status}",
            voucher == null ? "Xem tiến độ xử lý trong mục Khiếu nại." : $"Xem phản hồi và voucher cá nhân {voucher}.",
            $"/HoTro/KhieuNai?id={id}", reference);
        TempData["Success"] = resolve ? "Đã gửi phản hồi cho khách hàng." : "Đã tiếp nhận khiếu nại.";
        return RedirectToAction(nameof(Queue), new { id });
    }

    private Task LogAsync(string actor, string action, int id, object changes) =>
        audit.LogAsync(actor, User.GetUserId(), User.GetDisplayName(), action, "KhieuNai", id.ToString(), null,
            changes, HttpContext.Connection.RemoteIpAddress?.ToString());

    private static string? Code(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
