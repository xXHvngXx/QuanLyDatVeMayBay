using Microsoft.Data.SqlClient;
using System.Security.Cryptography;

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
        Task<List<VoucherEligibility>> EvaluateVouchersForOrderAsync(
            string? maKH, decimal tongTien, string? maTuyenBay, string? maHang,
            string? maGoiGia = null, string? maHangGhe = null, DateTime? ngayBay = null, decimal tienDichVu = 0m,
            decimal? tienCoBanVe = null);
        Task<(bool Ok, string Message, string? NewVoucherCode)> RedeemPointsForVoucherAsync(string maKH, int soDiem, string? ip);
    }

    public class PromotionLoyaltyService : IPromotionLoyaltyService
    {
        private readonly string _connStr;
        private readonly INotificationService _notification;
        private readonly IAuditService _audit;

        public PromotionLoyaltyService(IConfiguration config, INotificationService notification, IAuditService audit)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _notification = notification;
            _audit = audit;
        }

        private static bool CsvContainsToken(string? csvList, string? candidate)
        {
            if (string.IsNullOrWhiteSpace(csvList)) return true;
            if (string.IsNullOrWhiteSpace(candidate)) return false;
            var tokens = csvList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return tokens.Contains(candidate.Trim(), StringComparer.OrdinalIgnoreCase);
        }

        public async Task<List<VoucherEligibility>> EvaluateVouchersForOrderAsync(
            string? maKH, decimal tongTien, string? maTuyenBay, string? maHang,
            string? maGoiGia = null, string? maHangGhe = null, DateTime? ngayBay = null, decimal tienDichVu = 0m,
            decimal? tienCoBanVe = null)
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
                       NgayBayTu, NgayBayDen, ApDungChoGoiGia, ApDungChoHangGhe,
                       (SELECT COUNT(*) FROM dbo.LichSuDungKhuyenMai ls WHERE ls.MaKM = km.MaKM AND ls.MaKH = @KH AND ls.TrangThai IN (N'Đang giữ', N'Đã dùng')) AS DaDungKH,
                       ISNULL(ApDungTheoNgay, N'Ngày đặt') AS ApDungTheoNgay, NgayBatDau, NgayKetThuc
                FROM dbo.KhuyenMai km
                WHERE TrangThai = 1
                  AND (ISNULL(ApDungTheoNgay, N'Ngày đặt') = N'Ngày bay' OR CAST(GETDATE() AS date) BETWEEN NgayBatDau AND NgayKetThuc)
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
                DateTime? ngayBayTu = r.IsDBNull(12) ? null : r.GetDateTime(12);
                DateTime? ngayBayDen = r.IsDBNull(13) ? null : r.GetDateTime(13);
                string? apGoiGia = r.IsDBNull(14) ? null : r.GetString(14);
                string? apHangGhe = r.IsDBNull(15) ? null : r.GetString(15);
                int daDung = r.GetInt32(16);
                string apTheoNgay = r.GetString(17);
                DateTime ngayBdKm = r.GetDateTime(18);
                DateTime ngayKtKm = r.GetDateTime(19);

                string? reason = null;
                if (sl <= 0) reason = "Mã đã hết lượt sử dụng.";
                else if (!string.IsNullOrWhiteSpace(maKH) && daDung >= limitKh) reason = $"Bạn đã sử dụng mã này {daDung}/{limitKh} lần.";
                else if (tongTien < minOrder) reason = $"Đơn tối thiểu {minOrder:N0}đ (thiếu {(minOrder - tongTien):N0}đ).";
                else if (doiTuong == "Hạng Vàng trở lên" && hangTV is not ("Vàng" or "Bạch kim")) reason = "Chỉ dành cho hội viên hạng Vàng hoặc Bạch kim.";
                else if (doiTuong == "Doanh nghiệp" && loaiKH != "Doanh nghiệp") reason = "Chỉ áp dụng cho tài khoản Doanh nghiệp.";
                else if (!CsvContainsToken(apTuyen, maTuyenBay))
                    reason = $"Chỉ áp dụng cho tuyến {apTuyen}.";
                else if (!CsvContainsToken(apHang, maHang))
                    reason = $"Chỉ áp dụng cho hãng bay {apHang}.";
                else if (!CsvContainsToken(apGoiGia, maGoiGia))
                    reason = $"Chỉ áp dụng cho gói giá {apGoiGia}.";
                else if (!CsvContainsToken(apHangGhe, maHangGhe))
                    reason = $"Chỉ áp dụng cho hạng ghế {apHangGhe}.";
                else if (ngayBay.HasValue && ((ngayBayTu.HasValue && ngayBay.Value.Date < ngayBayTu.Value.Date) || (ngayBayDen.HasValue && ngayBay.Value.Date > ngayBayDen.Value.Date)))
                    reason = $"Chỉ áp dụng cho ngày bay từ {ngayBayTu:dd/MM/yyyy} đến {ngayBayDen:dd/MM/yyyy}.";
                else if (apTheoNgay == "Ngày bay" && (!ngayBay.HasValue || ngayBay.Value.Date < ngayBdKm.Date || ngayBay.Value.Date > ngayKtKm.Date))
                    reason = $"Mã chỉ áp dụng cho chuyến có ngày bay từ {ngayBdKm:dd/MM/yyyy} đến {ngayKtKm:dd/MM/yyyy}.";
                else if (loai == "MIEN_PHI_DICH_VU" && tienDichVu <= 0m)
                    reason = "Mã miễn phí dịch vụ chỉ áp dụng khi đơn hàng có chọn hành lý/suất ăn/dịch vụ.";

                decimal eligibleBase = tienCoBanVe.HasValue
                    ? Math.Min(tongTien, Math.Max(0m, tienCoBanVe.Value))
                    : tongTien;
                decimal discount;
                if (loai == "MIEN_PHI_DICH_VU")
                {
                    discount = gt > 0
                        ? gt
                        : Math.Round(tienDichVu * (pt / 100m) / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
                    if (maxG > 0 && discount > maxG) discount = maxG;
                    if (discount > tienDichVu) discount = tienDichVu;
                }
                else
                {
                    discount = (loai == "SO_TIEN_CO_DINH" || (loai == "FLASH_SALE" && gt > 0 && pt == 0m))
                        ? gt
                        : Math.Round(eligibleBase * (pt / 100m) / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;
                    if (maxG > 0 && discount > maxG) discount = maxG;
                    if (discount > eligibleBase) discount = eligibleBase;
                }

                results.Add(new VoucherEligibility(code, ten, loai, pt, gt, maxG, minOrder, reason == null, reason ?? "Đủ điều kiện áp dụng", reason == null ? discount : 0m));
            }
            return results;
        }

        private static string GenerateCryptoVoucherCode()
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            Span<char> chars = stackalloc char[7];
            for (int i = 0; i < chars.Length; i++)
                chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            return "SKY" + new string(chars);
        }

        public async Task<(bool Ok, string Message, string? NewVoucherCode)> RedeemPointsForVoucherAsync(string maKH, int soDiem, string? ip)
        {
            if (soDiem < 500 || soDiem % 500 != 0)
                return (false, "Số điểm đổi phải là bội số của 500 điểm (500 điểm = voucher giảm 50.000đ).", null);

            decimal voucherValue = (soDiem / 500m) * 50000m;
            string code = GenerateCryptoVoucherCode();

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var tx = conn.BeginTransaction();
            try
            {
                int curPoints = 0;
                using (var q = new SqlCommand("SELECT TongDiem FROM dbo.KhachHang WITH (UPDLOCK) WHERE MaKH = @KH;", conn, tx))
                {
                    q.Parameters.AddWithValue("@KH", maKH);
                    object? rawPts = await q.ExecuteScalarAsync();
                    if (rawPts == null || rawPts == DBNull.Value)
                    {
                        tx.Rollback();
                        return (false, "Không tìm thấy hồ sơ khách hàng.", null);
                    }
                    curPoints = Convert.ToInt32(rawPts);
                }

                if (curPoints < soDiem)
                {
                    tx.Rollback();
                    return (false, $"Bạn hiện chỉ có {curPoints:N0} điểm SkyMiles, không đủ để đổi {soDiem:N0} điểm.", null);
                }

                using (var insKM = new SqlCommand(@"
                    INSERT INTO dbo.KhuyenMai (MaKM, TenKM, LoaiKM, PhanTramGiam, GiaTriGiam, GiamToiDa, DonHangToiThieu, NgayBatDau, NgayKetThuc, SoLuong, GioiHanMoiKhach, DoiTuong, MaKHApDung, MoTa, TrangThai)
                    VALUES (@Code, @Ten, 'SO_TIEN_CO_DINH', 0, @Val, @Val, 500000, CAST(GETDATE() AS date), DATEADD(MONTH, 3, CAST(GETDATE() AS date)), 1, 1, N'Cá nhân', @MaKH, @MoTa, 1);", conn, tx))
                {
                    insKM.Parameters.AddWithValue("@Code", code);
                    insKM.Parameters.AddWithValue("@Ten", $"Voucher đổi điểm SkyMiles {voucherValue:N0}đ");
                    insKM.Parameters.AddWithValue("@Val", voucherValue);
                    insKM.Parameters.AddWithValue("@MaKH", maKH);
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

                await _audit.LogInTransactionAsync(conn, tx, "KH", maKH, maKH, "REDEEM_SKYMILES", "KhuyenMai", code,
                    new { TongDiem = curPoints }, new { TongDiem = curPoints - soDiem, soDiem, voucherValue, MaKHApDung = maKH }, ip);

                tx.Commit();
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { }
                return (false, "Lỗi đổi điểm: " + ex.Message, null);
            }

            try
            {
                await _notification.GuiAsync("KH", maKH, "DOI_DIEM_VOUCHER",
                    $"Đổi điểm thành công: Mã {code} (-{voucherValue:N0}đ)",
                    $"Bạn đã đổi {soDiem:N0} điểm SkyMiles lấy mã giảm giá {code} trị giá {voucherValue:N0}đ (hạn 3 tháng).",
                    "/UuDai", code, "Thông tin", guiEmail: true);
            }
            catch { }

            return (true, $"Đổi thành công! Mã voucher của bạn là {code} (giảm {voucherValue:N0}đ).", code);
        }
    }
}
