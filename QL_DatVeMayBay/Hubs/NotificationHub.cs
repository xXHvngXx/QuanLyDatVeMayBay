using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using QL_DatVeMayBay.Security;
using System.Collections.Concurrent;

namespace QL_DatVeMayBay.Hubs
{
    [Authorize]
    public class NotificationHub : Hub
    {
        // Theo dõi các kết nối online của nhân viên: MaNV -> tập ConnectionId
        private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> OnlineStaffConnections = new();

        public static IReadOnlyCollection<string> GetOnlineStaffIds()
        {
            return OnlineStaffConnections
                .Where(kv => !kv.Value.IsEmpty)
                .Select(kv => kv.Key)
                .ToList();
        }

        public static bool IsStaffOnline(string maNV) =>
            OnlineStaffConnections.TryGetValue(maNV, out var set) && !set.IsEmpty;

        public override async Task OnConnectedAsync()
        {
            var user = Context.User;
            if (user?.Identity?.IsAuthenticated == true)
            {
                string? userType = user.GetUserType();
                string? userId = user.GetUserId();
                if (!string.IsNullOrWhiteSpace(userType) && !string.IsNullOrWhiteSpace(userId))
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, $"USER_{userType}_{userId}");
                    if (userType == "NV")
                    {
                        var conns = OnlineStaffConnections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
                        conns[Context.ConnectionId] = 1;
                        await Groups.AddToGroupAsync(Context.ConnectionId, $"ROLE_{user.GetRoleId()}");
                        await Groups.AddToGroupAsync(Context.ConnectionId, "ALL_STAFF");
                        if (user.IsTeamLead())
                            await Groups.AddToGroupAsync(Context.ConnectionId, "TEAM_LEADS");
                    }
                }
            }
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var user = Context.User;
            if (user?.IsStaff() == true)
            {
                string? userId = user.GetUserId();
                if (!string.IsNullOrWhiteSpace(userId) && OnlineStaffConnections.TryGetValue(userId, out var conns))
                {
                    conns.TryRemove(Context.ConnectionId, out _);
                }
            }
            await base.OnDisconnectedAsync(exception);
        }
    }
}
