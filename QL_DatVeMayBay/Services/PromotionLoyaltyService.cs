using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Data;

namespace QL_DatVeMayBay.Services
{
    public record VoucherEligibility(
        string MaKM,
        string TenKM,
        string LoaiKM,
        decimal PhanTramGiam,
        decimal GiaTriGiam,
        decimal GiamToiDa,
        decimal DonHangToiThieu,
        bool HopLe,
        string LyDo,
        decimal UocTinhGiam);

    public interface IPromotionLoyaltyService
    {
        Task<List<VoucherEligibility>> EvaluateVouchersForOrderAsync(string? maKH, decimal tongTien, string? maTuyenBay, string? maHang);
        Task<(bool Ok, string Message, string? NewVoucherCode)> RedeemPointsForVoucherAsync(string maKH, int soDiem, string? ip);
    }

    public class PromotionLoyaltyService : IPromotionLoyaltyService
    {
        private readonly string _connStr;
        private readonly INotificationService _notification;
        private readonly IAuditService _audit;
        private readonly ILogger<PromotionLoyaltyService> _logger;

        public PromotionLoyaltyService(
            IConfiguration config,
            INotificationService notification,
            IAuditService audit,
            ILogger<PromotionLoyaltyService> logger)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _notification = notification;
            _audit = audit;
            _logger = logger;
        }

        public async Task<List<VoucherEligibility>> EvaluateVouchersForOrderAsync(string? maKH, decimal tongTien, string? maTuyenBay, string? maHang)
        {
            var results = new List<VoucherEligibility>();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            string hangTV = "Thường";
            string loaiKH = "Việt Nam";
            if (!string.IsNullOrWhiteSpace(maKH))
            {
                using var qKH = new SqlCommand("SELECT ISNULL(HangThanhVien, N'Thường'), LoaiKhachHang FROM dbo.KhachHang WHERE MaKH = @KH;", conn);
                qKH.Parameters.AddWithValue("@KH", maKH);
                using var rd = await qKH.ExecuteReaderAsync();
                if (await rd.ReadAsync()) { hangTV = rd.GetString(0); loaiKH = rd.GetString(1); }
            }

            const string sql = @"
                SELECT MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu,
                       SoLuong, GioiHanMoiKhach, ApDungChoHang, ApDungChoTuyen, DoiTuong,
                       (SELECT COUNT(*) FROM dbo.LichSuDungKhuyenMai ls WHERE ls.MaKM = km.MaKM AND ls.MaKH = @KH AND ls.TrangThai IN (N'Đang giữ', N'Đã dùng')) AS DaDungKH
                FROM dbo.KhuyenMai km
                WHERE TrangThai = 1 AND CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc
                  AND (MaKHApDung IS NULL OR MaKHApDung = @KH)
                ORDER BY GiamToiDa DESC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@KH", maKH ?? "");
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                string code = r.GetString(0);
                string ten = r.GetString(1);
                string loai = r.GetString(2);
                decimal pt = r.GetDecimal(3);
                decimal gt = r.GetDecimal(4);
                decimal maxG = r.GetDecimal(5);
                decimal minOrder = r.GetDecimal(6);
                int sl = r.GetInt32(7);
                int limitKh = r.GetInt32(8);
                string? apHang = r.IsDBNull(9) ? null : r.GetString(9);
                string? apTuyen = r.IsDBNull(10) ? null : r.GetString(10);
                string doiTuong = r.IsDBNull(11) ? "Tất cả" : r.GetString(11);
                int daDung = r.GetInt32(12);

                string? reason = null;
                if (sl <= 0) reason = "Mã đã hết lượt sử dụng.";
                else if (!string.IsNullOrWhiteSpace(maKH) && daDung >= limitKh) reason = $"Bạn đã sử dụng mã này {daDung}/{limitKh} lần.";
                else if (tongTien < minOrder) reason = $"Đơn tối thiểu {minOrder:N0}đ (thiếu {(minOrder - tongTien):N0}đ).";
                else if (doiTuong == "Hạng Vàng trở lên" && hangTV is not ("Vàng" or "Bạch kim")) reason = "Chỉ dành cho hội viên hạng Vàng hoặc Bạch kim.";
                else if (doiTuong == "Doanh nghiệp" && loaiKH != "Doanh nghiệp") reason = "Chỉ áp dụng cho tài khoản Doanh nghiệp.";
                else if (!string.IsNullOrWhiteSpace(apTuyen) && !string.IsNullOrWhiteSpace(maTuyenBay) && !apTuyen.Contains(maTuyenBay, StringComparison.OrdinalIgnoreCase))
                    reason = $"Chỉ áp dụng cho tuyến {apTuyen}.";
                else if (!string.IsNullOrWhiteSpace(apHang) && !string.IsNullOrWhiteSpace(maHang) && !apHang.Contains(maHang, StringComparison.OrdinalIgnoreCase))
                    reason = $"Chỉ áp dụng cho hãng bay {apHang}.";

                decimal discount = loai == "SO_TIEN_CO_DINH" ? gt : Math.Round(tongTien * (pt / 100m) / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
                if (maxG > 0 && discount > maxG) discount = maxG;
                if (discount > tongTien) discount = tongTien;

                results.Add(new VoucherEligibility(code, ten, loai, pt, gt, maxG, minOrder, reason == null, reason ?? "Đủ điều kiện áp dụng", reason == null ? discount : 0m));
            }
            return results;
        }

