using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    IRazorpayGatewayService razorpay,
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
            .Where(t => t.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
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

    [HttpPost("razorpay/create-order")]
    [ProducesResponseType(typeof(RazorpayOrderResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RazorpayOrderResponse>> CreateRazorpayOrder(
        [FromBody] CreateRazorpayOrderRequest request,
        CancellationToken ct)
    {
        var ride = await storeService.GetRideByIdAsync(request.RideId.Trim(), ct);
        if (ride is null)
            return NotFound(new { error = $"Ride '{request.RideId}' was not found." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        if (!User.IsInRole("Admin") && ride.RiderUserId != userId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "You can only create Razorpay orders for your own rides." });

        if (ride.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Cash rides are paid directly to the driver." });

        if (ride.Fare <= 0)
            return BadRequest(new { error = "This ride has no payable balance." });

        var settings = await storeService.GetPlatformSettingsAsync(ct);
        var driver = await storeService.GetDriverProfileAsync(ride.DriverUserId, ct);

        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.RideId == ride.Id, ct);
        if (txn is null)
        {
            txn = await storeService.RecordRidePaymentAsync(ride, driver, settings.CommissionPercent, ct);
            await db.SaveChangesAsync(ct);
        }

        if (txn.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "This ride has already been paid." });

        if (txn.Status.Equals("Refunded", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Refunded transactions cannot be re-charged." });

        var amountInr = txn.GrossAmount + txn.TipAmount;
        var amountPaise = (long)Math.Round(amountInr * 100m, MidpointRounding.AwayFromZero);

        var created = await razorpay.CreateOrderAsync(amountPaise, txn.Id, ride.Id, ride.RiderUserId, ct);
        txn.GatewayProvider = "Razorpay";
        txn.GatewayOrderId = created.OrderId;
        await db.SaveChangesAsync(ct);

        var rider = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == ride.RiderUserId, ct);

        return Ok(new RazorpayOrderResponse(
            Mode: created.Mode,
            KeyId: created.KeyId,
            OrderId: created.OrderId,
            TransactionId: txn.Id,
            RideId: ride.Id,
            AmountPaise: created.AmountPaise,
            AmountInr: amountInr,
            Currency: created.Currency,
            CustomerName: rider?.FullName ?? "RideFlow Rider",
            CustomerEmail: rider?.Email ?? "rider@rideflow.in",
            Description: $"RideFlow Tuni ({ride.Id}): {ride.PickupName} → {ride.DropoffName}",
            SandboxPaymentId: created.SandboxPaymentId,
            SandboxSignature: created.SandboxSignature
        ));
    }

    [HttpPost("razorpay/verify")]
    [ProducesResponseType(typeof(RazorpayVerifyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RazorpayVerifyResponse>> VerifyRazorpayPayment(
        [FromBody] VerifyRazorpayPaymentRequest request,
        CancellationToken ct)
    {
        var txn = await db.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.GatewayOrderId == request.OrderId.Trim() && t.RideId == request.RideId.Trim(), ct);
        if (txn is null)
            return NotFound(new { error = "Matching Razorpay order was not found." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        if (!User.IsInRole("Admin") && txn.RiderUserId != userId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "You are not authorized to verify this payment." });

        if (!razorpay.VerifyCheckoutSignature(request.OrderId, request.PaymentId, request.Signature))
            return BadRequest(new { error = "Invalid Razorpay payment signature (HMAC-SHA256 mismatch). Settlement rejected." });

        var (captured, driver, alreadyCaptured) = await storeService.CaptureRazorpayPaymentAsync(
            request.OrderId.Trim(),
            request.PaymentId.Trim(),
            ct);

        if (captured is null)
            return NotFound(new { error = "Payment transaction could not be captured." });

        if (!alreadyCaptured)
        {
            await BroadcastCapturedPaymentAsync(captured, driver, ct);
        }

        return Ok(new RazorpayVerifyResponse(captured, driver, alreadyCaptured));
    }

    [HttpPost("razorpay/webhook")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RazorpayWebhook(CancellationToken ct)
    {
        string rawBody;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            rawBody = await reader.ReadToEndAsync(ct);
        }

        var signatureHeader = Request.Headers["X-Razorpay-Signature"].ToString();
        if (!razorpay.VerifyWebhookSignature(rawBody, signatureHeader))
            return Unauthorized(new { error = "Invalid Razorpay webhook signature." });

        using var doc = JsonDocument.Parse(rawBody);
        var eventType = doc.RootElement.TryGetProperty("event", out var evProp) ? evProp.GetString() ?? "" : "";

        if (eventType is "payment.captured" or "order.paid")
        {
            if (doc.RootElement.TryGetProperty("payload", out var payloadEl) &&
                payloadEl.TryGetProperty("payment", out var payWrap) &&
                payWrap.TryGetProperty("entity", out var payEntity))
            {
                var orderId = payEntity.TryGetProperty("order_id", out var o) ? o.GetString() : null;
                var paymentId = payEntity.TryGetProperty("id", out var p) ? p.GetString() : null;

                if (!string.IsNullOrWhiteSpace(orderId) && !string.IsNullOrWhiteSpace(paymentId))
                {
                    var (captured, driver, alreadyCaptured) = await storeService.CaptureRazorpayPaymentAsync(
                        orderId,
                        paymentId,
                        ct);

                    if (captured is not null && !alreadyCaptured)
                    {
                        await BroadcastCapturedPaymentAsync(captured, driver, ct);
                    }

                    return Ok(new
                    {
                        received = true,
                        eventType,
                        orderId,
                        paymentId,
                        settled = captured is not null,
                        alreadyCaptured
                    });
                }
            }
        }

        return Ok(new { received = true, eventType });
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

    private async Task BroadcastCapturedPaymentAsync(
        PaymentTransaction txn,
        DriverProfile? driver,
        CancellationToken ct)
    {
        await hubContext.Clients.Group(RideHub.UserGroup(txn.RiderUserId)).SendAsync("TransactionCreated", txn, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("TransactionCreated", txn, ct);
        if (!string.IsNullOrWhiteSpace(txn.DriverUserId))
        {
            await hubContext.Clients.Group(RideHub.UserGroup(txn.DriverUserId)).SendAsync("TransactionCreated", txn, ct);
        }

        if (driver is not null)
        {
            await hubContext.Clients.Group(RideHub.UserGroup(driver.UserId)).SendAsync("DriverProfileUpdated", driver, ct);
            await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("DriverProfileUpdated", driver, ct);
        }
    }
}
