using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Data;

namespace QL_DatVeMayBay.Controllers
{
    public class UuDaiController : Controller
    {
        private readonly IPromotionLoyaltyService _promoService;
        private readonly IAuditService _audit;

        public UuDaiController(IPromotionLoyaltyService promoService, IAuditService audit)
        {
            _promoService = promoService;
            _audit = audit;
        }

        private string ClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        [HttpGet("/UuDai")]
        public IActionResult Index()
        {
            var dt = DatabaseHelper.ExecuteQuery(@"
                SELECT * FROM dbo.KhuyenMai
                WHERE TrangThai = 1 AND SoLuong > 0
                  AND NgayBatDau <= CAST(GETDATE() AS date)
                  AND NgayKetThuc >= CAST(GETDATE() AS date)
                  AND (MaKHApDung IS NULL OR MaKHApDung = @KH)
                ORDER BY CASE WHEN LoaiKM = 'FLASH_SALE' THEN 0 ELSE 1 END, NgayKetThuc ASC;",
                CommandType.Text, new SqlParameter("@KH", SqlDbType.VarChar, 10) { Value = (object?)(User.IsCustomer() ? User.GetUserId() : null) ?? DBNull.Value });
            ViewBag.Vouchers = dt;

            if (User.IsCustomer())
            {
                string maKH = User.GetUserId()!;
                var dtKh = DatabaseHelper.ExecuteQuery("SELECT HangThanhVien, TongDiem FROM dbo.KhachHang WHERE MaKH = @KH;",
                    CommandType.Text, new SqlParameter("@KH", maKH));
                if (dtKh.Rows.Count > 0)
                {
                    ViewBag.HangThanhVien = dtKh.Rows[0]["HangThanhVien"].ToString();
                    ViewBag.TongDiem = Convert.ToInt32(dtKh.Rows[0]["TongDiem"]);
                }
                ViewBag.LichSuDiem = DatabaseHelper.ExecuteQuery("SELECT TOP 20 * FROM dbo.DiemThuong WHERE MaKH = @KH ORDER BY NgayTao DESC;",
                    CommandType.Text, new SqlParameter("@KH", maKH));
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
        public async Task<IActionResult> KiemTraMa(
            decimal tongTien, string? maTuyenBay = null, string? maHang = null,
            string? maGoiGia = null, string? maHangGhe = null, DateTime? ngayBay = null, decimal tienDichVu = 0m)
        {
            string? maKH = User.IsCustomer() ? User.GetUserId() : null;
            var list = await _promoService.EvaluateVouchersForOrderAsync(maKH, tongTien, maTuyenBay, maHang, maGoiGia, maHangGhe, ngayBay, tienDichVu);
            return Json(list);
        }

        // =========================================================================
        // ADMIN: QUẢN TRỊ KHUYẾN MÃI & BÁO CÁO HIỆU QUẢ (/Admin/KhuyenMai)
        // =========================================================================
        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpGet("/Admin/KhuyenMai")]
        public IActionResult AdminIndex(string? q, string? sua)
        {
            ViewBag.Query = q;
            ViewBag.Edit = string.IsNullOrWhiteSpace(sua) ? null : DatabaseHelper.ExecuteQuery(
                "SELECT * FROM dbo.KhuyenMai WHERE MaKM=@Ma;", CommandType.Text, new SqlParameter("@Ma", sua))
                .AsEnumerable().FirstOrDefault();
            ViewBag.Promos = DatabaseHelper.ExecuteQuery(@"
                SELECT km.*,
                       ISNULL((SELECT SUM(ls.SoTienGiam) FROM dbo.LichSuDungKhuyenMai ls WHERE ls.MaKM = km.MaKM AND ls.TrangThai = N'Đã dùng'), 0) AS TongTienDaGiam,
                       ISNULL((SELECT SUM(pdc.TongTienSauGiam) FROM dbo.PhieuDatCho pdc WHERE pdc.MaKM = km.MaKM AND pdc.TrangThai = N'Đã thanh toán'), 0) AS DoanhThuPhatSinh
                FROM dbo.KhuyenMai km
                 WHERE @Q IS NULL OR km.MaKM LIKE @Q OR km.TenKM LIKE @Q
                ORDER BY km.TrangThai DESC, km.NgayKetThuc DESC;", CommandType.Text,
                 new SqlParameter("@Q", SqlDbType.NVarChar, 130) { Value = string.IsNullOrWhiteSpace(q) ? DBNull.Value : $"%{q.Trim()}%" });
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
                (loaiKM is ("PHAN_TRAM" or "FLASH_SALE") && (phanTramGiam <= 0 || giamToiDa <= 0)) ||
                (loaiKM == "SO_TIEN_CO_DINH" && giaTriGiam <= 0) ||
                apDungChoTuyen?.Length > 100 || apDungChoHang?.Length > 50 || doiTuong?.Length > 40 || moTa?.Length > 400)
            {
                TempData["Error"] = "Kiểm tra khoảng ngày, giá trị giảm (> 0, mã % bắt buộc có Giảm tối đa > 0), số lượt và các trường của ưu đãi.";
                return RedirectToAction(nameof(AdminIndex), new { q });
            }
            string code = maKM.Trim().ToUpperInvariant();
            var existingDt = DatabaseHelper.ExecuteQuery(
                "SELECT TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, SoLuong, GioiHanMoiKhach, NgayBatDau, NgayKetThuc, TrangThai FROM dbo.KhuyenMai WHERE MaKM = @Ma;",
                CommandType.Text, new SqlParameter("@Ma", code));
            object? oldSnapshot = existingDt.Rows.Count > 0 ? new
            {
                TenKM = existingDt.Rows[0]["TenKM"].ToString(),
                LoaiKM = existingDt.Rows[0]["LoaiKM"].ToString(),
                PhanTramGiam = Convert.ToDecimal(existingDt.Rows[0]["PhanTramGiam"]),
                GiaTriGiam = Convert.ToDecimal(existingDt.Rows[0]["GiaTriGiam"]),
                GiamToiDa = Convert.ToDecimal(existingDt.Rows[0]["GiamToiDa"]),
                SoLuong = Convert.ToInt32(existingDt.Rows[0]["SoLuong"]),
                TrangThai = Convert.ToBoolean(existingDt.Rows[0]["TrangThai"])
            } : null;

            DatabaseHelper.ExecuteNonQuery(@"
                MERGE dbo.KhuyenMai WITH (HOLDLOCK) AS t USING (SELECT @Ma AS Ma) AS s ON t.MaKM = s.Ma
                WHEN MATCHED THEN UPDATE SET TenKM=@Ten, LoaiKM=@Loai, PhanTramGiam=@PT, GiaTriGiam=@GT, GiamToiDa=@Max, DonHangToiThieu=@Min,
                    SoLuong=@SL, GioiHanMoiKhach=@GH, NgayBatDau=@BD, NgayKetThuc=@KT, ApDungChoTuyen=@Tuyen, ApDungChoHang=@Hang, DoiTuong=@DT, MoTa=@MT
                WHEN NOT MATCHED THEN INSERT (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, SoLuong, GioiHanMoiKhach, NgayBatDau, NgayKetThuc, ApDungChoTuyen, ApDungChoHang, DoiTuong, MoTa, TrangThai)
                VALUES (@Ma, @Ten, @Loai, @PT, @GT, @Max, @Min, @SL, @GH, @BD, @KT, @Tuyen, @Hang, @DT, @MT, 1);",
                CommandType.Text,
                new SqlParameter("@Ma", code), new SqlParameter("@Ten", tenKM.Trim()), new SqlParameter("@Loai", loaiKM),
                new SqlParameter("@PT", phanTramGiam), new SqlParameter("@GT", giaTriGiam), new SqlParameter("@Max", giamToiDa),
                new SqlParameter("@Min", donHangToiThieu), new SqlParameter("@SL", soLuong), new SqlParameter("@GH", Math.Max(1, gioiHanMoiKhach)),
                new SqlParameter("@BD", ngayBatDau.Date), new SqlParameter("@KT", ngayKetThuc.Date),
                new SqlParameter("@Tuyen", string.IsNullOrWhiteSpace(apDungChoTuyen) ? DBNull.Value : apDungChoTuyen.Trim().ToUpperInvariant()),
                new SqlParameter("@Hang", string.IsNullOrWhiteSpace(apDungChoHang) ? DBNull.Value : apDungChoHang.Trim().ToUpperInvariant()),
                new SqlParameter("@DT", string.IsNullOrWhiteSpace(doiTuong) ? "Tất cả" : doiTuong),
                new SqlParameter("@MT", string.IsNullOrWhiteSpace(moTa) ? DBNull.Value : moTa.Trim()));

            await _audit.LogCriticalAsync("NV", User.GetUserId(), User.GetDisplayName(), "SAVE_PROMO_V5", "KhuyenMai", code,
                oldSnapshot, new { tenKM = tenKM.Trim(), loaiKM, phanTramGiam, giaTriGiam, giamToiDa, soLuong, ngayBatDau, ngayKetThuc },
                diaChiIp: ClientIp(), actorRole: "ADMIN");
            TempData["Success"] = $"Đã lưu chương trình khuyến mãi {code}!";
            return RedirectToAction(nameof(AdminIndex), new { q });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhuyenMai/Toggle")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePromo(string maKM, string? q)
        {
            var oldDt = DatabaseHelper.ExecuteQuery("SELECT TrangThai FROM dbo.KhuyenMai WHERE MaKM = @Ma;",
                CommandType.Text, new SqlParameter("@Ma", maKM));
            bool? oldState = oldDt.Rows.Count > 0 ? Convert.ToBoolean(oldDt.Rows[0]["TrangThai"]) : null;
            DatabaseHelper.ExecuteNonQuery("UPDATE dbo.KhuyenMai SET TrangThai = CASE WHEN TrangThai = 1 THEN 0 ELSE 1 END WHERE MaKM = @Ma;",
                CommandType.Text, new SqlParameter("@Ma", maKM));
            await _audit.LogCriticalAsync("NV", User.GetUserId(), User.GetDisplayName(), "TOGGLE_PROMO", "KhuyenMai", maKM,
                new { TrangThai = oldState }, new { TrangThai = oldState.HasValue ? !oldState.Value : (bool?)null }, diaChiIp: ClientIp());
            TempData["Success"] = $"Đã cập nhật trạng thái mã {maKM}.";
            return RedirectToAction(nameof(AdminIndex), new { q });
        }

        [Authorize(Policy = AuthPolicies.QuanTri)]
        [HttpPost("/Admin/KhuyenMai/Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePromo(string maKM, string? q, string? returnUrl)
        {
            var oldDt = DatabaseHelper.ExecuteQuery("SELECT TenKM, LoaiKM, SoLuong, TrangThai FROM dbo.KhuyenMai WHERE MaKM = @Ma;",
                CommandType.Text, new SqlParameter("@Ma", maKM));
            object? oldSnap = oldDt.Rows.Count > 0 ? new { TenKM = oldDt.Rows[0]["TenKM"], LoaiKM = oldDt.Rows[0]["LoaiKM"], SoLuong = oldDt.Rows[0]["SoLuong"] } : null;
            int count;
            try
            {
                count = DatabaseHelper.ExecuteNonQuery("""
                    DELETE FROM dbo.KhuyenMai WHERE MaKM=@Ma
                        AND NOT EXISTS (SELECT 1 FROM dbo.PhieuDatCho WHERE MaKM=@Ma)
                        AND NOT EXISTS (SELECT 1 FROM dbo.LichSuDungKhuyenMai WHERE MaKM=@Ma)
                        AND NOT EXISTS (SELECT 1 FROM dbo.KhieuNai WHERE MaKM=@Ma);
                    """, CommandType.Text, new SqlParameter("@Ma", maKM));
            }
            catch (SqlException ex) when (ex.Number == 547) { count = 0; }
            if (count > 0)
                await _audit.LogCriticalAsync("NV", User.GetUserId(), User.GetDisplayName(), "DELETE_UNUSED_PROMO", "KhuyenMai",
                    maKM, oldSnap, null, diaChiIp: ClientIp());
            TempData[count > 0 ? "Success" : "Error"] = count > 0 ? $"Đã xóa mã {maKM}." :
                "Mã đã có hồ sơ liên quan. Dùng tạm dừng để ngừng áp dụng.";
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(AdminIndex), new { q });
        }

    }
}
