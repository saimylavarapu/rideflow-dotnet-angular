using System.Net;
using System.Net.Http.Json;
using RideFlow.Api.Dtos;
using RideFlow.Api.Models;
using Xunit;

namespace RideFlow.Api.Tests;

public sealed class AdminAndPaymentsTests
{
    [Fact]
    public async Task LiveCommissionSplit_UpiCredit_Tip_CashDebit_Withdraw_And_Refund_WorkEndToEnd()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, driverAuth) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        var (admin, _) = await factory.CreateAuthenticatedClientAsync("admin@rideflow.in", "Admin@123");
        using var _1 = rider;
        using var _2 = driver;
        using var _3 = admin;

        var initialDriver = await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile");
        Assert.NotNull(initialDriver);

        // 1. Admin changes live commission percentage from 18% to 25%
        var commResp = await admin.PatchAsJsonAsync(
            "/api/admin/settings/commission",
            new UpdateCommissionRequest(25m));
        Assert.Equal(HttpStatusCode.OK, commResp.StatusCode);
        var settings = await commResp.Content.ReadFromJsonAsync<PlatformSetting>();
        Assert.Equal(25m, settings!.CommissionPercent);

        // 2. UPI ride completed -> Pending Payment until Razorpay Checkout HMAC confirms capture
        var upiCreate = await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_railway",
            DropoffId: "raja_ground",
            TierId: "go",
            PaymentMethod: "UPI",
            PromoCode: "WELCOME20"));
        var upiRide = (await upiCreate.Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;
        Assert.True(upiRide.Fare > 0);

        await driver.PatchAsJsonAsync($"/api/rides/{upiRide.Id}/status", new UpdateRideStatusRequest("enroute_pickup", FromDriver: true));
        var upiCompleteResp = await driver.PatchAsJsonAsync(
            $"/api/rides/{upiRide.Id}/status",
            new UpdateRideStatusRequest("completed", FromDriver: true));
        Assert.Equal(HttpStatusCode.OK, upiCompleteResp.StatusCode);

        var upiCompleted = (await upiCompleteResp.Content.ReadFromJsonAsync<RideMutationResponse>())!;
        Assert.NotNull(upiCompleted.Transaction);
        var expectedUpiCommission = Math.Round(upiRide.Fare * 25m / 100m, 0, MidpointRounding.AwayFromZero);
        var expectedUpiDriverShare = upiRide.Fare - expectedUpiCommission;

        Assert.Equal("Pending Payment", upiCompleted.Transaction.Status);
        Assert.Equal(0m, upiCompleted.Transaction.DriverWalletDelta);
        Assert.Equal(25m, upiCompleted.Transaction.CommissionPercent);
        Assert.Equal(expectedUpiCommission, upiCompleted.Transaction.PlatformCommission);
        Assert.Equal(expectedUpiDriverShare, upiCompleted.Transaction.DriverShare);

        // Rider completes Razorpay UPI checkout -> cryptographically verified -> Driver wallet credited!
        var orderResp = await rider.PostAsJsonAsync("/api/payments/razorpay/create-order", new CreateRazorpayOrderRequest(upiRide.Id));
        Assert.Equal(HttpStatusCode.OK, orderResp.StatusCode);
        var order = (await orderResp.Content.ReadFromJsonAsync<RazorpayOrderResponse>())!;
        Assert.Equal((long)(upiRide.Fare * 100m), order.AmountPaise);

        var verifyResp = await rider.PostAsJsonAsync("/api/payments/razorpay/verify", new VerifyRazorpayPaymentRequest(
            upiRide.Id,
            order.OrderId,
            order.SandboxPaymentId!,
            order.SandboxSignature!));
        Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);
        var verified = (await verifyResp.Content.ReadFromJsonAsync<RazorpayVerifyResponse>())!;
        Assert.Equal("Paid", verified.Transaction.Status);
        Assert.True(verified.Transaction.GatewaySignatureVerified);
        Assert.Equal(expectedUpiDriverShare, verified.Transaction.DriverWalletDelta);

        // Rider tips ₹20 -> 100% goes to Driver wallet
        var tipResp = await rider.PostAsJsonAsync($"/api/rides/{upiRide.Id}/rate", new RateRideRequest(5, 20m));
        Assert.Equal(HttpStatusCode.OK, tipResp.StatusCode);
        var afterTip = (await tipResp.Content.ReadFromJsonAsync<RideMutationResponse>())!;
        Assert.Equal(20m, afterTip.Transaction!.TipAmount);
        Assert.Equal(expectedUpiDriverShare + 20m, afterTip.Transaction.DriverWalletDelta);
        Assert.Equal(initialDriver.WalletBalance + expectedUpiDriverShare + 20m, afterTip.DriverProfile.WalletBalance);

        // 3. Cash ride completed -> Driver kept cash; platform commission is DEBITED from wallet
        var cashCreate = await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_bus_stand",
            DropoffId: "pedda_veedhi",
            TierId: "premier",
            PaymentMethod: "Cash"));
        var cashRide = (await cashCreate.Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        await driver.PatchAsJsonAsync($"/api/rides/{cashRide.Id}/status", new UpdateRideStatusRequest("enroute_pickup", FromDriver: true));
        var cashCompleteResp = await driver.PatchAsJsonAsync(
            $"/api/rides/{cashRide.Id}/status",
            new UpdateRideStatusRequest("completed", FromDriver: true));
        var cashCompleted = (await cashCompleteResp.Content.ReadFromJsonAsync<RideMutationResponse>())!;

        var expectedCashCommission = Math.Round(cashRide.Fare * 25m / 100m, 0, MidpointRounding.AwayFromZero);
        Assert.Equal(expectedCashCommission, cashCompleted.Transaction!.PlatformCommission);
        Assert.Equal(-expectedCashCommission, cashCompleted.Transaction.DriverWalletDelta);
        Assert.Equal(
            afterTip.DriverProfile.WalletBalance - expectedCashCommission,
            cashCompleted.DriverProfile.WalletBalance);

        // 4. Driver withdraws positive wallet balance to UPI
        var balanceBeforeWithdraw = cashCompleted.DriverProfile.WalletBalance;
        Assert.True(balanceBeforeWithdraw > 0);
        var withdrawResp = await driver.PostAsync("/api/payments/driver/withdraw", null);
        Assert.Equal(HttpStatusCode.OK, withdrawResp.StatusCode);
        var withdrawn = (await withdrawResp.Content.ReadFromJsonAsync<WithdrawResponse>())!;
        Assert.Equal(balanceBeforeWithdraw, withdrawn.Payout.Amount);
        Assert.Equal("Settled", withdrawn.Payout.Status);
        Assert.Equal(0m, withdrawn.DriverProfile.WalletBalance);

        // 5. Admin refunds the captured UPI transaction -> populates GatewayRefundId and reverses wallet
        var refundResp = await admin.PostAsync($"/api/admin/transactions/{upiCompleted.Transaction.Id}/refund", null);
        Assert.Equal(HttpStatusCode.OK, refundResp.StatusCode);
        var refundedTxn = (await refundResp.Content.ReadFromJsonAsync<PaymentTransaction>())!;
        Assert.Equal("Refunded", refundedTxn.Status);
        Assert.StartsWith("rfnd_", refundedTxn.GatewayRefundId);

        // Second refund attempt returns 400 Bad Request
        var doubleRefund = await admin.PostAsync($"/api/admin/transactions/{upiCompleted.Transaction.Id}/refund", null);
        Assert.Equal(HttpStatusCode.BadRequest, doubleRefund.StatusCode);

        // 6. Verify Admin overview includes updated metrics and settled payout
        var overview = await admin.GetFromJsonAsync<AdminOverviewResponse>("/api/admin/overview");
        Assert.NotNull(overview);
        Assert.Equal(25m, overview.Metrics.CommissionPercent);
        Assert.Contains(overview.Payouts, p => p.Id == withdrawn.Payout.Id && p.DriverUserId == driverAuth.User.Id);
    }

    [Fact]
    public async Task DriverModeration_And_UrgentSosSupportTickets_WorkEndToEnd()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, driverAuth) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        var (admin, _) = await factory.CreateAuthenticatedClientAsync("admin@rideflow.in", "Admin@123");
        using var _1 = rider;
        using var _2 = driver;
        using var _3 = admin;

        // 1. Admin suspends driver -> Driver is forced offline and blocked (403) from going online
        var suspendResp = await admin.PatchAsJsonAsync(
            $"/api/admin/drivers/{driverAuth.User.Id}/status",
            new UpdateDriverAccountStatusRequest("Suspended"));
        Assert.Equal(HttpStatusCode.OK, suspendResp.StatusCode);
        var suspended = (await suspendResp.Content.ReadFromJsonAsync<DriverProfile>())!;
        Assert.Equal("Suspended", suspended.AccountStatus);
        Assert.False(suspended.Online);

        var blockedOnline = await driver.PatchAsJsonAsync("/api/driver/status", new UpdateDriverStatusRequest(true));
        Assert.Equal(HttpStatusCode.Forbidden, blockedOnline.StatusCode);

        // Admin re-approves driver -> Driver can go online again (200)
        var approveResp = await admin.PatchAsJsonAsync(
            $"/api/admin/drivers/{driverAuth.User.Id}/status",
            new UpdateDriverAccountStatusRequest("Approved"));
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);

        var okOnline = await driver.PatchAsJsonAsync("/api/driver/status", new UpdateDriverStatusRequest(true));
        Assert.Equal(HttpStatusCode.OK, okOnline.StatusCode);

        // 2. Rider submits Urgent SOS ticket -> Admin resolves with note -> Rider sees resolution
        var ticketResp = await rider.PostAsJsonAsync("/api/support/tickets", new CreateTicketRequest(
            RideId: "RF-8410",
            Category: "Safety / SOS",
            Subject: "Driver took unexpected detour",
            Description: "Need immediate callback from the 24x7 Safety Desk."));
        Assert.Equal(HttpStatusCode.Created, ticketResp.StatusCode);
        var createdTicket = (await ticketResp.Content.ReadFromJsonAsync<SupportTicket>())!;
        Assert.Equal("Urgent", createdTicket.Priority);
        Assert.Equal("Open", createdTicket.Status);

        var resolveResp = await admin.PatchAsJsonAsync(
            $"/api/admin/tickets/{createdTicket.Id}",
            new UpdateTicketRequest("Resolved", "Safety Desk contacted rider and verified safe drop-off."));
        Assert.Equal(HttpStatusCode.OK, resolveResp.StatusCode);

        var myTickets = await rider.GetFromJsonAsync<List<SupportTicket>>("/api/support/tickets/my");
        Assert.NotNull(myTickets);
        var resolved = Assert.Single(myTickets, t => t.Id == createdTicket.Id);
        Assert.Equal("Resolved", resolved.Status);
        Assert.Equal("Safety Desk contacted rider and verified safe drop-off.", resolved.AdminNote);
    }
}
