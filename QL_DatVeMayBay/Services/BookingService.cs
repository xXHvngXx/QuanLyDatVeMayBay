using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;
using QL_DatVeMayBay.Security;
using System.Collections.Concurrent;
using System.Data;
using System.Security.Claims;

namespace QL_DatVeMayBay.Services
{
    public record ItineraryLoadResult(
        List<Dictionary<string, object>> Legs,
        bool IsIntl,
        decimal TaxPerAdult,
        decimal TaxPerChild,
        DateTime MinFlightDate,
        DateTime MaxFlightDate);

    public record TicketServiceSelection(int PassengerIndex, string FlightCode, string ServiceCode);

    public record UnifiedHoldResult(bool Success, string? MaDatCho, string? MaGiaoDich, string? ErrorMessage);

    public interface IBookingService
    {
        Task<bool> IsCustomerOwnerAsync(ClaimsPrincipal user, string maDatCho, string? ipAddress = null);
        Task<bool> CanAccessBookingAsync(ClaimsPrincipal user, string maDatCho, string? ipAddress = null);
        Task<bool> CanAccessTicketAsync(ClaimsPrincipal user, string maVe, string? ipAddress = null);
        Task<bool> CanAccessRequestAsync(ClaimsPrincipal user, int maYeuCau, string? ipAddress = null);
        bool IsLookupRateLimited(string ip);
        void RecordLookupFailure(string ip);
        void ResetLookupFailure(string ip);
        Task<Dictionary<string, object>> GetFlightDetailAsync(string maCB);
        Task<ItineraryLoadResult> LoadItineraryLegsAsync(string maDi, string hangDi, string? maDi2, string? maVe, string hangVe, string? maVe2);
        Task<List<Dictionary<string, object>>> GetAddonServicesAsync();
        Task<string?> CheckDuplicatePassengerDocAsync(IEnumerable<string> legCodes, List<PassengerInputModel> passengers);
        Task<UnifiedHoldResult> ExecuteUnifiedHoldAsync(
            string maKH,
            string maChuyenBayDi,
            string? maChuyenBayDi2,
            string? maChuyenBayVe,
            string? maChuyenBayVe2,
            List<int> gheDiIds,
            List<int>? gheDi2Ids,
            List<int>? gheVeIds,
            List<int>? gheVe2Ids,
            List<PassengerInputModel> passengers,
            string nguoiLienHe,
            string sdtLienHe,
            string emailLienHe,
            List<string>? selectedServiceIds,
            string? maKM,
            string? maGoiGia = null,
            string? hangDi = null,
            string? hangVe = null,
            decimal? confirmedTotal = null,
            IReadOnlySet<int>? selectedSeatsDi = null,
            IReadOnlySet<int>? selectedSeatsDi2 = null,
            IReadOnlySet<int>? selectedSeatsVe = null,
            IReadOnlySet<int>? selectedSeatsVe2 = null, IReadOnlyCollection<TicketServiceSelection>? ticketServices = null);
        Task<Dictionary<string, object>?> GetBookingHeaderDictAsync(string maDatCho);
        Task<decimal> InsertAddonServicesAsync(SqlConnection conn, string maDatCho, List<string> serviceIds, string trangThai, string? maGD, SqlTransaction? transaction = null);
    }

    public class BookingService : IBookingService
    {
        private readonly string _connStr;
        private readonly IPricingService _pricing;
        private readonly ISeatService _seatService;
        private readonly IPaymentGateway _paymentGateway;
        private readonly IAuditService _audit;
        private readonly INotificationService _notification;

        // Giới hạn tra cứu công khai: tối đa 5 lần sai / 15 phút / IP
        private static readonly ConcurrentDictionary<string, List<DateTime>> LookupFailures = new();

        public BookingService(
            IConfiguration config,
            IPricingService pricing,
            ISeatService seatService,
            IPaymentGateway paymentGateway,
            IAuditService audit,
            INotificationService notification)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _pricing = pricing;
            _seatService = seatService;
            _paymentGateway = paymentGateway;
            _audit = audit;
            _notification = notification;
        }

