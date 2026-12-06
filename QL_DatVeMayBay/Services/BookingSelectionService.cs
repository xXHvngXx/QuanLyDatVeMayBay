using Microsoft.Data.SqlClient;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Services
{
    public sealed record BookingSelections(List<int> Outbound, List<int>? OutboundConnection,
        List<int>? Inbound, List<int>? InboundConnection, HashSet<int> SelectedOutbound, HashSet<int> SelectedOutboundConnection,
        HashSet<int> SelectedInbound, HashSet<int> SelectedInboundConnection, List<TicketServiceSelection> Services, decimal Total);

    public sealed class BookingSelectionService(IConfiguration config, ISeatService seats, IBookingService booking)
    {
        private readonly string connectionString = config.GetConnectionString("DefaultConnection")!;

        public async Task<(BookingSelections? Selection, string? Error)> ResolveAsync(BookingDraftModel draft,
            List<int>? gheDiIds, List<int>? gheDi2Ids, List<int>? gheVeIds, List<int>? gheVe2Ids, string? confirmedTotal, List<string>? selectedTicketServices)
        {
            int seatedCount = draft.NguoiLon + draft.TreEm;
            var selectedDi = new HashSet<int>(gheDiIds ?? []);
            var selectedDi2 = new HashSet<int>(gheDi2Ids ?? []);
            var selectedVe = new HashSet<int>(gheVeIds ?? []);
            var selectedVe2 = new HashSet<int>(gheVe2Ids ?? []);
            if (!decimal.TryParse(confirmedTotal, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out decimal expectedAmount))
            {
                return (null, "Vui lòng kiểm tra và xác nhận lại tổng tiền.");
            }

            using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            gheDiIds = await seats.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayDi, draft.HangGheDi, gheDiIds, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayDi2))
                gheDi2Ids = await seats.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayDi2, draft.HangGheDi, gheDi2Ids, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe))
                gheVeIds = await seats.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayVe, draft.HangGheVe, gheVeIds, seatedCount);
            if (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe2))
                gheVe2Ids = await seats.ResolveSeatSelectionAsync(conn, draft.MaChuyenBayVe2, draft.HangGheVe, gheVe2Ids, seatedCount);

            if (gheDiIds.Count != seatedCount ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayDi2) && gheDi2Ids!.Count != seatedCount) ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe) && gheVeIds!.Count != seatedCount) ||
                (!string.IsNullOrWhiteSpace(draft.MaChuyenBayVe2) && gheVe2Ids!.Count != seatedCount))
            {
                return (null, "Một số chặng bay không còn đủ ghế trống cho hạng vé đã chọn. Vui lòng chọn lại!");
            }

            var ticketServices = new List<TicketServiceSelection>();
            foreach (string token in selectedTicketServices ?? [])
            {
                var parts = token.Split(':', 3);
                if (parts.Length != 3 || !int.TryParse(parts[0], out int index) ||
                    parts[1].Length is < 1 or > 20 || parts[2].Length is < 1 or > 15 || ticketServices.Count >= 300)
                {
                    return (null, "Danh sách dịch vụ đã chọn không hợp lệ.");
                }
                ticketServices.Add(new TicketServiceSelection(index, parts[1], parts[2]));
            }

            return (new BookingSelections(gheDiIds, gheDi2Ids, gheVeIds, gheVe2Ids, selectedDi, selectedDi2,
                selectedVe, selectedVe2, ticketServices, expectedAmount), null);
        }

        public async Task<UnifiedHoldResult> HoldAsync(string customerId, BookingDraftModel draft,
            BookingSelections selection, List<string>? selectedServiceIds, string? appliedVoucher)
        {
            return await booking.ExecuteUnifiedHoldAsync(
                customerId,
                draft.MaChuyenBayDi, draft.MaChuyenBayDi2, draft.MaChuyenBayVe, draft.MaChuyenBayVe2,
                selection.Outbound, selection.OutboundConnection, selection.Inbound, selection.InboundConnection,
                draft.Passengers, draft.NguoiLienHe, draft.SdtLienHe, draft.EmailLienHe,
                selectedServiceIds, appliedVoucher, hangDi: draft.HangGheDi, hangVe: draft.HangGheVe,
                confirmedTotal: selection.Total, selectedSeatsDi: selection.SelectedOutbound, selectedSeatsDi2: selection.SelectedOutboundConnection,
                selectedSeatsVe: selection.SelectedInbound, selectedSeatsVe2: selection.SelectedInboundConnection, ticketServices: selection.Services);
        }
    }
}
