using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using QL_DatVeMayBay.Security;
using QL_DatVeMayBay.Services;

namespace QL_DatVeMayBay.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly IChatService _chatService;

        public ChatHub(IChatService chatService)
        {
            _chatService = chatService;
        }

        public override async Task OnConnectedAsync()
        {
            var user = Context.User;
            if (user != null && user.IsStaff() && user.HasStaffRole(4))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, "STAFF_SUPPORT");
            }
            await base.OnConnectedAsync();
        }

        // Khách chỉ được join đúng phòng của chính mình (lấy MaKH từ Claims, bỏ qua maPhong giả mạo từ client)
        public async Task<int> JoinCustomerRoom()
        {
            if (!Context.User.IsCustomer())
                throw new HubException("Chỉ khách hàng mới gọi được JoinCustomerRoom.");

            string maKH = Context.User.GetUserId()!;
            var room = await _chatService.GetOrCreateCustomerRoomAsync(maKH);
            await Groups.AddToGroupAsync(Context.ConnectionId, $"CHAT_{room.MaPhong}");
            return room.MaPhong;
        }

        // Nhân viên CSKH join phòng để hỗ trợ (chống IDOR: chỉ NV được phân công, phòng chưa giao, hoặc Trưởng nhóm CSKH)
        public async Task JoinStaffRoom(int maPhong)
        {
            if (Context.User == null || !Context.User.HasStaffRole(4))
                throw new HubException("Không có quyền truy cập phòng chat hỗ trợ.");

            string maNV = Context.User.GetUserId()!;
            if (!await _chatService.CanAccessChatRoomAsync(maPhong, maNV, Context.User.IsTeamLead()))
                throw new HubException("Bạn không được phân công phụ trách phòng chat này.");

            await Groups.AddToGroupAsync(Context.ConnectionId, $"CHAT_{maPhong}");
        }

        public async Task SendCustomerMessage(string noiDung, string? tepUrl = null, string? loaiTep = null)
        {
            if (!Context.User.IsCustomer())
                throw new HubException("Không có quyền gửi tin nhắn khách hàng.");

            string maKH = Context.User.GetUserId()!;
            var room = await _chatService.GetOrCreateCustomerRoomAsync(maKH);
            var (ok, _, err) = await _chatService.SendMessageAsync(room.MaPhong, "KH", maKH, Context.User.GetDisplayName(), noiDung, tepUrl, loaiTep);
            if (!ok) throw new HubException(err ?? "Không thể gửi tin nhắn.");
        }

        public async Task SendStaffMessage(int maPhong, string noiDung, string? tepUrl = null, string? loaiTep = null)
        {
            if (!Context.User.HasStaffRole(4))
                throw new HubException("Chỉ nhân viên CSKH mới được phản hồi phòng chat.");

            string maNV = Context.User.GetUserId()!;
            bool isLead = Context.User.IsTeamLead();
            if (!await _chatService.CanAccessChatRoomAsync(maPhong, maNV, isLead))
                throw new HubException("Bạn không có quyền gửi tin vào phòng chat của nhân viên khác.");

            var (ok, _, err) = await _chatService.SendMessageAsync(maPhong, "NV", maNV, Context.User.GetDisplayName(), noiDung, tepUrl, loaiTep, isLead);
            if (!ok) throw new HubException(err ?? "Không thể gửi tin nhắn.");
        }

        public async Task NotifyTyping(int maPhong)
        {
            var user = Context.User;
            if (user.IsCustomer())
            {
                var room = await _chatService.GetOrCreateCustomerRoomAsync(user.GetUserId()!);
                maPhong = room.MaPhong;
            }
            else if (user.HasStaffRole(4))
            {
                if (!await _chatService.CanAccessChatRoomAsync(maPhong, user.GetUserId()!, user.IsTeamLead()))
                    return;
            }
            else
            {
                return;
            }
            await Clients.OthersInGroup($"CHAT_{maPhong}").SendAsync("UserTyping", new
            {
                maPhong,
                ten = user.GetDisplayName(),
                loai = user.GetUserType()
            });
        }

        public async Task MarkAsRead(int maPhong)
        {
            var user = Context.User;
            if (user.IsCustomer())
            {
                var room = await _chatService.GetOrCreateCustomerRoomAsync(user.GetUserId()!);
                await _chatService.MarkReadAsync(room.MaPhong, "KH");
            }
            else if (user.HasStaffRole(4))
            {
                await _chatService.MarkReadAsync(maPhong, "NV", user.GetUserId(), user.IsTeamLead());
            }
        }
    }
}
