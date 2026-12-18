using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace RideFlow.Api.Hubs;

/// <summary>
/// Scoped SignalR hub placing authenticated connections into private per-user and per-role groups
/// so ride events, OTPs, payment transactions, and support tickets are never leaked across users.
/// </summary>
public sealed class RideHub : Hub
{
    public const string DriverRoleGroup = "role:Driver";
    public const string AdminRoleGroup = "role:Admin";

    public static string UserGroup(string userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = Context.User?.FindFirstValue(ClaimTypes.Role);

        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));

            if (string.Equals(role, "Driver", StringComparison.OrdinalIgnoreCase))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, DriverRoleGroup);
            }
            else if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, AdminRoleGroup);
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task BroadcastDriverPosition(string riderUserId, string rideId, double lat, double lng, double headingDeg)
    {
        if (Context.User?.IsInRole("Driver") != true || string.IsNullOrWhiteSpace(riderUserId))
            return;

        await Clients.Group(UserGroup(riderUserId))
            .SendAsync("DriverLocationUpdated", new { rideId, lat, lng, headingDeg });
    }
}
