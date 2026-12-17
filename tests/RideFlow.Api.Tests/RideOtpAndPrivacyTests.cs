using System.Net;
using System.Net.Http.Json;
using RideFlow.Api.Dtos;
using RideFlow.Api.Models;
using Xunit;

namespace RideFlow.Api.Tests;

public sealed class RideOtpAndPrivacyTests
{
    [Fact]
    public async Task MultiUserPrivacy_IsolatesRidesAndBlocksCrossUserMutations()
    {
        using var factory = new RideFlowWebFactory();

        var (riderA, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (riderB, _) = await factory.RegisterAndAuthenticateAsync(
            "Karthik Menon",
            $"karthik.{Guid.NewGuid():N}@rideflow.in",
            "Rider@123",
            "Rider");
        var (driver, _) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");

        using var _1 = riderA;
        using var _2 = riderB;
        using var _3 = driver;

        // Rider A books a ride inside Tuni and receives the real 4-digit PIN
        var createResp = await riderA.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_railway",
            DropoffId: "raja_ground",
            TierId: "go",
            PaymentMethod: "UPI"));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        var created = await createResp.Content.ReadFromJsonAsync<CreateRideResponse>();
        Assert.NotNull(created);
        Assert.Matches(@"^\d{4}$", created.Ride.Otp);

        // Driver fetching active ride MUST see masked OTP ("••••"), never the real PIN
        var driverActiveResp = await driver.GetAsync("/api/rides/active");
        Assert.Equal(HttpStatusCode.OK, driverActiveResp.StatusCode);
        var driverActive = await driverActiveResp.Content.ReadFromJsonAsync<CreateRideResponse>();
        Assert.NotNull(driverActive);
        Assert.Equal(created.Ride.Id, driverActive.Ride.Id);
        Assert.Equal("••••", driverActive.Ride.Otp);

        // Rider B MUST NOT see Rider A's rides or payment history
        var riderBRides = await riderB.GetFromJsonAsync<List<Ride>>("/api/rides");
        Assert.NotNull(riderBRides);
        Assert.Empty(riderBRides);

        var riderBActive = await riderB.GetAsync("/api/rides/active");
        Assert.Equal(HttpStatusCode.NoContent, riderBActive.StatusCode);

        var riderBPayments = await riderB.GetFromJsonAsync<MyPaymentsResponse>("/api/payments/my");
        Assert.NotNull(riderBPayments);
        Assert.Empty(riderBPayments.Transactions);

        // Rider B MUST receive 403 Forbidden if attempting to cancel or rate Rider A's ride
        var hijackCancel = await riderB.PatchAsJsonAsync(
            $"/api/rides/{created.Ride.Id}/status",
            new UpdateRideStatusRequest("cancelled"));
        Assert.Equal(HttpStatusCode.Forbidden, hijackCancel.StatusCode);

