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
[Authorize(Roles = "Admin")]
public sealed class AdminController(
    RideFlowDbContext db,
    IRideStoreService storeService,
    IRazorpayGatewayService razorpay,
    IHubContext<RideHub> hubContext) : ControllerBase
{
    private static readonly HashSet<string> AllowedTicketStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Open", "In Review", "Resolved", "Refunded"
    };

    [HttpGet("overview")]
    [ProducesResponseType(typeof(AdminOverviewResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminOverviewResponse>> GetOverview(CancellationToken ct)
    {
        var settings = await storeService.GetPlatformSettingsAsync(ct);
        var transactions = (await db.PaymentTransactions.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(t => t.CreatedAt)
            .ToList();
        var payouts = (await db.DriverPayouts.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(p => p.CreatedAt)
            .ToList();
        var tickets = (await db.SupportTickets.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(t => t.Priority == "Urgent")
            .ThenByDescending(t => t.CreatedAt)
            .ToList();
        var drivers = await db.DriverProfiles.AsNoTracking().OrderBy(d => d.Id).ToListAsync(ct);
        var totalUsers = await db.Users.CountAsync(ct);
        var completedRides = await db.Rides.CountAsync(r => r.Status == "completed", ct);

        var paidTxns = transactions.Where(t => t.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase)).ToList();
        var refundedTxns = transactions.Where(t => t.Status.Equals("Refunded", StringComparison.OrdinalIgnoreCase)).ToList();

        var metrics = new AdminMetricsDto(
            GrossRideVolume: paidTxns.Sum(t => t.GrossAmount),
            PlatformCommissionEarned: paidTxns.Sum(t => t.PlatformCommission),
            TotalDriverShare: paidTxns.Sum(t => t.DriverShare),
            TotalTips: paidTxns.Sum(t => t.TipAmount),
            PendingDriverPayouts: drivers.Where(d => d.WalletBalance > 0).Sum(d => d.WalletBalance),
            TotalSettledPayouts: drivers.Sum(d => d.TotalSettledPayouts),
            RefundedAmount: refundedTxns.Sum(t => t.GrossAmount + t.TipAmount),
            CompletedRidesCount: completedRides,
            OpenTicketsCount: tickets.Count(t => t.Status is "Open" or "In Review"),
            TotalUsersCount: totalUsers,
            CommissionPercent: settings.CommissionPercent
        );

        return Ok(new AdminOverviewResponse(metrics, settings, transactions, payouts, tickets, drivers));
    }

    [HttpPatch("settings/commission")]
    [ProducesResponseType(typeof(PlatformSetting), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PlatformSetting>> UpdateCommission(
        [FromBody] UpdateCommissionRequest request,
        CancellationToken ct)
    {
        var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin";
        var settings = await storeService.GetPlatformSettingsAsync(ct);
        settings.CommissionPercent = Math.Round(request.CommissionPercent, 2);
        settings.UpdatedBy = adminName;
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        await hubContext.Clients.All.SendAsync("PlatformSettingsUpdated", settings, ct);
        return Ok(settings);
    }

    [HttpPost("payouts/{driverUserId}/settle")]
    [ProducesResponseType(typeof(WithdrawResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WithdrawResponse>> SettleDriverPayout(
        string driverUserId,
        CancellationToken ct)
    {
        var driver = await db.DriverProfiles.FirstOrDefaultAsync(d => d.UserId == driverUserId, ct);
        if (driver is null)
            return NotFound(new { error = "Driver profile not found." });

        if (driver.WalletBalance <= 0)
            return BadRequest(new { error = "Driver has no positive balance pending settlement." });

        var adminName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin";
        var amount = driver.WalletBalance;
        var payout = new DriverPayout
        {
            Id = $"PAYOUT-{RandomNumberGenerator.GetInt32(1000, 9999)}",
            DriverUserId = driver.UserId,
            DriverName = driver.Name,
            UpiId = driver.UpiId,
            Amount = amount,
            Status = "Settled",
            SettledBy = adminName,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        driver.WalletBalance = 0;
        driver.TotalSettledPayouts += amount;
        db.DriverPayouts.Add(payout);
        await db.SaveChangesAsync(ct);

        await hubContext.Clients.Group(RideHub.UserGroup(driver.UserId)).SendAsync("DriverProfileUpdated", driver, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("DriverProfileUpdated", driver, ct);
        return Ok(new WithdrawResponse(payout, driver));
    }

    [HttpPost("transactions/{id}/refund")]
    [ProducesResponseType(typeof(PaymentTransaction), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentTransaction>> RefundTransaction(string id, CancellationToken ct)
    {
        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (txn is null)
            return NotFound(new { error = "Transaction not found." });

        if (txn.Status.Equals("Refunded", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Transaction is already refunded." });

        if (txn.Status.Equals("Pending Payment", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Cannot refund an unpaid pending transaction." });

        if (txn.GatewayProvider.Equals("Razorpay", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(txn.GatewayPaymentId))
        {
            var amountPaise = (long)Math.Round((txn.GrossAmount + txn.TipAmount) * 100m, MidpointRounding.AwayFromZero);
            var refund = await razorpay.RefundPaymentAsync(txn.GatewayPaymentId, amountPaise, ct);
            txn.GatewayRefundId = refund.RefundId;
        }

        txn.Status = "Refunded";

        if (!string.IsNullOrWhiteSpace(txn.DriverUserId))
        {
            var driver = await db.DriverProfiles.FirstOrDefaultAsync(d => d.UserId == txn.DriverUserId, ct);
            if (driver is not null && txn.DriverWalletDelta > 0)
            {
                driver.WalletBalance -= txn.DriverWalletDelta;
            }
        }

        await db.SaveChangesAsync(ct);
        await hubContext.Clients.Group(RideHub.UserGroup(txn.RiderUserId)).SendAsync("TransactionCreated", txn, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("TransactionCreated", txn, ct);
        if (!string.IsNullOrWhiteSpace(txn.DriverUserId))
        {
            await hubContext.Clients.Group(RideHub.UserGroup(txn.DriverUserId)).SendAsync("TransactionCreated", txn, ct);
        }
        return Ok(txn);
    }

    [HttpPatch("tickets/{id}")]
    [ProducesResponseType(typeof(SupportTicket), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicket>> UpdateTicket(
        string id,
        [FromBody] UpdateTicketRequest request,
        CancellationToken ct)
    {
        if (!AllowedTicketStatuses.Contains(request.Status))
            return BadRequest(new { error = "Invalid ticket status." });

        var ticket = await db.SupportTickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound(new { error = "Support ticket not found." });

        ticket.Status = request.Status;
        if (request.AdminNote is not null)
            ticket.AdminNote = request.AdminNote.Trim();
        ticket.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        await hubContext.Clients.Group(RideHub.UserGroup(ticket.RiderUserId)).SendAsync("TicketUpdated", ticket, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("TicketUpdated", ticket, ct);
        return Ok(ticket);
    }

    [HttpPatch("drivers/{driverUserId}/status")]
    [ProducesResponseType(typeof(DriverProfile), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DriverProfile>> UpdateDriverAccountStatus(
        string driverUserId,
        [FromBody] UpdateDriverAccountStatusRequest request,
        CancellationToken ct)
    {
        var normalized = request.AccountStatus.Equals("Suspended", StringComparison.OrdinalIgnoreCase)
            ? "Suspended"
            : request.AccountStatus.Equals("Approved", StringComparison.OrdinalIgnoreCase)
                ? "Approved"
                : null;

        if (normalized is null)
            return BadRequest(new { error = "AccountStatus must be 'Approved' or 'Suspended'." });

        var driver = await db.DriverProfiles.FirstOrDefaultAsync(d => d.UserId == driverUserId, ct);
        if (driver is null)
            return NotFound(new { error = "Driver profile not found." });

        driver.AccountStatus = normalized;
        if (normalized == "Suspended")
            driver.Online = false;

        await db.SaveChangesAsync(ct);
        await hubContext.Clients.Group(RideHub.UserGroup(driver.UserId)).SendAsync("DriverProfileUpdated", driver, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("DriverProfileUpdated", driver, ct);
        return Ok(driver);
    }
}
