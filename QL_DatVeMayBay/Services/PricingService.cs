using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public interface IPricingService
    {
        Task<decimal> GetTaxFeeAsync(bool isInternational, string loaiHanhKhach);
        Task<string?> GetSystemConfigAsync(string key);
        Task<decimal> GetSystemConfigDecimalAsync(string key, decimal fallback);
        Task<int> GetSystemConfigIntAsync(string key, int fallback);
        Task<decimal> GetClassFareAsync(decimal baseFare, string fareClass);
        decimal CalculateEstimatedFareTotal(List<Dictionary<string, object>> legs, int nl, int te, int eb);
    }

    public class PricingService : IPricingService
    {
        private readonly string _connStr;

        public PricingService(IConfiguration config)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
        }

        public async Task<decimal> GetTaxFeeAsync(bool isInternational, string loaiHanhKhach)
        {
            string loai = isInternational ? "QUOC_TE" : "NOI_DIA";
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            const string sql = @"
                SELECT TOP 1 SoTien
                FROM dbo.CauHinhThuePhi
                WHERE Loai = @Loai AND DoiTuong = @DoiTuong AND TrangThai = 1
                  AND TuNgay <= CAST(GETDATE() AS date)
                  AND (DenNgay IS NULL OR DenNgay >= CAST(GETDATE() AS date))
                ORDER BY TuNgay DESC, MaCauHinh DESC;";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Loai", loai);
            cmd.Parameters.AddWithValue("@DoiTuong", loaiHanhKhach);
            var obj = await cmd.ExecuteScalarAsync();
            if (obj != null && obj != DBNull.Value)
                return Convert.ToDecimal(obj);

            return loaiHanhKhach switch
            {
                "Em bé" => 0m,
                "Trẻ em" => FlightPricingHelper.ChildTax(isInternational),
                _ => FlightPricingHelper.AdultTax(isInternational)
            };
        }

        public async Task<string?> GetSystemConfigAsync(string key)
        {
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT GiaTri FROM dbo.CauHinhHeThong WHERE MaCauHinh = @K;", conn);
            cmd.Parameters.AddWithValue("@K", key);
            var obj = await cmd.ExecuteScalarAsync();
            return obj == null || obj == DBNull.Value ? null : obj.ToString();
        }

        public async Task<decimal> GetSystemConfigDecimalAsync(string key, decimal fallback)
        {
            string? val = await GetSystemConfigAsync(key);
            return decimal.TryParse(val, out decimal d) ? d : fallback;
        }

        public async Task<int> GetSystemConfigIntAsync(string key, int fallback)
        {
            string? val = await GetSystemConfigAsync(key);
            return int.TryParse(val, out int i) ? i : fallback;
        }

        public async Task<decimal> GetClassFareAsync(decimal baseFare, string fareClass)
        {
            using var connection = new SqlConnection(_connStr);
            await connection.OpenAsync();
            using var command = new SqlCommand("SELECT dbo.fn_TinhGiaVeThucTe(@Base, @Class);", connection);
            command.Parameters.AddWithValue("@Base", baseFare);
            command.Parameters.AddWithValue("@Class", fareClass);
            return Convert.ToDecimal(await command.ExecuteScalarAsync());
        }

        public decimal CalculateEstimatedFareTotal(List<Dictionary<string, object>> legs, int nl, int te, int eb)
        {
            decimal sum = 0m;
            foreach (var l in legs)
            {
                decimal giaHang = Convert.ToDecimal(l["GiaTheoHang"]);
                decimal giaCoBan = Convert.ToDecimal(l["GiaVeCoBan"]);
                bool legIntl = l.ContainsKey("LaTuyenQuocTe") && Convert.ToBoolean(l["LaTuyenQuocTe"]);
                sum += giaHang * nl;
                sum += FlightPricingHelper.ChildFare(giaHang, legIntl) * te;
                sum += FlightPricingHelper.InfantFare(giaCoBan) * eb;
            }
            return sum;
        }
    }
}
