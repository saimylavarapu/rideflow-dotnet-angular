using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using RideFlow.Api.Dtos;
using RideFlow.Api.Hubs;
using RideFlow.Api.Models;
using RideFlow.Api.Services;

namespace RideFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Driver")]
public sealed class DriverController(
    IRideStoreService storeService,
    IHubContext<RideHub> hubContext) : ControllerBase
{
    [HttpGet("profile")]
    [ProducesResponseType(typeof(DriverProfile), StatusCodes.Status200OK)]
    public async Task<ActionResult<DriverProfile>> GetProfile(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var profile = await storeService.GetDriverProfileAsync(userId, ct);
        return Ok(profile);
    }

    [HttpPatch("status")]
    [ProducesResponseType(typeof(DriverProfile), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DriverProfile>> UpdateStatus(
        [FromBody] UpdateDriverStatusRequest request,
        CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        try
        {
            var updated = await storeService.UpdateDriverOnlineAsync(userId, request.Online, ct);
            await hubContext.Clients.Group(RideHub.UserGroup(updated.UserId)).SendAsync("DriverProfileUpdated", updated, ct);
            await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("DriverProfileUpdated", updated, ct);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message });
        }
    }
}
