using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RideFlow.Api.Dtos;
using RideFlow.Api.Models;
using RideFlow.Api.Services;
using Xunit;

namespace RideFlow.Api.Tests;

public sealed class RazorpayPaymentsTests
{
    [Fact]
    public async Task CreateOrder_EnforcesRiderOwnership_AndRejectsCashRides()
    {
        using var factory = new RideFlowWebFactory();

        var (riderA, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (riderB, _) = await factory.RegisterAndAuthenticateAsync(
            "Meera Devi",
            $"meera.{Guid.NewGuid():N}@rideflow.in",
            "Rider@123",
            "Rider");
        using var _1 = riderA;
        using var _2 = riderB;

        var upiRide = (await (await riderA.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_railway",
            DropoffId: "tuni_bus_stand",
            TierId: "go",
            PaymentMethod: "UPI"))).Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        // Rider B must NOT be allowed to create a Razorpay order for Rider A's ride
        var hijackOrder = await riderB.PostAsJsonAsync(
            "/api/payments/razorpay/create-order",
            new CreateRazorpayOrderRequest(upiRide.Id));
        Assert.Equal(HttpStatusCode.Forbidden, hijackOrder.StatusCode);

        // Rider A gets a valid Razorpay order in paise
        var okOrderResp = await riderA.PostAsJsonAsync(
            "/api/payments/razorpay/create-order",
            new CreateRazorpayOrderRequest(upiRide.Id));
        Assert.Equal(HttpStatusCode.OK, okOrderResp.StatusCode);
        var order = (await okOrderResp.Content.ReadFromJsonAsync<RazorpayOrderResponse>())!;
        Assert.StartsWith("order_", order.OrderId);
        Assert.Equal("INR", order.Currency);
        Assert.Equal((long)(upiRide.Fare * 100m), order.AmountPaise);
        Assert.Equal("sandbox", order.Mode);

        // Cash rides cannot create Razorpay checkout orders
        var cashRide = (await (await riderA.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_hospital",
            DropoffId: "pedda_veedhi",
            TierId: "auto",
            PaymentMethod: "Cash"))).Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        var cashOrder = await riderA.PostAsJsonAsync(
            "/api/payments/razorpay/create-order",
            new CreateRazorpayOrderRequest(cashRide.Id));
        Assert.Equal(HttpStatusCode.BadRequest, cashOrder.StatusCode);
    }

    [Fact]
    public async Task VerifyCheckout_RejectsTamperedHmacSignature_AndIsIdempotentOnValidSignature()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, _) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        using var _1 = rider;
        using var _2 = driver;

        var initialWallet = (await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile"))!.WalletBalance;

        var ride = (await (await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_railway",
            DropoffId: "pedda_veedhi",
            TierId: "premier",
            PaymentMethod: "Card"))).Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        await driver.PatchAsJsonAsync($"/api/rides/{ride.Id}/status", new UpdateRideStatusRequest("completed", FromDriver: true));

        var order = (await (await rider.PostAsJsonAsync(
            "/api/payments/razorpay/create-order",
            new CreateRazorpayOrderRequest(ride.Id))).Content.ReadFromJsonAsync<RazorpayOrderResponse>())!;

        // 1. Tampered HMAC signature -> 400 Bad Request, wallet MUST remain untouched
        var badVerify = await rider.PostAsJsonAsync("/api/payments/razorpay/verify", new VerifyRazorpayPaymentRequest(
            ride.Id,
            order.OrderId,
            order.SandboxPaymentId!,
            "000000000000000000000000000000000000000000000000000000000000dead"));
        Assert.Equal(HttpStatusCode.BadRequest, badVerify.StatusCode);

        var walletAfterBad = (await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile"))!.WalletBalance;
        Assert.Equal(initialWallet, walletAfterBad);

        // 2. Valid HMAC-SHA256 signature -> 200 OK, Paid, Driver wallet credited once
        var goodVerify = await rider.PostAsJsonAsync("/api/payments/razorpay/verify", new VerifyRazorpayPaymentRequest(
            ride.Id,
            order.OrderId,
            order.SandboxPaymentId!,
            order.SandboxSignature!));
        Assert.Equal(HttpStatusCode.OK, goodVerify.StatusCode);

        var firstCapture = (await goodVerify.Content.ReadFromJsonAsync<RazorpayVerifyResponse>())!;
        Assert.False(firstCapture.AlreadyCaptured);
        Assert.Equal("Paid", firstCapture.Transaction.Status);
        Assert.True(firstCapture.Transaction.GatewaySignatureVerified);
        Assert.Equal(order.SandboxPaymentId, firstCapture.Transaction.GatewayPaymentId);

        var expectedWalletAfterCapture = initialWallet + firstCapture.Transaction.DriverShare;
        Assert.Equal(expectedWalletAfterCapture, firstCapture.DriverProfile!.WalletBalance);

        // 3. Replaying Verify a second time MUST be idempotent (no double wallet credit)
        var duplicateVerify = await rider.PostAsJsonAsync("/api/payments/razorpay/verify", new VerifyRazorpayPaymentRequest(
            ride.Id,
            order.OrderId,
            order.SandboxPaymentId!,
            order.SandboxSignature!));
        Assert.Equal(HttpStatusCode.OK, duplicateVerify.StatusCode);

        var secondCapture = (await duplicateVerify.Content.ReadFromJsonAsync<RazorpayVerifyResponse>())!;
        Assert.True(secondCapture.AlreadyCaptured);
        Assert.Equal(expectedWalletAfterCapture, secondCapture.DriverProfile!.WalletBalance);
    }

    [Fact]
    public async Task Webhook_RejectsInvalidSignature_AndSettlesPendingOrderIdempotently()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, _) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        using var anonClient = factory.CreateClient();
        using var _1 = rider;
        using var _2 = driver;

        var initialWallet = (await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile"))!.WalletBalance;

        var ride = (await (await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_bus_stand",
            DropoffId: "raja_ground",
            TierId: "go",
            PaymentMethod: "UPI"))).Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        var completed = (await (await driver.PatchAsJsonAsync(
            $"/api/rides/{ride.Id}/status",
            new UpdateRideStatusRequest("completed", FromDriver: true))).Content.ReadFromJsonAsync<RideMutationResponse>())!;
        Assert.Equal("Pending Payment", completed.Transaction!.Status);

        var order = (await (await rider.PostAsJsonAsync(
            "/api/payments/razorpay/create-order",
            new CreateRazorpayOrderRequest(ride.Id))).Content.ReadFromJsonAsync<RazorpayOrderResponse>())!;

        var webhookBody = JsonSerializer.Serialize(new
        {
            @event = "payment.captured",
            payload = new
            {
                payment = new
                {
                    entity = new
                    {
                        id = "pay_webhook_998877",
                        order_id = order.OrderId,
                        amount = order.AmountPaise,
                        currency = "INR",
                        status = "captured"
                    }
                }
            }
        });

        // 1. Invalid X-Razorpay-Signature -> 401 Unauthorized
        using (var badReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/razorpay/webhook"))
        {
            badReq.Content = new StringContent(webhookBody, Encoding.UTF8, "application/json");
            badReq.Headers.Add("X-Razorpay-Signature", "invalid-signature");
            var badResp = await anonClient.SendAsync(badReq);
            Assert.Equal(HttpStatusCode.Unauthorized, badResp.StatusCode);
        }

        // 2. Compute authentic HMAC-SHA256 webhook signature -> 200 OK & wallet credited once
        var gateway = factory.Services.GetRequiredService<IRazorpayGatewayService>();
        var validSig = gateway.ComputeWebhookSignature(webhookBody);

        using (var goodReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/razorpay/webhook"))
        {
            goodReq.Content = new StringContent(webhookBody, Encoding.UTF8, "application/json");
            goodReq.Headers.Add("X-Razorpay-Signature", validSig);
            var goodResp = await anonClient.SendAsync(goodReq);
            Assert.Equal(HttpStatusCode.OK, goodResp.StatusCode);
        }

        var walletAfterHook = (await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile"))!.WalletBalance;
        Assert.Equal(initialWallet + completed.Transaction.DriverShare, walletAfterHook);

        // 3. Replaying the exact same webhook MUST NOT double-credit the driver wallet
        using (var replayReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments/razorpay/webhook"))
        {
            replayReq.Content = new StringContent(webhookBody, Encoding.UTF8, "application/json");
            replayReq.Headers.Add("X-Razorpay-Signature", validSig);
            var replayResp = await anonClient.SendAsync(replayReq);
            Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        }

        var walletAfterReplay = (await driver.GetFromJsonAsync<DriverProfile>("/api/driver/profile"))!.WalletBalance;
        Assert.Equal(walletAfterHook, walletAfterReplay);
    }

    [Fact]
    public async Task AdminRefund_RejectsPendingUnpaidTransaction()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, _) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        var (admin, _) = await factory.CreateAuthenticatedClientAsync("admin@rideflow.in", "Admin@123");
        using var _1 = rider;
        using var _2 = driver;
        using var _3 = admin;

        var ride = (await (await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_railway",
            DropoffId: "durgadas_st",
            TierId: "auto",
            PaymentMethod: "UPI"))).Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        var completed = (await (await driver.PatchAsJsonAsync(
            $"/api/rides/{ride.Id}/status",
            new UpdateRideStatusRequest("completed", FromDriver: true))).Content.ReadFromJsonAsync<RideMutationResponse>())!;
        Assert.Equal("Pending Payment", completed.Transaction!.Status);

        var refundPending = await admin.PostAsync($"/api/admin/transactions/{completed.Transaction.Id}/refund", null);
        Assert.Equal(HttpStatusCode.BadRequest, refundPending.StatusCode);
    }
}
