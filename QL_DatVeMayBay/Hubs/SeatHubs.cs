using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;
using System.Text.RegularExpressions;

namespace QL_DatVeMayBay.Hubs
{
    [Authorize]
    public partial class SeatHub : Hub
    {
        private readonly string _connStr;
        private readonly IBookingService _bookingService;

        public SeatHub(IConfiguration config, IBookingService bookingService)
        {
            _connStr = config.GetConnectionString("DefaultConnection")!;
            _bookingService = bookingService;
        }

        [GeneratedRegex("^[A-Z0-9\\-]{3,20}$")]
        private static partial Regex FlightCodeRegex();

        [GeneratedRegex("^[A-Z0-9\\-]{4,15}$")]
        private static partial Regex PnrRegex();

        public async Task JoinFlightRoom(string maChuyenBay)
        {
            if (string.IsNullOrWhiteSpace(maChuyenBay))
                throw new HubException("Mã chuyến bay không hợp lệ.");

            string cb = maChuyenBay.Trim().ToUpperInvariant();
            if (!FlightCodeRegex().IsMatch(cb))
                throw new HubException("Định dạng mã chuyến bay không hợp lệ.");

            using var conn = new SqlConnection(_connStr);
            await conn.OpenAsync();
            using var cmd = new SqlCommand("SELECT COUNT(1) FROM dbo.ChuyenBay WHERE MaChuyenBay = @CB;", conn);
            cmd.Parameters.AddWithValue("@CB", cb);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 0)
                throw new HubException("Không tìm thấy chuyến bay.");

            await Groups.AddToGroupAsync(Context.ConnectionId, $"FLIGHT_{cb}");
        }

        public async Task JoinBookingPaymentRoom(string maDatCho)
        {
            if (string.IsNullOrWhiteSpace(maDatCho))
                throw new HubException("Mã đặt chỗ không hợp lệ.");

            string pnr = maDatCho.Trim().ToUpperInvariant();
            if (!PnrRegex().IsMatch(pnr))
                throw new HubException("Định dạng mã đặt chỗ không hợp lệ.");

            var user = Context.User;
            if (user?.Identity?.IsAuthenticated != true)
                throw new HubException("Yêu cầu đăng nhập để theo dõi trạng thái thanh toán.");

            // Chỉ chủ đơn khách hàng hoặc nhân viên Thu ngân được vào phòng theo dõi thanh toán
            bool allowed = user.IsCustomer()
                ? await _bookingService.IsCustomerOwnerAsync(user, pnr)
                : user.HasStaffRole(2);

            if (!allowed)
                throw new HubException("Bạn không có quyền theo dõi giao dịch thanh toán của hồ sơ này.");

            await Groups.AddToGroupAsync(Context.ConnectionId, $"PAYMENT_{pnr}");
        }
    }
}
