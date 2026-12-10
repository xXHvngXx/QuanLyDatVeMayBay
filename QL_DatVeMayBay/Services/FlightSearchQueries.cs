using System.Data;
using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    internal static class FlightSearchQueries
    {
        private static readonly SemaphoreSlim FeaturedCacheLock = new(1, 1);
        private static List<Dictionary<string, object>>? _featuredCache;
        private static DateTime _featuredCacheExpiresAtUtc = DateTime.MinValue;
        private static readonly TimeSpan FeaturedCacheDuration = TimeSpan.FromSeconds(45);

        public static async Task<List<string>> FindNearbyDaysAsync(SqlConnection conn, string di, string den, DateTime date,
            DateTime earliest, string mode, string? airline, string? time, string sort, int seats, string? fare)
        {
            var days = new List<string>();
            foreach (int offset in new[] { -1, 1, -2, 2, -3, 3 })
            {
                var near = date.AddDays(offset);
                if (near < earliest || near < DateTime.Today) continue;
                var direct = await QueryDirectFlightsAsync(conn, di, den, near, mode, airline, time, sort, seats, fare);
                if (direct.Count != 0 || (mode != "THANG" &&
                    (await QueryTransitFlightsAsync(conn, di, den, near, seats, airline, time, sort, fare)).Count != 0))
                    days.Add(near.ToString("yyyy-MM-dd"));
            }
            return days;
        }

        public static async Task<List<Dictionary<string, object>>> QueryFeaturedFlightsAsync(SqlConnection conn)
        {
            if (_featuredCache != null && DateTime.UtcNow < _featuredCacheExpiresAtUtc)
                return CloneDictList(_featuredCache);

            await FeaturedCacheLock.WaitAsync();
            try
            {
                if (_featuredCache != null && DateTime.UtcNow < _featuredCacheExpiresAtUtc)
                    return CloneDictList(_featuredCache);

                // Mỗi tuyến bay lấy đúng 1 chuyến giá tốt nhất để trang chủ đa dạng khắp Việt Nam (không lặp SGN -> DLI)
                const string sql = @"
                WITH RankedRoutes AS (
                    SELECT cb.MaChuyenBay,
                           hhk.TenHang AS TenHangHangKhong,
                           hhk.MaHang,
                           cb.SoGheTrong,
                           tb.MaTuyenBay,
                           sbDi.MaSanBay AS MaSanBayDi,
                           sbDi.ThanhPho AS ThanhPhoDi,
                           sbDen.MaSanBay AS MaSanBayDen,
                           sbDen.ThanhPho AS ThanhPhoDen,
                           ISNULL(NULLIF(sbDen.HinhAnhUrl, ''), '/images/destinations/' + sbDen.MaSanBay + '.jpg') AS HinhAnhDiemDen,
                           ISNULL(sbDen.MoTaDiemDen, N'Điểm đến hấp dẫn tại ' + sbDen.ThanhPho) AS MoTaDiemDen,
                           cb.NgayGioBay,
                           cb.ThoiGianBay,
                           CAST(ROUND(cb.GiaVeCoBan * ISNULL(hg.HeSoGia, 1.0), -3) AS money) AS GiaECO,
                           ROW_NUMBER() OVER (
                               PARTITION BY sbDi.MaSanBay, sbDen.MaSanBay
                               ORDER BY cb.GiaVeCoBan ASC, cb.NgayGioBay ASC
                           ) AS RouteRank,
                           CASE tb.MaTuyenBay
                               WHEN 'SGN-HAN' THEN 1
                               WHEN 'SGN-DAD' THEN 2
                               WHEN 'SGN-PQC' THEN 3
                               WHEN 'HAN-DAD' THEN 4
                               WHEN 'SGN-DLI' THEN 5
                               WHEN 'HAN-CXR' THEN 6
                               WHEN 'SGN-HUI' THEN 7
                               WHEN 'HAN-PQC' THEN 8
                               WHEN 'SGN-CXR' THEN 9
                               WHEN 'DAD-HAN' THEN 10
                               WHEN 'SGN-VCA' THEN 11
                               WHEN 'HAN-DLI' THEN 12
                               ELSE 50
                           END AS RoutePriority
                    FROM dbo.ChuyenBay cb
                    JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                    JOIN dbo.SanBay sbDi ON tb.MaSanBayDi = sbDi.MaSanBay
                    JOIN dbo.SanBay sbDen ON tb.MaSanBayDen = sbDen.MaSanBay
                    JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
                    JOIN dbo.HangHangKhong hhk ON mb.MaHang = hhk.MaHang
                    LEFT JOIN dbo.HangGhe hg ON hg.MaHangGhe = 'ECO'
                    WHERE cb.TrangThai = N'Đang mở bán'
                      AND cb.SoGheTrong > 0
                      AND cb.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                      AND sbDi.QuocGia = N'Việt Nam' AND sbDen.QuocGia = N'Việt Nam'
                )
                SELECT TOP 9 MaChuyenBay, TenHangHangKhong, MaHang, SoGheTrong,
                       MaSanBayDi, ThanhPhoDi, MaSanBayDen, ThanhPhoDen,
                       HinhAnhDiemDen, MoTaDiemDen, NgayGioBay, ThoiGianBay, GiaECO
                FROM RankedRoutes
                WHERE RouteRank = 1
                ORDER BY RoutePriority ASC, GiaECO ASC, NgayGioBay ASC;";
                using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
                var result = await ReadDictListAsync(cmd);
                _featuredCache = result;
                _featuredCacheExpiresAtUtc = DateTime.UtcNow.Add(FeaturedCacheDuration);
                return CloneDictList(result);
            }
            finally
            {
                FeaturedCacheLock.Release();
            }
        }

        private static List<Dictionary<string, object>> CloneDictList(List<Dictionary<string, object>> source) =>
            source.Select(row => new Dictionary<string, object>(row)).ToList();

        public static async Task<List<Dictionary<string, object>>> QueryDirectFlightsAsync(
            SqlConnection conn, string di, string den, DateTime ngay, string cheDoBay, string? maHang, string? khungGio, string sortBy, int soGheCan, string? hangGhe)
        {
            string orderClause = sortBy switch
            {
                "GIA_ASC" => "v.GiaVeCoBan ASC, v.NgayGioBay ASC",
                "THOI_GIAN_ASC" => "v.ThoiGianBay ASC, v.GiaVeCoBan ASC",
                _ => "v.NgayGioBay ASC, v.GiaVeCoBan ASC"
            };

            string sql = $@"
                SELECT v.*,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'ECO') AS GiaECO,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'BUS') AS GiaBUS,
                       dbo.fn_TinhGiaVeThucTe(v.GiaVeCoBan, 'FIR') AS GiaFIR,
                       dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, 'ECO') AS GheECO,
                       dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, 'BUS') AS GheBUS
                FROM vw_DanhSachChuyenBayChiTiet v
                WHERE v.TrangThaiChuyenBay = N'Đang mở bán'
                  AND v.SoGheTrong >= @SoGheCan
                  AND (@MaHangGhe IS NULL OR dbo.fn_DemSoGheTrongTheoHang(v.MaChuyenBay, @MaHangGhe) >= @SoGheCan)
                  AND v.NgayGioBay > DATEADD(MINUTE, 60, GETDATE())
                  AND v.MaSanBayDi = @Di
                  AND v.MaSanBayDen = @Den
                  AND CAST(v.NgayGioBay AS date) = @Ngay
                  AND (@MaHang IS NULL OR @MaHang = '' OR v.MaHang = @MaHang)
                  AND (@CheDo = 'ALL' OR (@CheDo = 'THANG' AND v.LaChuyenQuaCanh = 0) OR (@CheDo = 'QUA_CANH' AND v.LaChuyenQuaCanh = 1))
                  AND (
                      @KhungGio IS NULL OR @KhungGio = ''
                      OR (@KhungGio = 'SANG'  AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 0 AND 11)
                      OR (@KhungGio = 'CHIEU' AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 12 AND 17)
                      OR (@KhungGio = 'TOI'   AND DATEPART(HOUR, v.NgayGioBay) BETWEEN 18 AND 23)
                  )
                ORDER BY {orderClause};";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Di", di);
            cmd.Parameters.AddWithValue("@Den", den);
            cmd.Parameters.AddWithValue("@Ngay", ngay.Date);
            cmd.Parameters.AddWithValue("@SoGheCan", Math.Max(1, soGheCan));
            cmd.Parameters.Add("@MaHangGhe", SqlDbType.VarChar, 10).Value = (object?)hangGhe ?? DBNull.Value;
            cmd.Parameters.AddWithValue("@MaHang", string.IsNullOrWhiteSpace(maHang) ? DBNull.Value : maHang.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@CheDo", cheDoBay);
            cmd.Parameters.AddWithValue("@KhungGio", string.IsNullOrWhiteSpace(khungGio) ? DBNull.Value : khungGio.Trim().ToUpperInvariant());
            return await ReadDictListAsync(cmd);
        }

        public static async Task<List<Dictionary<string, object>>> QueryTransitFlightsAsync(
            SqlConnection conn, string di, string den, DateTime ngay, int soGheCan, string? maHang, string? khungGio, string sortBy, string? hangGhe)
        {
            using var cmd = new SqlCommand("sp_TimChuyenQuaCanh", conn);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@MaSanBayDi", di);
            cmd.Parameters.AddWithValue("@MaSanBayDen", den);
            cmd.Parameters.AddWithValue("@NgayBay", ngay.Date);
            cmd.Parameters.AddWithValue("@SoHanhKhach", Math.Max(1, soGheCan));
            cmd.Parameters.Add("@MaHangGhe", SqlDbType.VarChar, 10).Value = (object?)hangGhe ?? DBNull.Value;
            cmd.Parameters.AddWithValue("@MaHang", string.IsNullOrWhiteSpace(maHang) ? DBNull.Value : maHang.Trim().ToUpperInvariant());

            var rows = await ReadDictListAsync(cmd);
            if (rows.Count > 0)
            {
                var flightCodes = rows.SelectMany(r => new[] { r["Chuyen1_Ma"].ToString(), r["Chuyen2_Ma"].ToString() }).Distinct();
                using var fareCommand = new SqlCommand("""
                    SELECT c.MaChuyenBay, c.GiaVeCoBan,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'ECO') GiaECO,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'BUS') GiaBUS,
                        dbo.fn_TinhGiaVeThucTe(c.GiaVeCoBan, 'FIR') GiaFIR,
                        dbo.fn_DemSoGheTrongTheoHang(c.MaChuyenBay, 'ECO') GheECO,
                        dbo.fn_DemSoGheTrongTheoHang(c.MaChuyenBay, 'BUS') GheBUS,
                        CASE WHEN d.QuocGia <> N'Việt Nam' OR a.QuocGia <> N'Việt Nam' THEN 1 ELSE 0 END AS QuocTe
                    FROM OPENJSON(@Flights) ids JOIN dbo.ChuyenBay c ON c.MaChuyenBay = ids.value
                    JOIN dbo.TuyenBay t ON t.MaTuyenBay = c.MaTuyenBay
                    JOIN dbo.SanBay d ON d.MaSanBay = t.MaSanBayDi
                    JOIN dbo.SanBay a ON a.MaSanBay = t.MaSanBayDen;
                    """, conn);
                fareCommand.Parameters.Add("@Flights", SqlDbType.NVarChar, -1).Value = System.Text.Json.JsonSerializer.Serialize(flightCodes);
                var fares = (await ReadDictListAsync(fareCommand)).ToDictionary(r => r["MaChuyenBay"].ToString()!);
                rows = rows.Where(r => fares.ContainsKey(r["Chuyen1_Ma"].ToString()!) && fares.ContainsKey(r["Chuyen2_Ma"].ToString()!)).ToList();
                foreach (var row in rows)
                {
                    var first = fares[row["Chuyen1_Ma"].ToString()!];
                    var second = fares[row["Chuyen2_Ma"].ToString()!];
                    foreach (string tier in new[] { "ECO", "BUS", "FIR" })
                    {
                        string c = "Gia" + tier;
                        decimal one = Convert.ToDecimal(first[c]), two = Convert.ToDecimal(second[c]);
                        row[c] = one + two;
                        row["Child" + tier] = FlightPricingHelper.ChildFare(one) + FlightPricingHelper.ChildFare(two);
                    }
                    row["Infant"] = FlightPricingHelper.InfantFare(Convert.ToDecimal(first["GiaVeCoBan"]))
                        + FlightPricingHelper.InfantFare(Convert.ToDecimal(second["GiaVeCoBan"]));
                    row["IntlLegs"] = Convert.ToInt32(first["QuocTe"]) + Convert.ToInt32(second["QuocTe"]);
                    row["GheECO"] = Math.Min(Convert.ToInt32(first["GheECO"]), Convert.ToInt32(second["GheECO"]));
                    row["GheBUS"] = Math.Min(Convert.ToInt32(first["GheBUS"]), Convert.ToInt32(second["GheBUS"]));
                }
            }

            if (!string.IsNullOrWhiteSpace(khungGio))
            {
                rows = rows.Where(r =>
                {
                    int hr = Convert.ToDateTime(r["Chuyen1_GioDi"]).Hour;
                    return khungGio switch
                    {
                        "SANG" => hr <= 11,
                        "CHIEU" => hr >= 12 && hr <= 17,
                        "TOI" => hr >= 18,
                        _ => true
                    };
                }).ToList();
            }

            return sortBy switch
            {
                "GIA_ASC" => rows.OrderBy(r => Convert.ToDecimal(r["TongGiaVeCoBan"])).ToList(),
                "THOI_GIAN_ASC" => rows.OrderBy(r => Convert.ToInt32(r["TongThoiGianHanhTrinhPhut"])).ToList(),
                _ => rows.OrderBy(r => Convert.ToDateTime(r["Chuyen1_GioDi"])).ToList()
            };
        }

        public static async Task<List<(DateTime Date, decimal Price, int Hour)>> GetCalendarFaresAsync(
            SqlConnection conn, string di, string den, DateTime target, DateTime until, string fare,
            int soNguoi, string? maHang, string cheDoBay)
        {
            // Truy vấn trực tiếp trên ChuyenBay (tận dụng IX_ChuyenBay_Calendar, không gọi hàm scalar từng dòng => < 25ms)
            using var direct = new SqlCommand("""
                SELECT CAST(cb.NgayGioBay AS date) AS NgayLich,
                       MIN(CAST(ROUND(cb.GiaVeCoBan * ISNULL(hg.HeSoGia, 1.0), -3) AS money)) AS GiaLich,
                       DATEPART(HOUR, cb.NgayGioBay) AS Gio
                FROM dbo.ChuyenBay cb
                JOIN dbo.TuyenBay tb ON cb.MaTuyenBay = tb.MaTuyenBay
                JOIN dbo.MayBay mb ON cb.MaMayBay = mb.MaMayBay
                LEFT JOIN dbo.HangGhe hg ON hg.MaHangGhe = @Fare
                WHERE tb.MaSanBayDi = @Di AND tb.MaSanBayDen = @Den
                  AND cb.TrangThai = N'Đang mở bán'
                  AND cb.NgayGioBay >= @From AND cb.NgayGioBay < @Until
                  AND cb.NgayGioBay > DATEADD(MINUTE, ISNULL(cb.DongBanTruocPhut, 60), GETDATE())
                  AND cb.SoGheTrong >= @Seats
                  AND (@Airline IS NULL OR mb.MaHang = @Airline)
                  AND (@Mode = 'ALL'
                       OR (@Mode = 'THANG' AND NOT EXISTS (SELECT 1 FROM dbo.ChiTietChuyenBay ct WHERE ct.MaChuyenBay = cb.MaChuyenBay))
                       OR (@Mode = 'QUA_CANH' AND EXISTS (SELECT 1 FROM dbo.ChiTietChuyenBay ct WHERE ct.MaChuyenBay = cb.MaChuyenBay)))
                GROUP BY CAST(cb.NgayGioBay AS date), DATEPART(HOUR, cb.NgayGioBay);
                """, conn);
            direct.Parameters.AddWithValue("@Di", di);
            direct.Parameters.AddWithValue("@Den", den);
            direct.Parameters.AddWithValue("@From", target);
            direct.Parameters.AddWithValue("@Until", until);
            direct.Parameters.AddWithValue("@Fare", fare);
            direct.Parameters.AddWithValue("@Seats", Math.Clamp(soNguoi, 1, 9));
            direct.Parameters.Add("@Airline", SqlDbType.VarChar, 10).Value = string.IsNullOrEmpty(maHang) ? DBNull.Value : maHang;
            direct.Parameters.AddWithValue("@Mode", cheDoBay);

            var options = (await ReadDictListAsync(direct)).Select(r => (Date: Convert.ToDateTime(r["NgayLich"]),
                Price: Convert.ToDecimal(r["GiaLich"]), Hour: Convert.ToInt32(r["Gio"]))).ToList();

            // Chỉ chạy quét nối chuyến nếu người dùng chọn chế độ QUA_CANH hoặc tuyến không có chuyến bay thẳng nào
            if (cheDoBay == "QUA_CANH" || (cheDoBay != "THANG" && options.Count == 0))
            {
                using var transit = new SqlCommand("sp_TimChuyenQuaCanh", conn) { CommandType = CommandType.StoredProcedure, CommandTimeout = 10 };
                transit.Parameters.AddWithValue("@MaSanBayDi", di);
                transit.Parameters.AddWithValue("@MaSanBayDen", den);
                transit.Parameters.AddWithValue("@NgayBay", target);
                transit.Parameters.AddWithValue("@NgayDen", until.AddDays(-1));
                transit.Parameters.AddWithValue("@SoHanhKhach", Math.Clamp(soNguoi, 1, 9));
                transit.Parameters.AddWithValue("@MaHangGhe", fare);
                transit.Parameters.Add("@MaHang", SqlDbType.VarChar, 10).Value = string.IsNullOrEmpty(maHang) ? DBNull.Value : maHang;
                options.AddRange((await ReadDictListAsync(transit)).Select(r => (Date: Convert.ToDateTime(r["NgayLich"]).Date,
                    Price: Convert.ToDecimal(r["GiaLich"]), Hour: Convert.ToDateTime(r["NgayLich"]).Hour)));
            }

            return options;
        }

        private static async Task<List<Dictionary<string, object>>> ReadDictListAsync(SqlCommand cmd)
        {
            var list = new List<Dictionary<string, object>>();
            using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync())
            {
                var row = new Dictionary<string, object>();
                for (int i = 0; i < rd.FieldCount; i++)
                    row[rd.GetName(i)] = rd.IsDBNull(i) ? "" : rd.GetValue(i);
                list.Add(row);
            }
            return list;
        }
    }
}