        public bool IsLookupRateLimited(string ip)
        {
            string key = string.IsNullOrWhiteSpace(ip) ? "unknown" : ip;
            if (!LookupFailures.TryGetValue(key, out var list)) return false;
            lock (list)
            {
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-15);
                list.RemoveAll(t => t < cutoff);
                return list.Count >= 5;
            }
        }

        public void RecordLookupFailure(string ip)
        {
            string key = string.IsNullOrWhiteSpace(ip) ? "unknown" : ip;
            var list = LookupFailures.GetOrAdd(key, _ => new List<DateTime>());
            lock (list)
            {
                DateTime cutoff = DateTime.UtcNow.AddMinutes(-15);
                list.RemoveAll(t => t < cutoff);
                list.Add(DateTime.UtcNow);
            }
        }

        public void ResetLookupFailure(string ip)
        {
            string key = string.IsNullOrWhiteSpace(ip) ? "unknown" : ip;
            LookupFailures.TryRemove(key, out _);
        }

        public async Task<bool> IsCustomerOwnerAsync(ClaimsPrincipal user, string maDatCho, string? ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho) || !user.IsCustomer()) return false;

            string? maKH = user.GetUserId();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT MaKH FROM dbo.PhieuDatCho WHERE MaDatCho = @PNR;", conn);
            cmd.Parameters.AddWithValue("@PNR", maDatCho.Trim().ToUpperInvariant());
            string? owner = (await cmd.ExecuteScalarAsync())?.ToString();
            bool ok = !string.IsNullOrEmpty(owner) && string.Equals(owner, maKH, StringComparison.OrdinalIgnoreCase);

            if (!ok)
            {
                await _audit.LogAsync("KH", maKH, user.GetDisplayName(), "IDOR_BLOCKED", "PhieuDatCho", maDatCho,
                    null, new { AttemptedPNR = maDatCho, Owner = owner, OwnerOnlyCheck = true }, ipAddress);
            }
            return ok;
        }

        public async Task<bool> CanAccessBookingAsync(ClaimsPrincipal user, string maDatCho, string? ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(maDatCho)) return false;
            if (user.IsStaff())
            {
                if (user.HasStaffRole(1, 2, 3, 4, 6)) return true;
                await _audit.LogAsync("NV", user.GetUserId(), user.GetDisplayName(), "IDOR_BLOCKED", "PhieuDatCho", maDatCho,
                    null, new { AttemptedPNR = maDatCho, RoleId = user.GetRoleId() }, ipAddress);
                return false;
            }
            return await IsCustomerOwnerAsync(user, maDatCho, ipAddress);
        }

        public async Task<bool> CanAccessTicketAsync(ClaimsPrincipal user, string maVe, string? ipAddress = null)
        {
            if (string.IsNullOrWhiteSpace(maVe)) return false;
            if (user.IsStaff())
            {
                if (user.HasStaffRole(1, 2, 3, 4, 6)) return true;
                await _audit.LogAsync("NV", user.GetUserId(), user.GetDisplayName(), "IDOR_BLOCKED", "VeMayBay", maVe,
                    null, new { AttemptedMaVe = maVe, RoleId = user.GetRoleId() }, ipAddress);
                return false;
            }
            if (!user.IsCustomer()) return false;

            string? maKH = user.GetUserId();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT pdc.MaKH
                FROM dbo.VeMayBay v
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE v.MaVe = @MaVe;", conn);
            cmd.Parameters.AddWithValue("@MaVe", maVe.Trim());
            string? owner = (await cmd.ExecuteScalarAsync())?.ToString();
            bool ok = !string.IsNullOrEmpty(owner) && string.Equals(owner, maKH, StringComparison.OrdinalIgnoreCase);

            if (!ok)
            {
                await _audit.LogAsync("KH", maKH, user.GetDisplayName(), "IDOR_BLOCKED", "VeMayBay", maVe,
                    null, new { AttemptedMaVe = maVe, Owner = owner }, ipAddress);
            }
            return ok;
        }

        public async Task<bool> CanAccessRequestAsync(ClaimsPrincipal user, int maYeuCau, string? ipAddress = null)
        {
            if (user.IsStaff())
            {
                if (user.HasStaffRole(1, 2, 4)) return true;
                await _audit.LogAsync("NV", user.GetUserId(), user.GetDisplayName(), "IDOR_BLOCKED", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                    null, new { AttemptedMaYeuCau = maYeuCau, RoleId = user.GetRoleId() }, ipAddress);
                return false;
            }
            if (!user.IsCustomer()) return false;

            string? maKH = user.GetUserId();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand(@"
                SELECT pdc.MaKH
                FROM dbo.YeuCauHuyDoiVe yc
                JOIN dbo.VeMayBay v ON yc.MaVe = v.MaVe
                JOIN dbo.PhieuDatCho pdc ON v.MaDatCho = pdc.MaDatCho
                WHERE yc.MaYeuCau = @Id;", conn);
            cmd.Parameters.AddWithValue("@Id", maYeuCau);
            string? owner = (await cmd.ExecuteScalarAsync())?.ToString();
            bool ok = !string.IsNullOrEmpty(owner) && string.Equals(owner, maKH, StringComparison.OrdinalIgnoreCase);

            if (!ok)
            {
                await _audit.LogAsync("KH", maKH, user.GetDisplayName(), "IDOR_BLOCKED", "YeuCauHuyDoiVe", maYeuCau.ToString(),
                    null, new { AttemptedMaYeuCau = maYeuCau, Owner = owner }, ipAddress);
            }
            return ok;
        }

        public async Task<Dictionary<string, object>> GetFlightDetailAsync(string maCB)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT * FROM dbo.vw_DanhSachChuyenBayChiTiet WHERE MaChuyenBay = @Ma;", conn);
            cmd.Parameters.AddWithValue("@Ma", maCB.Trim().ToUpperInvariant());
            var row = new Dictionary<string, object>();
            using var rd = await cmd.ExecuteReaderAsync();
            if (await rd.ReadAsync())
                for (int i = 0; i < rd.FieldCount; i++) row[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
            return row;
        }

        public async Task<ItineraryLoadResult> LoadItineraryLegsAsync(string maDi, string hangDi, string? maDi2, string? maVe, string hangVe, string? maVe2)
        {
            var defs = new List<(string Huong, int ThuTu, string MaCB, string Hang, string Label)>
            {
                ("DI", 1, maDi.Trim().ToUpperInvariant(), hangDi, "Chuyến đi • Chặng 1")
            };
            if (!string.IsNullOrWhiteSpace(maDi2))
                defs.Add(("DI", 2, maDi2.Trim().ToUpperInvariant(), hangDi, "Chuyến đi • Nối chuyến 2"));
            if (!string.IsNullOrWhiteSpace(maVe))
                defs.Add(("VE", 1, maVe.Trim().ToUpperInvariant(), hangVe, "Chuyến về • Chặng 1"));
            if (!string.IsNullOrWhiteSpace(maVe2))
                defs.Add(("VE", 2, maVe2.Trim().ToUpperInvariant(), hangVe, "Chuyến về • Nối chuyến 2"));

            var legs = new List<Dictionary<string, object>>();
            bool isIntl = false;
            decimal taxAdult = 0m, taxChild = 0m;
            DateTime minD = DateTime.MaxValue, maxD = DateTime.MinValue;

            foreach (var df in defs)
            {
                var detail = await GetFlightDetailAsync(df.MaCB);
                if (detail.Count == 0)
                    return new ItineraryLoadResult(new List<Dictionary<string, object>>(), false, 0m, 0m, DateTime.MinValue, DateTime.MinValue);

                bool legIntl = detail.ContainsKey("LaTuyenQuocTe") && Convert.ToBoolean(detail["LaTuyenQuocTe"]);
                if (legIntl) isIntl = true;
                taxAdult += await _pricing.GetTaxFeeAsync(legIntl, "Người lớn");
                taxChild += await _pricing.GetTaxFeeAsync(legIntl, "Trẻ em");

                DateTime dep = Convert.ToDateTime(detail["NgayGioBay"]);
                if (dep < minD) minD = dep;
                if (dep > maxD) maxD = dep;

                string hang = string.IsNullOrWhiteSpace(df.Hang) ? "ECO" : df.Hang.Trim().ToUpperInvariant();
                if (hang is not ("ECO" or "BUS" or "FIR"))
                    hang = "ECO";
                decimal giaHang = await _pricing.GetClassFareAsync(Convert.ToDecimal(detail["GiaVeCoBan"]), hang);

                detail["HuongBay"] = df.Huong;
                detail["ThuTuChang"] = df.ThuTu;
                detail["SelectedHangGhe"] = hang;
                detail["GiaTheoHang"] = giaHang;
                detail["LegLabel"] = df.Label;
                legs.Add(detail);
            }
            return new ItineraryLoadResult(legs, isIntl, taxAdult, taxChild, minD, maxD);
        }

        public async Task<List<Dictionary<string, object>>> GetAddonServicesAsync()
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT * FROM dbo.DichVuBoSung WHERE TrangThai = 1 ORDER BY LoaiDV, DonGia;", conn);
            var list = new List<Dictionary<string, object>>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                var r = new Dictionary<string, object>();
                for (int i = 0; i < rd.FieldCount; i++) r[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
                list.Add(r);
            }
            return list;
        }

        public async Task<string?> CheckDuplicatePassengerDocAsync(IEnumerable<string> legCodes, List<PassengerInputModel> passengers)
        {
            var legs = legCodes.Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            foreach (var p in passengers.Where(x => x.LoaiHanhKhach != "Em bé" && !string.IsNullOrWhiteSpace(x.SoGiayTo)))
            {
                string doc = p.SoGiayTo.Trim().ToUpperInvariant();
                foreach (var cbCode in legs)
                {
                    using var cmdDup = new SqlCommand(@"
                        SELECT TOP 1 MaDatCho, TrangThai
                        FROM dbo.VeMayBay
                        WHERE MaChuyenBay = @CB AND UPPER(SoGiayTo) = @Doc
                          AND TrangThai IN (N'Đã đặt chỗ', N'Đã xuất vé', N'Đã Check-in');", conn);
                    cmdDup.Parameters.AddWithValue("@CB", cbCode);
                    cmdDup.Parameters.AddWithValue("@Doc", doc);
                    using var rdDup = await cmdDup.ExecuteReaderAsync();
                    if (await rdDup.ReadAsync())
                    {
                        string existingPnr = rdDup.GetString(0);
                        string existingSt = rdDup.GetString(1);
                        return $"Hành khách {p.TenHanhKhach.Trim()} ({p.LoaiGiayTo}: {doc}) đã có vé '{existingSt}' (Mã PNR: {existingPnr}) trên chuyến {cbCode}. Vui lòng nhập số giấy tờ khác hoặc kiểm tra hồ sơ PNR {existingPnr}!";
                    }
                }
            }
            return null;
        }

        public async Task<UnifiedHoldResult> ExecuteUnifiedHoldAsync(
            string maKH,
            string maChuyenBayDi,
            string? maChuyenBayDi2,
            string? maChuyenBayVe,
            string? maChuyenBayVe2,
            List<int> gheDiIds,
            List<int>? gheDi2Ids,
            List<int>? gheVeIds,
            List<int>? gheVe2Ids,
            List<PassengerInputModel> passengers,
            string nguoiLienHe,
            string sdtLienHe,
            string emailLienHe,
            List<string>? selectedServiceIds,
            string? maKM,
            string? maGoiGia = null,
            string? hangDi = null,
            string? hangVe = null,
            decimal? confirmedTotal = null,
            IReadOnlySet<int>? selectedSeatsDi = null,
            IReadOnlySet<int>? selectedSeatsDi2 = null,
            IReadOnlySet<int>? selectedSeatsVe = null,
            IReadOnlySet<int>? selectedSeatsVe2 = null, IReadOnlyCollection<TicketServiceSelection>? ticketServices = null)
        {
            var legInputs = new List<(string HuongBay, int ThuTu, string MaCB, List<int> SeatIds, string? Fare, IReadOnlySet<int>? SelectedSeats)>
            {
                ("DI", 1, maChuyenBayDi.Trim().ToUpperInvariant(), gheDiIds, hangDi, selectedSeatsDi)
            };
            if (!string.IsNullOrWhiteSpace(maChuyenBayDi2))
                legInputs.Add(("DI", 2, maChuyenBayDi2.Trim().ToUpperInvariant(), gheDi2Ids!, hangDi, selectedSeatsDi2));
            if (!string.IsNullOrWhiteSpace(maChuyenBayVe))
                legInputs.Add(("VE", 1, maChuyenBayVe.Trim().ToUpperInvariant(), gheVeIds!, hangVe, selectedSeatsVe));
            if (!string.IsNullOrWhiteSpace(maChuyenBayVe2))
                legInputs.Add(("VE", 2, maChuyenBayVe2.Trim().ToUpperInvariant(), gheVe2Ids!, hangVe, selectedSeatsVe2));

            var legDetails = new Dictionary<string, Dictionary<string, object>>();
            DateTime minFlightDate = DateTime.MaxValue;
            DateTime maxFlightDate = DateTime.MinValue;
            bool isIntl = false;

            foreach (var leg in legInputs)
            {
                var d = await GetFlightDetailAsync(leg.MaCB);
                if (d.Count == 0)
                    return new UnifiedHoldResult(false, null, null, $"Chuyến bay {leg.MaCB} không tồn tại.");
                DateTime depart = Convert.ToDateTime(d["NgayGioBay"]);
                if (depart < minFlightDate) minFlightDate = depart;
                if (depart > maxFlightDate) maxFlightDate = depart;
                if (d.ContainsKey("LaTuyenQuocTe") && Convert.ToBoolean(d["LaTuyenQuocTe"]))
                    isIntl = true;
                legDetails[leg.MaCB] = d;
            }

            string? docErr = PassengerDocumentValidator.ValidatePassengers(passengers, minFlightDate, maxFlightDate, isIntl);
            if (docErr != null)
                return new UnifiedHoldResult(false, null, null, docErr);

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();

            var tvp = BuildUnifiedTicketTable();
            var adultNames = passengers.Where(p => p.LoaiHanhKhach == "Người lớn").Select(p => p.TenHanhKhach.Trim()).ToList();

            foreach (var leg in legInputs)
            {
                var info = legDetails[leg.MaCB];
                decimal giaCoBanChuyen = Convert.ToDecimal(info["GiaVeCoBan"]);
                bool legIntl = info.ContainsKey("LaTuyenQuocTe") && Convert.ToBoolean(info["LaTuyenQuocTe"]);
                decimal adultTax = await _pricing.GetTaxFeeAsync(legIntl, "Người lớn");
                decimal childTax = await _pricing.GetTaxFeeAsync(legIntl, "Trẻ em");

                var seatsForLeg = leg.SeatIds;
                int seatCursor = 0;
                int infantCursor = 0;
                foreach (var pax in passengers)
                {
                    int? seatId = null;
                    string maHangGhe = "ECO";
                    decimal giaSauHang = giaCoBanChuyen;
                    decimal giaChonGhe = 0m;

                    if (pax.LoaiHanhKhach != "Em bé")
                    {
                        seatId = seatsForLeg[seatCursor++];
                        const string qSeat = @"
                            SELECT g.MaHangGhe, dbo.fn_TinhGiaVeThucTe(cb.GiaVeCoBan, g.MaHangGhe) AS GiaSauHang, g.GiaChonGhe
                            FROM dbo.GheNgoi g
                            JOIN dbo.ChuyenBay cb ON cb.MaMayBay = g.MaMayBay
                            WHERE g.MaGhe = @Ghe AND cb.MaChuyenBay = @CB AND g.TrangThai = 1;";
                        using var cmdSeat = new SqlCommand(qSeat, conn);
                        cmdSeat.Parameters.AddWithValue("@Ghe", seatId.Value);
                        cmdSeat.Parameters.AddWithValue("@CB", leg.MaCB);
                        using var rdSeat = await cmdSeat.ExecuteReaderAsync();
                        if (!await rdSeat.ReadAsync())
                            return new UnifiedHoldResult(false, null, null, "Ghế đã chọn không hợp lệ cho tàu bay này.");
                        string seatClass = rdSeat.GetString(0);
                        maHangGhe = seatClass;
                        giaSauHang = rdSeat.GetDecimal(1);
                        giaChonGhe = leg.SelectedSeats == null || leg.SelectedSeats.Contains(seatId.Value) ? rdSeat.GetDecimal(2) : 0m;
                        await rdSeat.CloseAsync();

                        if (leg.Fare is "BUS" or "FIR")
                        {
                            if (seatClass is not ("BUS" or "FIR"))
                                return new UnifiedHoldResult(false, null, null, "Ghế đã chọn không thuộc khoang của hạng vé đang đặt.");
                            maHangGhe = leg.Fare;
                            giaSauHang = await _pricing.GetClassFareAsync(giaCoBanChuyen, maHangGhe);
                        }
                    }

                    decimal giaCoBanFinal = pax.LoaiHanhKhach switch
                    {
                        "Em bé" => FlightPricingHelper.InfantFare(giaCoBanChuyen),
                        "Trẻ em" => FlightPricingHelper.ChildFare(giaSauHang, legIntl),
                        _ => giaSauHang
                    };
                    decimal thuePhiFinal = pax.LoaiHanhKhach switch
                    {
                        "Em bé" => 0m,
                        "Trẻ em" => childTax,
                        _ => adultTax
                    };
                    decimal tongVe = giaCoBanFinal + thuePhiFinal + giaChonGhe;

                    string companion = pax.LoaiHanhKhach == "Em bé"
                        ? (!string.IsNullOrWhiteSpace(pax.NguoiLonDiCung) ? pax.NguoiLonDiCung.Trim() : adultNames[infantCursor++ % adultNames.Count])
                        : (pax.NguoiLonDiCung?.Trim() ?? string.Empty);

                    tvp.Rows.Add(
                        leg.HuongBay,
                        leg.ThuTu,
                        leg.MaCB,
                        seatId.HasValue ? seatId.Value : DBNull.Value,
                        maHangGhe,
                        pax.TenHanhKhach.Trim().ToUpperInvariant(),
                        pax.NgaySinh.Date,
                        pax.SoGiayTo.Trim().ToUpperInvariant(),
                        pax.LoaiGiayTo,
                        pax.SoGiayTo.Trim().ToUpperInvariant(),
                        pax.HanHoChieu.HasValue ? pax.HanHoChieu.Value.Date : DBNull.Value,
                        string.IsNullOrWhiteSpace(pax.QuocTich) ? "Việt Nam" : pax.QuocTich.Trim(),
                        pax.LoaiHanhKhach,
                        string.IsNullOrWhiteSpace(companion) ? DBNull.Value : companion,
                        giaCoBanFinal,
                        thuePhiFinal,
                        tongVe);
                }
            }

            string pnr = "PNR" + DateTime.Now.ToString("yyMMdd") + Random.Shared.Next(100000, 1000000);
            if (pnr.Length > 15) pnr = pnr[..15];
            string loaiHanhTrinh = !string.IsNullOrWhiteSpace(maChuyenBayVe) ? "KHU_HOI" : "MOT_CHIEU";

            try
            {
                DateTime hanTT = DateTime.Now.AddMinutes(15);
                decimal tongThanhToanVe = 0m;
                decimal tienGiamDichVu = 0m;
                using var tx = conn.BeginTransaction();

                // Tính trước tổng tiền dịch vụ dự kiến để sp_TinhVoucherSkyVN_V5 đánh giá chính xác ưu đãi MIEN_PHI_DICH_VU
                decimal tienDichVuDuKien = 0m;
                if (selectedServiceIds != null && selectedServiceIds.Count > 0)
                {
                    foreach (var maDV in selectedServiceIds.Distinct())
                    {
                        using var qDv = new SqlCommand("SELECT DonGia FROM dbo.DichVuBoSung WHERE MaDV = @MaDV AND TrangThai = 1;", conn, tx);
                        qDv.Parameters.AddWithValue("@MaDV", maDV);
                        if (await qDv.ExecuteScalarAsync() is decimal dVal) tienDichVuDuKien += dVal;
                    }
                }
                if (ticketServices != null)
                {
                    foreach (var selection in ticketServices.Distinct())
                    {
                        using var qTsv = new SqlCommand("SELECT DonGia FROM dbo.DichVuBoSung WHERE MaDV = @MaDV AND TrangThai = 1 AND LoaiDV <> N'Chọn ghế';", conn, tx);
                        qTsv.Parameters.AddWithValue("@MaDV", selection.ServiceCode);
                        if (await qTsv.ExecuteScalarAsync() is decimal tVal) tienDichVuDuKien += tVal;
                    }
                }

                using (var cmd = new SqlCommand("sp_DatVeMayBay_Batch", conn, tx))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@MaDatCho", pnr);
                    cmd.Parameters.AddWithValue("@MaKH", maKH);
                    cmd.Parameters.AddWithValue("@LoaiHanhTrinh", loaiHanhTrinh);
                    cmd.Parameters.AddWithValue("@MaKM", string.IsNullOrWhiteSpace(maKM) ? DBNull.Value : maKM.Trim().ToUpperInvariant());
                    cmd.Parameters.AddWithValue("@NguoiLienHe", string.IsNullOrWhiteSpace(nguoiLienHe) ? passengers[0].TenHanhKhach.Trim() : nguoiLienHe.Trim());
                    cmd.Parameters.AddWithValue("@SDTLienHe", string.IsNullOrWhiteSpace(sdtLienHe) ? "0900000000" : sdtLienHe.Trim());
                    cmd.Parameters.AddWithValue("@EmailLienHe", string.IsNullOrWhiteSpace(emailLienHe) ? "guest@skyvn.vn" : emailLienHe.Trim());
                    cmd.Parameters.AddWithValue("@GhiChu", $"Đặt vé {loaiHanhTrinh} ({legInputs.Count} chặng, {passengers.Count} khách)" + (string.IsNullOrWhiteSpace(maGoiGia) ? "" : $" | Gói {maGoiGia}"));
                    var pTvp = cmd.Parameters.AddWithValue("@DSVe", tvp);
                    pTvp.SqlDbType = SqlDbType.Structured;
                    pTvp.TypeName = "ChiTietDatVe_Type";
                    cmd.Parameters.AddWithValue("@MaGoiGia", string.IsNullOrWhiteSpace(maGoiGia) ? DBNull.Value : maGoiGia.Trim().ToUpperInvariant());
                    cmd.Parameters.AddWithValue("@TienDichVuDuKien", tienDichVuDuKien);

                    using var rd = await cmd.ExecuteReaderAsync();
                    if (await rd.ReadAsync())
                    {
                        tongThanhToanVe = rd.GetDecimal(1);
                        hanTT = rd.GetDateTime(2);
                        if (rd.FieldCount > 5 && !rd.IsDBNull(5))
                            tienGiamDichVu = rd.GetDecimal(5);
                    }
                }

                decimal tienDichVu = 0m;
                if (selectedServiceIds != null && selectedServiceIds.Count > 0)
                    tienDichVu = await InsertAddonServicesAsync(conn, pnr, selectedServiceIds, "Chờ thanh toán", null, tx);
                if (ticketServices != null)
                {
                    var flightCodes = legInputs.Select(leg => leg.MaCB).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach (var selection in ticketServices.Distinct())
                    {
                        if (selection.PassengerIndex < 0 || selection.PassengerIndex >= passengers.Count ||
                            !flightCodes.Contains(selection.FlightCode))
                        {
                            tx.Rollback();
                            return new UnifiedHoldResult(false, null, null, "Dịch vụ không khớp hành khách hoặc chặng bay.");
                        }
                        using var addon = new SqlCommand("""
                            INSERT dbo.ChiTietDichVuDatVe (MaDatCho, MaVe, MaDV, SoLuong, DonGia, ThanhTien)
                            OUTPUT INSERTED.ThanhTien
                            SELECT TOP (1) v.MaDatCho, v.MaVe, d.MaDV, 1, d.DonGia, d.DonGia
                            FROM dbo.VeMayBay v JOIN dbo.ChuyenBay cb ON cb.MaChuyenBay = v.MaChuyenBay
                            JOIN dbo.DichVuBoSung d WITH (HOLDLOCK) ON d.MaDV = @DV
                            WHERE v.MaDatCho = @PNR AND v.MaChuyenBay = @CB AND v.SoGiayTo = @Document
                              AND v.LoaiHanhKhach = @PassengerType AND d.TrangThai = 1
                              AND d.LoaiDV <> N'Chọn ghế'
                              AND cb.NgayGioBay >= DATEADD(HOUR,d.GioiHanGioTruocBay,GETDATE());
                            """, conn, tx);
                        addon.Parameters.AddWithValue("@PNR", pnr);
                        addon.Parameters.AddWithValue("@CB", selection.FlightCode);
                        addon.Parameters.AddWithValue("@Document", passengers[selection.PassengerIndex].SoGiayTo.Trim().ToUpperInvariant());
                        addon.Parameters.AddWithValue("@PassengerType", passengers[selection.PassengerIndex].LoaiHanhKhach);
                        addon.Parameters.AddWithValue("@DV", selection.ServiceCode);
                        if (await addon.ExecuteScalarAsync() is not decimal amount)
                        {
                            tx.Rollback();
                            return new UnifiedHoldResult(false, null, null, "Dịch vụ đã chọn không còn khả dụng trên chặng bay.");
                        }
                        tienDichVu += amount;
                    }
                }

                decimal finalTotal = tongThanhToanVe + Math.Max(0m, tienDichVu - tienGiamDichVu);
                if (confirmedTotal.HasValue && confirmedTotal.Value != finalTotal)
                {
                    tx.Rollback();
                    return new UnifiedHoldResult(false, null, null, "Giá vé hoặc dịch vụ đã thay đổi. Vui lòng kiểm tra lại số tiền trước khi xác nhận.");
                }

                var txn = await _paymentGateway.CreateOrGetTransactionAsync(conn, pnr, "VE_MAY_BAY", "VietQR", finalTotal, hanTT, transaction: tx);

                if (tienDichVu > 0)
                {
                    using var cmdLink = new SqlCommand("UPDATE ChiTietDichVuDatVe SET MaGiaoDich = @GD WHERE MaDatCho = @Ma AND TrangThaiThanhToan = N'Chờ thanh toán';", conn, tx);
                    cmdLink.Parameters.AddWithValue("@GD", txn.MaGiaoDich);
                    cmdLink.Parameters.AddWithValue("@Ma", pnr);
                    await cmdLink.ExecuteNonQueryAsync();
                }

                await _audit.LogInTransactionAsync(conn, tx, "KH", maKH, nguoiLienHe,
                    "HOLD_PNR_CREATED", "PhieuDatCho", pnr,
                    null,
                    new
                    {
                        MaDatCho = pnr,
                        MaGiaoDich = txn.MaGiaoDich,
                        LoaiHanhTrinh = loaiHanhTrinh,
                        MaGoiGia = maGoiGia,
                        MaKM = maKM,
                        SoVe = tvp.Rows.Count,
                        TongThanhToan = finalTotal
                    });

                tx.Commit();

                foreach (var leg in legInputs)
                {
                    await _seatService.BroadcastSeatChangeAsync(leg.MaCB, leg.SeatIds, true, "held",
                        $"Ghế trên chuyến {leg.MaCB} vừa được giữ chỗ 15 phút bởi giao dịch {pnr}.");
                }

                await _notification.GuiAsync("KH", maKH, "GIU_CHO_15P",
                    $"Giữ chỗ thành công PNR {pnr}",
                    $"Đơn đặt chỗ {pnr} đang được giữ chỗ đến {hanTT:HH:mm dd/MM/yyyy}. Tổng thanh toán: {finalTotal:N0}đ.",
                    $"/Booking/Payment?maDatCho={pnr}&maGD={txn.MaGiaoDich}",
                    pnr,
                    "Thông tin",
                    guiEmail: true,
                    emailOverride: emailLienHe);

                return new UnifiedHoldResult(true, pnr, txn.MaGiaoDich, null);
            }
            catch (SqlException ex)
            {
                string msg = ex.Number switch
                {
                    1205 => "Hệ thống ghi nhận giao dịch đồng thời trên cùng ghế (Deadlock). Vui lòng thử lại ngay!",
                    2601 or 2627 => "Ghế hoặc số giấy tờ hành khách vừa bị người khác đặt trước trong tích tắc!",
                    _ => ex.Message
                };
                return new UnifiedHoldResult(false, null, null, msg);
            }
        }

        public async Task<Dictionary<string, object>?> GetBookingHeaderDictAsync(string maDatCho)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT v.*, p.MaKM FROM dbo.vw_LichSuDatVeKhachHang v                     JOIN dbo.PhieuDatCho p ON p.MaDatCho=v.MaDatCho WHERE v.MaDatCho=@Ma;", conn);
            cmd.Parameters.AddWithValue("@Ma", maDatCho.Trim().ToUpperInvariant());
            using var rd = await cmd.ExecuteReaderAsync();
            if (!await rd.ReadAsync()) return null;
            var r = new Dictionary<string, object>();
            for (int i = 0; i < rd.FieldCount; i++) r[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
            return r;
        }

        public async Task<decimal> InsertAddonServicesAsync(SqlConnection conn, string maDatCho, List<string> serviceIds, string trangThai, string? maGD, SqlTransaction? transaction = null)
        {
            decimal total = 0m;
            foreach (var maDV in serviceIds.Distinct())
            {
                const string sql = @"
                    INSERT INTO ChiTietDichVuDatVe (MaDatCho, MaDV, SoLuong, DonGia, ThanhTien, TrangThaiThanhToan, MaGiaoDich, NgayThanhToan)
                    OUTPUT INSERTED.ThanhTien
                    SELECT @MaDatCho, MaDV, 1, DonGia, DonGia, @TT, @GD, CASE WHEN @TT = N'Đã thanh toán' THEN GETDATE() ELSE NULL END
                    FROM DichVuBoSung WHERE MaDV = @MaDV AND TrangThai = 1;";
                using var cmd = new SqlCommand(sql, conn, transaction);
                cmd.Parameters.AddWithValue("@MaDatCho", maDatCho);
                cmd.Parameters.AddWithValue("@MaDV", maDV);
                cmd.Parameters.AddWithValue("@TT", trangThai);
                cmd.Parameters.AddWithValue("@GD", (object?)maGD ?? DBNull.Value);
                object? res = await cmd.ExecuteScalarAsync();
                if (res != null && res != DBNull.Value)
                    total += Convert.ToDecimal(res);
            }
            return total;
        }

        private static DataTable BuildUnifiedTicketTable()
        {
            var dt = new DataTable();
            dt.Columns.Add("HuongBay", typeof(string));
            dt.Columns.Add("ThuTuChang", typeof(int));
            dt.Columns.Add("MaChuyenBay", typeof(string));
            dt.Columns.Add("MaGhe", typeof(int));
            dt.Columns.Add("MaHangGhe", typeof(string));
            dt.Columns.Add("TenHanhKhach", typeof(string));
            dt.Columns.Add("NgaySinh", typeof(DateTime));
            dt.Columns.Add("CCCD_HanhKhach", typeof(string));
            dt.Columns.Add("LoaiGiayTo", typeof(string));
            dt.Columns.Add("SoGiayTo", typeof(string));
            dt.Columns.Add("HanHoChieu", typeof(DateTime));
            dt.Columns.Add("QuocTich", typeof(string));
            dt.Columns.Add("LoaiHanhKhach", typeof(string));
            dt.Columns.Add("NguoiLonDiCung", typeof(string));
            dt.Columns.Add("GiaCoBan", typeof(decimal));
            dt.Columns.Add("ThuePhi", typeof(decimal));
            dt.Columns.Add("GiaVe", typeof(decimal));
            return dt;
        }
    }
}
