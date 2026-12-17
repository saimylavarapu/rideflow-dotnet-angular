using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RideFlow.Api.Data;
using RideFlow.Api.Dtos;
using RideFlow.Api.Hubs;
using RideFlow.Api.Models;
using RideFlow.Api.Services;

namespace RideFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class SupportController(
    RideFlowDbContext db,
    IRideStoreService storeService,
    IHubContext<RideHub> hubContext) : ControllerBase
{
    [HttpGet("helpline")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(HelplineInfoResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<HelplineInfoResponse>> GetHelpline(CancellationToken ct)
    {
        var settings = await storeService.GetPlatformSettingsAsync(ct);
        var faqs = new List<FaqItemDto>
        {
            new("Where does my UPI or Credit Card payment go?",
                "Online payments settle into RideFlow's merchant account first. After deducting the platform commission, the driver's share plus 100% of any tip is credited to the Driver Wallet."),
            new("How do I check my payment transaction ID or receipt?",
                "Open the Payments tab to see every ride's Transaction ID (TXN-...), UPI/Card gateway reference, platform/driver breakdown, and refund status."),
            new("I left an item in the vehicle or was overcharged—what should I do?",
                "Submit a support ticket below linked to your Ride ID. Our Admin support team reviews tickets and can issue a direct refund to your payment method."),
            new("What happens if I press SOS during an active trip?",
                "SOS immediately logs an Urgent Safety ticket with your Ride ID and notifies the 24×7 RideFlow Safety Desk and Admin console in real time."),
        };

        return Ok(new HelplineInfoResponse(
            settings.HelplinePhone,
            settings.SupportEmail,
            settings.EmergencyNumber,
            settings.CommissionPercent,
            faqs
        ));
    }

    [HttpGet("tickets/my")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicket>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SupportTicket>>> GetMyTickets(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var isAdmin = User.IsInRole("Admin");

        var all = await db.SupportTickets.AsNoTracking().ToListAsync(ct);
        var filtered = isAdmin
            ? all
            : all.Where(t => t.RiderUserId == userId).ToList();

        return Ok(filtered.OrderByDescending(t => t.CreatedAt).ToList());
    }

    [HttpPost("tickets")]
    [Authorize]
    [ProducesResponseType(typeof(SupportTicket), StatusCodes.Status201Created)]
    public async Task<ActionResult<SupportTicket>> CreateTicket(
        [FromBody] CreateTicketRequest request,
        CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "user-rider-demo";
        var userName = User.FindFirstValue(ClaimTypes.Name) ?? "Rider";
        var userEmail = User.FindFirstValue(ClaimTypes.Email) ?? "rider@rideflow.in";

        var isUrgent = request.Category.Contains("Safety", StringComparison.OrdinalIgnoreCase)
            || request.Category.Contains("SOS", StringComparison.OrdinalIgnoreCase);

        var ticket = new SupportTicket
        {
            Id = $"TKT-{RandomNumberGenerator.GetInt32(1000, 9999)}",
            RiderUserId = userId,
            RiderName = userName,
            RiderEmail = userEmail,
            RideId = string.IsNullOrWhiteSpace(request.RideId) ? null : request.RideId.Trim(),
            Category = request.Category.Trim(),
            Priority = isUrgent ? "Urgent" : "Normal",
            Subject = request.Subject.Trim(),
            Description = request.Description.Trim(),
            Status = "Open",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };

        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync(ct);

        await hubContext.Clients.Group(RideHub.UserGroup(ticket.RiderUserId)).SendAsync("TicketUpdated", ticket, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("TicketUpdated", ticket, ct);
        return CreatedAtAction(nameof(GetMyTickets), new { id = ticket.Id }, ticket);
    }
}
