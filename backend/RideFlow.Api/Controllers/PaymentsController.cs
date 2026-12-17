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
[Authorize]
public sealed class PaymentsController(
    RideFlowDbContext db,
    IRideStoreService storeService,
    IHubContext<RideHub> hubContext) : ControllerBase
{
    [HttpGet("my")]
    [ProducesResponseType(typeof(MyPaymentsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<MyPaymentsResponse>> GetMyPayments(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Rider";
        var settings = await storeService.GetPlatformSettingsAsync(ct);

        var allTxns = await db.PaymentTransactions.AsNoTracking().ToListAsync(ct);
        var orderedTxns = allTxns.OrderByDescending(t => t.CreatedAt).ToList();

        if (role.Equals("Driver", StringComparison.OrdinalIgnoreCase))
        {
            var dp = await storeService.GetDriverProfileAsync(userId, ct);
            var driverTxns = orderedTxns
                .Where(t => t.DriverUserId == dp.UserId)
                .ToList();
            var payouts = (await db.DriverPayouts.AsNoTracking()
                .Where(p => p.DriverUserId == dp.UserId)
                .ToListAsync(ct))
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            return Ok(new MyPaymentsResponse(
                Role: role,
                CommissionPercent: settings.CommissionPercent,
                TotalPaidByRider: 0,
                DriverProfile: dp,
                Transactions: driverTxns,
                Payouts: payouts
            ));
        }

        // Strict multi-user isolation: Riders see only their own payment records; Admin sees all
        var visibleTxns = role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
            ? orderedTxns
            : orderedTxns.Where(t => t.RiderUserId == userId).ToList();

        var totalPaid = visibleTxns
            .Where(t => !t.Status.Equals("Refunded", StringComparison.OrdinalIgnoreCase))
            .Sum(t => t.GrossAmount + t.TipAmount);

        return Ok(new MyPaymentsResponse(
            Role: role,
            CommissionPercent: settings.CommissionPercent,
            TotalPaidByRider: totalPaid,
            DriverProfile: null,
            Transactions: visibleTxns,
            Payouts: []
        ));
    }

    [HttpPost("driver/withdraw")]
    [Authorize(Roles = "Driver")]
    [ProducesResponseType(typeof(WithdrawResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<WithdrawResponse>> WithdrawDriverWallet(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var dp = await storeService.GetDriverProfileAsync(userId, ct);

        if (dp.WalletBalance <= 0)
            return BadRequest(new { error = "No positive wallet balance available to withdraw." });

        var amount = dp.WalletBalance;
        var payout = new DriverPayout
        {
            Id = $"PAYOUT-{RandomNumberGenerator.GetInt32(1000, 9999)}",
            DriverUserId = dp.UserId,
            DriverName = dp.Name,
            UpiId = dp.UpiId,
            Amount = amount,
            Status = "Settled",
            SettledBy = "Instant UPI Withdrawal",
            CreatedAt = DateTimeOffset.UtcNow,
        };

        dp.WalletBalance = 0;
        dp.TotalSettledPayouts += amount;
        db.DriverPayouts.Add(payout);
        await db.SaveChangesAsync(ct);

        await hubContext.Clients.Group(RideHub.UserGroup(dp.UserId)).SendAsync("DriverProfileUpdated", dp, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("DriverProfileUpdated", dp, ct);
        return Ok(new WithdrawResponse(payout, dp));
    }
}
