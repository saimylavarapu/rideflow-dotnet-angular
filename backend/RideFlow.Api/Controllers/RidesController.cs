using System.Security.Claims;
using System.Security.Cryptography;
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
public sealed class RidesController(
    IRoutingService routingService,
    IRideStoreService storeService,
    IHubContext<RideHub> hubContext) : ControllerBase
{
    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "searching", "enroute_pickup", "arrived", "in_trip", "completed", "cancelled"
    };

    [HttpPost("estimate")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(FareEstimateResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FareEstimateResponse>> Estimate(
        [FromBody] FareEstimateRequest request,
        CancellationToken ct)
    {
        var result = await routingService.CalculateEstimatesAsync(request, ct);
        if (result is null)
            return BadRequest(new { error = "Select two different valid locations for pickup and drop-off." });

        return Ok(result);
    }

    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<Ride>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<Ride>>> GetAll(CancellationToken ct)
    {
        var rides = await storeService.GetRidesAsync(ct);
        return Ok(rides);
    }

    [HttpGet("active")]
    [Authorize]
    [ProducesResponseType(typeof(CreateRideResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<CreateRideResponse>> GetActive(CancellationToken ct)
    {
        var active = await storeService.GetActiveRideAsync(ct);
        if (active is null)
            return NoContent();

        var customStart = active.PickupLat.HasValue && active.PickupLng.HasValue
            ? new MapPoint(active.PickupLat.Value, active.PickupLng.Value)
            : null;
        var customEnd = active.DropoffLat.HasValue && active.DropoffLng.HasValue
            ? new MapPoint(active.DropoffLat.Value, active.DropoffLng.Value)
            : null;

        var route = await routingService.FindShortestRouteAsync(active.PickupId, active.DropoffId, customStart, customEnd, ct);
        if (route is null)
            return NoContent();

        var approach = await routingService.BuildApproachRouteAsync(active.PickupId, active.DropoffId, customStart, ct);
        return Ok(new CreateRideResponse(active, route, approach));
    }

    [HttpPost]
    [Authorize]
    [ProducesResponseType(typeof(CreateRideResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CreateRideResponse>> Create(
        [FromBody] CreateRideRequest request,
        CancellationToken ct)
    {
        var estimate = await routingService.CalculateEstimatesAsync(
            new FareEstimateRequest(
                request.PickupId,
                request.DropoffId,
                request.Surge,
                request.PromoCode,
                request.PickupLat,
                request.PickupLng,
                request.PickupName,
                request.DropoffLat,
                request.DropoffLng,
                request.DropoffName),
            ct);

        if (estimate is null)
            return BadRequest(new { error = "Pickup and drop-off must be two different valid locations." });

        var pickupHub = routingService.GetLandmark(request.PickupId);
        var dropoffHub = routingService.GetLandmark(request.DropoffId);
        var pickupLat = request.PickupLat ?? pickupHub?.Lat;
        var pickupLng = request.PickupLng ?? pickupHub?.Lng;
        var dropoffLat = request.DropoffLat ?? dropoffHub?.Lat;
        var dropoffLng = request.DropoffLng ?? dropoffHub?.Lng;
        var pickupName = !string.IsNullOrWhiteSpace(request.PickupName)
            ? request.PickupName.Trim()
            : pickupHub?.Name ?? "Pinned Pickup";
        var dropoffName = !string.IsNullOrWhiteSpace(request.DropoffName)
            ? request.DropoffName.Trim()
            : dropoffHub?.Name ?? "Pinned Drop-off";

        var tierEstimate = estimate.Estimates.FirstOrDefault(e =>
            e.TierId.Equals(request.TierId, StringComparison.OrdinalIgnoreCase)) ?? estimate.Estimates[2];

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "user-rider-demo";
        var isDriverRole = User.IsInRole("Driver");
        var partnerControlled = request.DriverControlled && isDriverRole;

        DriverSummary assignedDriver;
        string? driverUserId = null;
        if (partnerControlled)
        {
            var dp = await storeService.GetDriverProfileAsync(userId, ct);
            driverUserId = dp.UserId;
            assignedDriver = new DriverSummary(dp.Name, dp.Rating, 1850, dp.Vehicle, dp.Plate);
        }
        else
        {
            assignedDriver = routingService.PickDriverForTier(tierEstimate.TierId);
        }

        var ride = new Ride
        {
            Id = $"RF-{RandomNumberGenerator.GetInt32(1000, 10000)}",
            RiderUserId = userId,
            DriverUserId = driverUserId,
            Otp = RandomNumberGenerator.GetInt32(1000, 10000).ToString(),
            PickupId = request.PickupId,
            PickupName = pickupName,
            PickupLat = pickupLat,
            PickupLng = pickupLng,
            DropoffId = request.DropoffId,
            DropoffName = dropoffName,
            DropoffLat = dropoffLat,
            DropoffLng = dropoffLng,
            TierId = tierEstimate.TierId,
            TierName = tierEstimate.Name,
            DistanceKm = estimate.Route.DistanceKm,
            DurationMin = tierEstimate.DurationMin,
            RawFare = tierEstimate.RawFare,
            Discount = tierEstimate.Discount,
            Fare = tierEstimate.FinalFare,
            PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "UPI" : request.PaymentMethod.Trim(),
            Status = "searching",
            DriverName = assignedDriver.Name,
            DriverRating = assignedDriver.Rating,
            DriverVehicle = assignedDriver.Vehicle,
            DriverPlate = assignedDriver.Plate,
            DriverControlled = partnerControlled,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        await storeService.AddRideAsync(ride, ct);
        var customPickup = pickupLat.HasValue && pickupLng.HasValue
            ? new MapPoint(pickupLat.Value, pickupLng.Value)
            : null;
        var approach = await routingService.BuildApproachRouteAsync(request.PickupId, request.DropoffId, customPickup, ct);
        var payload = new CreateRideResponse(ride, estimate.Route, approach);

        await hubContext.Clients.All.SendAsync("RideCreated", payload, ct);

        return CreatedAtAction(nameof(GetAll), new { id = ride.Id }, payload);
    }

    [HttpPatch("{id}/status")]
    [Authorize]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RideMutationResponse>> UpdateStatus(
        string id,
        [FromBody] UpdateRideStatusRequest request,
        CancellationToken ct)
    {
        if (!AllowedStatuses.Contains(request.Status))
            return BadRequest(new { error = $"Unsupported status '{request.Status}'." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var driverUserId = User.IsInRole("Driver") ? userId : null;
        var fromDriver = request.FromDriver && User.IsInRole("Driver");

        var (ride, profile, txn) = await storeService.UpdateRideAsync(id, driverUserId, async (r, dp, settings) =>
        {
            var previousStatus = r.Status;
            if (fromDriver && !r.DriverControlled)
            {
                r.DriverControlled = true;
                r.DriverUserId = dp.UserId;
                r.DriverName = dp.Name;
                r.DriverRating = dp.Rating;
                r.DriverVehicle = dp.Vehicle;
                r.DriverPlate = dp.Plate;
            }

            r.Status = request.Status.ToLowerInvariant();
            if (r.Status == "cancelled")
            {
                r.Fare = 0;
                return null;
            }

            if (previousStatus != "completed" && r.Status == "completed")
            {
                return await storeService.RecordRidePaymentAsync(r, dp, settings.CommissionPercent, ct);
            }

            return null;
        }, ct);

        if (ride is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        var response = new RideMutationResponse(ride, profile, txn);
        await hubContext.Clients.All.SendAsync("RideUpdated", response, ct);
        if (txn is not null)
        {
            await hubContext.Clients.All.SendAsync("TransactionCreated", txn, ct);
        }

        return Ok(response);
    }

    [HttpPost("{id}/verify-otp")]
    [Authorize(Roles = "Driver")]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RideMutationResponse>> VerifyOtp(
        string id,
        [FromBody] VerifyOtpRequest request,
        CancellationToken ct)
    {
        var existing = await storeService.GetRideByIdAsync(id, ct);
        if (existing is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        if (!string.Equals(existing.Otp, request.Otp.Trim(), StringComparison.Ordinal))
            return BadRequest(new { error = $"Incorrect PIN. Ask rider for {existing.Otp}." });

        var driverUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var (ride, profile, _) = await storeService.UpdateRideAsync(id, driverUserId, (r, dp, _) =>
        {
            if (!r.DriverControlled)
            {
                r.DriverControlled = true;
                r.DriverUserId = dp.UserId;
                r.DriverName = dp.Name;
                r.DriverRating = dp.Rating;
                r.DriverVehicle = dp.Vehicle;
                r.DriverPlate = dp.Plate;
            }
            r.Status = "in_trip";
            return Task.FromResult<PaymentTransaction?>(null);
        }, ct);

        var response = new RideMutationResponse(ride!, profile);
        await hubContext.Clients.All.SendAsync("RideUpdated", response, ct);
        return Ok(response);
    }

    [HttpPost("{id}/rate")]
    [Authorize]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RideMutationResponse>> RateRide(
        string id,
        [FromBody] RateRideRequest request,
        CancellationToken ct)
    {
        var (ride, profile, txn) = await storeService.UpdateRideAsync(id, null, async (r, dp, _) =>
        {
            r.Rating = request.Rating;
            r.Tip = request.Tip;
            return await storeService.ApplyTipToTransactionAsync(r.Id, request.Tip, dp, ct);
        }, ct);

        if (ride is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        var response = new RideMutationResponse(ride, profile, txn);
        await hubContext.Clients.All.SendAsync("RideUpdated", response, ct);
        return Ok(response);
    }
}
