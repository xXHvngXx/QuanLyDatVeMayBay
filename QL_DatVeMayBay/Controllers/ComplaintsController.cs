using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Controllers;

public sealed class ComplaintsController(IConfiguration config, IAssignmentService assignments,
    INotificationService notifications, ITimelineService timeline, IAuditService audit) : Controller
{
    private const string Type = "KHIEU_NAI";
    public static IReadOnlyList<string> Categories { get; } = ["Chuyến bay", "Thanh toán", "Hành lý", "Chất lượng dịch vụ", "Khác"];
    private readonly string _connectionString = config.GetConnectionString("DefaultConnection")!;

    [Authorize(Policy = AuthPolicies.KhachHang)]
    [HttpGet("/HoTro/KhieuNai")]
    public IActionResult Mine(int? id, string? maDatCho, string? maVe)
    {
        string customer = User.GetUserId()!;
        ViewBag.Bookings = DatabaseHelper.ExecuteQuery("""
            SELECT MaDatCho FROM dbo.PhieuDatCho WHERE MaKH = @KH ORDER BY NgayDat DESC;
            """, CommandType.Text, new SqlParameter("@KH", customer));
        ViewBag.SelectedBooking = maDatCho;
        ViewBag.SelectedTicket = maVe;
        var complaints = DatabaseHelper.ExecuteQuery("""
            SELECT k.*, km.NgayKetThuc, km.GiaTriGiam
            FROM dbo.KhieuNai k LEFT JOIN dbo.KhuyenMai km ON k.MaKM = km.MaKM
            WHERE k.MaKH = @KH ORDER BY CASE WHEN k.MaKhieuNai = @Id THEN 0 ELSE 1 END, k.NgayGui DESC;
            """, CommandType.Text, new SqlParameter("@KH", customer),
            new SqlParameter("@Id", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value });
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

        using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        using var cmd = new SqlCommand("""
            IF @MaVe IS NOT NULL
            BEGIN
                DECLARE @PNR varchar(15);
                SELECT @PNR = v.MaDatCho FROM dbo.VeMayBay v
                JOIN dbo.PhieuDatCho p ON p.MaDatCho = v.MaDatCho
                WHERE v.MaVe = @MaVe AND p.MaKH = @KH AND (@MaDatCho IS NULL OR p.MaDatCho = @MaDatCho);
                IF @PNR IS NULL RETURN;
                SET @MaDatCho = @PNR;
            END;
            IF @MaDatCho IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM dbo.PhieuDatCho WHERE MaKH = @KH AND MaDatCho = @MaDatCho) RETURN;
            INSERT dbo.KhieuNai (MaKH, MaDatCho, MaVe, ChuDe, NoiDung, PhanLoai)
            OUTPUT inserted.MaKhieuNai VALUES (@KH, @MaDatCho, @MaVe, @ChuDe, @NoiDung, @PhanLoai);
            """, conn);
        cmd.Parameters.AddWithValue("@KH", customer);
        cmd.Parameters.Add("@MaDatCho", SqlDbType.VarChar, 15).Value = (object?)maDatCho ?? DBNull.Value;
        cmd.Parameters.Add("@MaVe", SqlDbType.VarChar, 25).Value = (object?)maVe ?? DBNull.Value;
        cmd.Parameters.AddWithValue("@ChuDe", chuDe);
        cmd.Parameters.AddWithValue("@NoiDung", noiDung);
        cmd.Parameters.AddWithValue("@PhanLoai", phanLoai!);
        if (await cmd.ExecuteScalarAsync() is not int id)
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
    public IActionResult Queue(int? id, string? trangThai, string? phanLoai)
    {
        ViewBag.Status = trangThai;
        ViewBag.Id = id;
        ViewBag.Category = phanLoai;
        var rows = DatabaseHelper.ExecuteQuery("""
            SELECT TOP (100) k.*, kh.TenKH, COALESCE(assignee.MaNVDuocGiao, k.MaNV) AS NguoiPhuTrach
            FROM dbo.KhieuNai k JOIN dbo.KhachHang kh ON kh.MaKH = k.MaKH
            OUTER APPLY (SELECT TOP (1) pc.MaNVDuocGiao FROM dbo.PhanCongXuLy pc
                WHERE pc.LoaiDoiTuong = 'KHIEU_NAI' AND pc.MaDoiTuong = CONVERT(varchar(50), k.MaKhieuNai)
                    AND pc.TrangThai <> N'Chuyển giao' ORDER BY pc.MaPhanCong DESC) assignee
            WHERE k.MaKhieuNai = @Id OR ((@TT IS NULL OR k.TrangThai = @TT) AND (@Loai IS NULL OR k.PhanLoai=@Loai))
            ORDER BY CASE WHEN k.MaKhieuNai = @Id THEN 0 WHEN k.TrangThai <> N'Đã phản hồi' THEN 1 ELSE 2 END, k.NgayGui DESC;
            """, CommandType.Text, new SqlParameter("@TT", SqlDbType.NVarChar, 20) { Value = (object?)trangThai ?? DBNull.Value },
            new SqlParameter("@Id", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value },
            new SqlParameter("@Loai", SqlDbType.NVarChar, 30) { Value = (object?)phanLoai ?? DBNull.Value });
        var selected = rows.AsEnumerable().FirstOrDefault(r => Equals(r["MaKhieuNai"], id));
        if (selected != null && !selected.IsNull("MaDatCho"))
        {
            ViewBag.BookingHistory = DatabaseHelper.ExecuteQuery("""
                SELECT N'Vé' AS Loai, v.MaVe AS Ma, v.TrangThai AS TrangThai, p.NgayDat AS Ngay, v.GiaVe AS SoTien
                FROM dbo.PhieuDatCho p JOIN dbo.VeMayBay v ON v.MaDatCho=p.MaDatCho WHERE p.MaDatCho=@PNR
                UNION ALL
                SELECT N'Hóa đơn', h.MaHD, h.TrangThai, h.NgayThanhToan, h.TongTien
                FROM dbo.HoaDon h WHERE h.MaDatCho=@PNR
                UNION ALL
                SELECT y.LoaiYeuCau, CONVERT(varchar(25),y.MaYeuCau), y.TrangThai, y.NgayYeuCau,
                    CASE WHEN y.LoaiYeuCau = N'Hủy vé' THEN y.SoTienHoan ELSE y.PhiPhat+y.PhiChenhLech END
                FROM dbo.YeuCauHuyDoiVe y JOIN dbo.VeMayBay v ON v.MaVe=y.MaVe WHERE v.MaDatCho=@PNR
                ORDER BY Ngay DESC;
                """, CommandType.Text, new SqlParameter("@PNR", selected["MaDatCho"]));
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
        using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        using var tx = conn.BeginTransaction();
        using var cmd = new SqlCommand("""
            DECLARE @KH varchar(10);
            SELECT @KH = k.MaKH
            FROM dbo.KhieuNai k WITH (UPDLOCK, HOLDLOCK)
            WHERE k.MaKhieuNai = @Id
              AND ((@Resolve = 1 AND k.TrangThai = N'Đang xử lý') OR (@Resolve = 0 AND k.TrangThai = N'Chờ tiếp nhận'))
              AND (@Lead = 1 OR (@Resolve = 1 AND k.MaNV = @NV)
                OR (@Resolve = 0 AND NOT EXISTS (
                    SELECT 1 FROM dbo.PhanCongXuLy pc
                    WHERE pc.LoaiDoiTuong = 'KHIEU_NAI' AND pc.MaDoiTuong = CONVERT(varchar(50), @Id)
                      AND pc.TrangThai <> N'Chuyển giao' AND pc.MaNVDuocGiao <> @NV)));
            IF @KH IS NULL RETURN;
            IF @Voucher IS NOT NULL
                INSERT dbo.KhuyenMai (MaKM, TenKM, LoaiKM, GiaTriGiam, GiamToiDa, NgayBatDau,
                    NgayKetThuc, SoLuong, GioiHanMoiKhach, MaKHApDung)
                VALUES (@Voucher, N'Voucher hỗ trợ khách hàng', 'SO_TIEN_CO_DINH', @Credit, @Credit,
                    CAST(GETDATE() AS date), DATEADD(DAY, 29, CAST(GETDATE() AS date)), 1, 1, @KH);
            UPDATE dbo.KhieuNai
            SET MaNV = @NV, TrangThai = CASE WHEN @Resolve = 1 THEN N'Đã phản hồi' ELSE N'Đang xử lý' END,
                NgayTiepNhan = COALESCE(NgayTiepNhan, GETDATE()),
                NgayPhanHoi = CASE WHEN @Resolve = 1 THEN GETDATE() END, PhanHoi = @Reply, MaKM = @Voucher, KetQua = @Outcome
            WHERE MaKhieuNai = @Id;

            UPDATE dbo.PhanCongXuLy
            SET MaNVDuocGiao = @NV,
                TrangThai = CASE WHEN @Resolve = 1 THEN N'Hoàn tất' ELSE N'Đang xử lý' END,
                NgayTiepNhan = COALESCE(NgayTiepNhan, GETDATE()),
                NgayHoanTat = CASE WHEN @Resolve = 1 THEN GETDATE() END
            WHERE MaPhanCong = (SELECT TOP (1) MaPhanCong FROM dbo.PhanCongXuLy
                WHERE LoaiDoiTuong = 'KHIEU_NAI' AND MaDoiTuong = CONVERT(varchar(50), @Id)
                    AND TrangThai <> N'Chuyển giao' ORDER BY MaPhanCong DESC);
            SELECT @KH;
            """, conn, tx);
        cmd.Parameters.AddWithValue("@Id", id);
        cmd.Parameters.AddWithValue("@NV", staff);
        cmd.Parameters.AddWithValue("@Lead", User.IsTeamLead());
        cmd.Parameters.AddWithValue("@Resolve", resolve);
        cmd.Parameters.Add("@Voucher", SqlDbType.VarChar, 20).Value = (object?)voucher ?? DBNull.Value;
        cmd.Parameters.AddWithValue("@Credit", credit.GetValueOrDefault());
        cmd.Parameters.Add("@Outcome", SqlDbType.NVarChar, 30).Value = (object?)outcome ?? DBNull.Value;
        cmd.Parameters.Add("@Reply", SqlDbType.NVarChar, 1500).Value = (object?)reply ?? DBNull.Value;
        if (await cmd.ExecuteScalarAsync() is not string customer)
        {
            TempData["Error"] = "Khiếu nại đã thay đổi hoặc được giao cho nhân viên khác.";
            return RedirectToAction(nameof(Queue), new { id });
        }

        tx.Commit();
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