        public async Task<(bool Ok, string Message, string? NewVoucherCode)> RedeemPointsForVoucherAsync(string maKH, int soDiem, string? ip)
        {
            if (soDiem < 500 || soDiem % 500 != 0)
                return (false, "Số điểm đổi phải là bội số của 500 điểm (500 điểm = voucher giảm 50.000đ).", null);

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                int curPoints = 0;
                using (var q = new SqlCommand("SELECT TongDiem FROM dbo.KhachHang WITH (UPDLOCK) WHERE MaKH = @KH;", conn, tx))
                {
                    q.Parameters.AddWithValue("@KH", maKH);
                    curPoints = Convert.ToInt32(await q.ExecuteScalarAsync());
                }

                if (curPoints < soDiem)
                {
                    DatabaseHelper.SafeRollback(tx);
                    return (false, $"Bạn hiện chỉ có {curPoints:N0} điểm SkyMiles, không đủ để đổi {soDiem:N0} điểm.", null);
                }

                decimal voucherValue = (soDiem / 500m) * 50000m;
                string code = $"SKY{DateTime.Now:MMdd}{Random.Shared.Next(1000, 9999)}";

                using (var insKM = new SqlCommand(@"
                    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, DoiTuong, MoTa, TrangThai)
                    VALUES (@Code, @Ten, 'SO_TIEN_CO_DINH', 0, @Val, @Val, 500000, CAST(GETDATE() AS date), DATEADD(MONTH, 3, CAST(GETDATE() AS date)), 1, 1, N'Tất cả', @MoTa, 1);", conn, tx))
                {
                    insKM.Parameters.AddWithValue("@Code", code);
                    insKM.Parameters.AddWithValue("@Ten", $"Voucher đổi điểm SkyMiles {voucherValue:N0}đ ({maKH})");
                    insKM.Parameters.AddWithValue("@Val", voucherValue);
                    insKM.Parameters.AddWithValue("@MoTa", $"Đổi từ {soDiem:N0} điểm SkyMiles, hiệu lực 3 tháng.");
                    await insKM.ExecuteNonQueryAsync();
                }

                using (var insPts = new SqlCommand(@"
                    INSERT INTO dbo.DiemThuong (MaKH, Diem, Loai, LyDo, NgayTao)
                    VALUES (@KH, @Diem, N'Đổi', @LyDo, GETDATE());", conn, tx))
                {
                    insPts.Parameters.AddWithValue("@KH", maKH);
                    insPts.Parameters.AddWithValue("@Diem", -soDiem);
                    insPts.Parameters.AddWithValue("@LyDo", $"Đổi {soDiem:N0} điểm lấy mã giảm giá {code} ({voucherValue:N0}đ)");
                    await insPts.ExecuteNonQueryAsync();
                }

                using (var upKH = new SqlCommand("UPDATE dbo.KhachHang SET TongDiem = TongDiem - @Diem WHERE MaKH = @KH;", conn, tx))
                {
                    upKH.Parameters.AddWithValue("@Diem", soDiem);
                    upKH.Parameters.AddWithValue("@KH", maKH);
                    await upKH.ExecuteNonQueryAsync();
                }

                tx.Commit();

                await _notification.GuiAsync("KH", maKH, "DOI_DIEM_VOUCHER",
                    $"Đổi điểm thành công: Mã {code} (-{voucherValue:N0}đ)",
                    $"Bạn đã đổi {soDiem:N0} điểm SkyMiles lấy mã giảm giá {code} trị giá {voucherValue:N0}đ (hạn 3 tháng).",
                    "/UuDai", code, "Thông tin", guiEmail: true);

                await _audit.LogAsync("KH", maKH, maKH, "REDEEM_SKYMILES", "KhuyenMai", code, null, new { soDiem, voucherValue }, ip);
                return (true, $"Đổi thành công! Mã voucher của bạn là {code} (giảm {voucherValue:N0}đ).", code);
            }
            catch (SqlException ex)
            {
                DatabaseHelper.SafeRollback(tx);
                return (false, "Lỗi đổi điểm: " + DatabaseHelper.ExtractUserSqlMessage(ex), null);
            }
            catch (Exception ex)
            {
                DatabaseHelper.SafeRollback(tx);
                _logger.LogError(ex, "Lỗi hệ thống khi đổi điểm SkyMiles ({SoDiem}) cho khách hàng {MaKH}", soDiem, maKH);
                return (false, "Không thể thực hiện đổi điểm lúc này do lỗi hệ thống. Vui lòng thử lại sau.", null);
            }
        }
    }
}
