using Microsoft.Data.SqlClient;

namespace QL_DatVeMayBay.Services
{
    public interface IPricingService
    {
        Task<decimal> GetExchangeFeeAsync();
        Task PopulateSearchFaresAsync(IEnumerable<Dictionary<string, object>> direct, IEnumerable<Dictionary<string, object>> connecting);
        Task<decimal> EstimateLegAsync(decimal classFare, decimal baseFare, bool international, int adults, int children, int infants);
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
            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT dbo.fn_LayThuePhi(@Passenger, @International);", conn);
            cmd.Parameters.AddWithValue("@Passenger", loaiHanhKhach);
            cmd.Parameters.AddWithValue("@International", isInternational);
            return await cmd.ExecuteScalarAsync() is decimal tax
                ? tax : throw new InvalidOperationException($"Thiếu cấu hình thuế phí cho {loaiHanhKhach}.");
        }

        public async Task<decimal> GetExchangeFeeAsync() =>
            decimal.TryParse(await GetSystemConfigAsync("PHI_DOI_VE"), out decimal fee) && fee > 0
                ? fee : throw new InvalidOperationException("Thiếu cấu hình PHI_DOI_VE hợp lệ.");

        public async Task PopulateSearchFaresAsync(IEnumerable<Dictionary<string, object>> direct, IEnumerable<Dictionary<string, object>> connecting)
        {
            var domestic = (Adult: await GetTaxFeeAsync(false, "Người lớn"), Child: await GetTaxFeeAsync(false, "Trẻ em"));
            var international = (Adult: await GetTaxFeeAsync(true, "Người lớn"), Child: await GetTaxFeeAsync(true, "Trẻ em"));
            foreach (var row in direct)
            {
                var taxes = Convert.ToBoolean(row["LaTuyenQuocTe"]) ? international : domestic;
                row["AdultTax"] = taxes.Adult;
                row["ChildTax"] = taxes.Child;
                row["Infant"] = FlightPricingHelper.InfantFare(Convert.ToDecimal(row["GiaVeCoBan"]));
                foreach (string tier in new[] { "ECO", "BUS", "FIR" })
                    row["Child" + tier] = FlightPricingHelper.ChildFare(Convert.ToDecimal(row["Gia" + tier]));
            }

            foreach (var row in connecting)
            {
                int intl = Convert.ToInt32(row["IntlLegs"]);
                row["AdultTax"] = intl * international.Adult + (2 - intl) * domestic.Adult;
                row["ChildTax"] = intl * international.Child + (2 - intl) * domestic.Child;
            }
        }

        public async Task<decimal> EstimateLegAsync(decimal classFare, decimal baseFare, bool international, int adults, int children, int infants)
        {
            decimal adultTax = await GetTaxFeeAsync(international, "Người lớn");
            decimal childTax = await GetTaxFeeAsync(international, "Trẻ em");
            decimal infantTax = await GetTaxFeeAsync(international, "Em bé");
            return adults * (classFare + adultTax) + children * (FlightPricingHelper.ChildFare(classFare) + childTax)
                + infants * (FlightPricingHelper.InfantFare(baseFare) + infantTax);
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
                sum += giaHang * nl;
                sum += FlightPricingHelper.ChildFare(giaHang) * te;
                sum += FlightPricingHelper.InfantFare(giaCoBan) * eb;
            }
            return sum;
        }
    }
}