        var hijackRate = await riderB.PostAsJsonAsync(
            $"/api/rides/{created.Ride.Id}/rate",
            new RateRideRequest(1, 0));
        Assert.Equal(HttpStatusCode.Forbidden, hijackRate.StatusCode);
    }

    [Fact]
    public async Task OtpVerification_MasksPinInErrors_LocksOutAfter5WrongAttempts_AndStartsTripOnValidPin()
    {
        using var factory = new RideFlowWebFactory();

        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driver, _) = await factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        using var _1 = rider;
        using var _2 = driver;

        // 1. Create Ride #1 inside Tuni to verify wrong-PIN error masking + 5-attempt lockout
        var createResp1 = await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_bus_stand",
            DropoffId: "pedda_veedhi",
            TierId: "auto",
            PaymentMethod: "UPI"));
        var ride1 = (await createResp1.Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;
        var wrongOtp = ride1.Otp == "0000" ? "9999" : "0000";

        // Driver accepts and arrives
        var acceptResp = await driver.PatchAsJsonAsync(
            $"/api/rides/{ride1.Id}/status",
            new UpdateRideStatusRequest("arrived", FromDriver: true));
        Assert.Equal(HttpStatusCode.OK, acceptResp.StatusCode);
        var acceptedPayload = await acceptResp.Content.ReadFromJsonAsync<RideMutationResponse>();
        Assert.Equal("••••", acceptedPayload!.Ride.Otp);

        // Attempts 1..4 -> 400 Bad Request, error body MUST NOT contain the real OTP
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var badPinResp = await driver.PostAsJsonAsync(
                $"/api/rides/{ride1.Id}/verify-otp",
                new VerifyOtpRequest(wrongOtp));
            Assert.Equal(HttpStatusCode.BadRequest, badPinResp.StatusCode);

            var body = await badPinResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain(ride1.Otp, body);
        }

        // Attempt 5 -> 429 Too Many Requests lockout
        var fifthResp = await driver.PostAsJsonAsync(
            $"/api/rides/{ride1.Id}/verify-otp",
            new VerifyOtpRequest(wrongOtp));
        Assert.Equal(HttpStatusCode.TooManyRequests, fifthResp.StatusCode);

        // Even the real PIN must now be rejected with 429 because verification is locked
        var afterLockResp = await driver.PostAsJsonAsync(
            $"/api/rides/{ride1.Id}/verify-otp",
            new VerifyOtpRequest(ride1.Otp));
        Assert.Equal(HttpStatusCode.TooManyRequests, afterLockResp.StatusCode);

        // Cancel locked ride before creating a fresh ride
        await rider.PatchAsJsonAsync($"/api/rides/{ride1.Id}/status", new UpdateRideStatusRequest("cancelled"));

        // 2. Create Ride #2 inside Tuni and verify exact PIN starts trip cleanly with masked OTP in driver response
        var createResp2 = await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "tuni_bypass",
            DropoffId: "samithi_office",
            TierId: "premier",
            PaymentMethod: "Card"));
        var ride2 = (await createResp2.Content.ReadFromJsonAsync<CreateRideResponse>())!.Ride;

        var okPinResp = await driver.PostAsJsonAsync(
            $"/api/rides/{ride2.Id}/verify-otp",
            new VerifyOtpRequest(ride2.Otp));
        Assert.Equal(HttpStatusCode.OK, okPinResp.StatusCode);

        var started = await okPinResp.Content.ReadFromJsonAsync<RideMutationResponse>();
        Assert.NotNull(started);
        Assert.Equal("in_trip", started.Ride.Status);
        Assert.Equal("••••", started.Ride.Otp);
    }

    [Fact]
    public async Task Geofence_RejectsLocationsOutsideTuni_AndAcceptsInsideTuni()
    {
        using var factory = new RideFlowWebFactory();
        var (rider, _) = await factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        using var _ = rider;

        // Outside Tuni (Visakhapatnam) -> 400 Bad Request with clear Tuni-only message
        var outsideEst = await rider.PostAsJsonAsync("/api/rides/estimate", new FareEstimateRequest(
            PickupId: "tuni_railway",
            DropoffId: "custom_vizag",
            DropoffLat: 17.6868,
            DropoffLng: 83.2185,
            DropoffName: "Visakhapatnam"));
        Assert.Equal(HttpStatusCode.BadRequest, outsideEst.StatusCode);
        var outsideBody = await outsideEst.Content.ReadAsStringAsync();
        Assert.Contains("only inside Tuni", outsideBody, StringComparison.OrdinalIgnoreCase);

        var outsideBook = await rider.PostAsJsonAsync("/api/rides", new CreateRideRequest(
            PickupId: "custom_blr",
            DropoffId: "tuni_railway",
            TierId: "go",
            PickupLat: 12.9716,
            PickupLng: 77.5946,
            PickupName: "Bengaluru"));
        Assert.Equal(HttpStatusCode.BadRequest, outsideBook.StatusCode);

        // Inside Tuni custom street pin -> 200 OK
        var insideEst = await rider.PostAsJsonAsync("/api/rides/estimate", new FareEstimateRequest(
            PickupId: "tuni_railway",
            DropoffId: "custom_tuni_pin",
            DropoffLat: 17.3545,
            DropoffLng: 82.5441,
            DropoffName: "Red Convent Road, Tuni"));
        Assert.Equal(HttpStatusCode.OK, insideEst.StatusCode);
    }
}
