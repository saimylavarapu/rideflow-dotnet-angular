using Microsoft.AspNetCore.SignalR;

namespace RideFlow.Api.Hubs;

/// <summary>
/// Real-time SignalR hub pushing ride status updates, incoming driver offers,
/// and driver earnings changes instantly to connected Angular clients.
/// </summary>
public sealed class RideHub : Hub
{
    public async Task BroadcastDriverPosition(string rideId, double x, double y, double angle)
    {
        await Clients.Others.SendAsync("DriverLocationUpdated", new { rideId, x, y, angle });
    }
}
