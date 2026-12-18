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
        if (IsOutsideTuni(request.PickupId, request.PickupLat, request.PickupLng) ||
            IsOutsideTuni(request.DropoffId, request.DropoffLat, request.DropoffLng))
        {
            return BadRequest(new { error = $"Service is currently available only inside Tuni town (within {routingService.ServiceRadiusKm:0.#} km of Tuni Center)." });
        }

        var result = await routingService.CalculateEstimatesAsync(request, ct);
        if (result is null)
            return BadRequest(new { error = "Select two different valid locations inside Tuni for pickup and drop-off." });

        return Ok(result);
    }

    [HttpGet]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<Ride>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<Ride>>> GetAll(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Rider";
        var rides = await storeService.GetRidesForUserAsync(userId, role, ct);
        return Ok(rides);
    }

    [HttpGet("active")]
    [Authorize]
    [ProducesResponseType(typeof(CreateRideResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<CreateRideResponse>> GetActive(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Rider";

        var active = await storeService.GetActiveRideForUserAsync(userId, role, ct);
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
        if (IsOutsideTuni(request.PickupId, request.PickupLat, request.PickupLng) ||
            IsOutsideTuni(request.DropoffId, request.DropoffLat, request.DropoffLng))
        {
            return BadRequest(new { error = $"Service is currently available only inside Tuni town (within {routingService.ServiceRadiusKm:0.#} km of Tuni Center)." });
        }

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
            return BadRequest(new { error = "Pickup and drop-off must be two different valid locations inside Tuni." });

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

        var now = DateTimeOffset.UtcNow;
        var ride = new Ride
        {
            Id = $"RF-{RandomNumberGenerator.GetInt32(1000, 10000)}",
            RiderUserId = userId,
            DriverUserId = driverUserId,
            Otp = RandomNumberGenerator.GetInt32(1000, 10000).ToString(),
            OtpAttempts = 0,
            OtpExpiresAt = now.AddMinutes(15),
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
            CreatedAt = now,
        };

        await storeService.AddRideAsync(ride, ct);
        var customPickup = pickupLat.HasValue && pickupLng.HasValue
            ? new MapPoint(pickupLat.Value, pickupLng.Value)
            : null;
        var approach = await routingService.BuildApproachRouteAsync(request.PickupId, request.DropoffId, customPickup, ct);

        var riderPayload = new CreateRideResponse(ride, estimate.Route, approach);
        var driverPayload = new CreateRideResponse(ride.WithMaskedOtp(), estimate.Route, approach);

        // Scoped SignalR notifications: Rider gets real OTP; Drivers get masked OTP; Admin sees overview
        await hubContext.Clients.Group(RideHub.UserGroup(ride.RiderUserId)).SendAsync("RideCreated", riderPayload, ct);
        await hubContext.Clients.Group(RideHub.DriverRoleGroup).SendAsync("RideCreated", driverPayload, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("RideCreated", riderPayload, ct);

        return CreatedAtAction(nameof(GetAll), new { id = ride.Id }, isDriverRole ? driverPayload : riderPayload);
    }

    [HttpPatch("{id}/status")]
    [Authorize]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RideMutationResponse>> UpdateStatus(
        string id,
        [FromBody] UpdateRideStatusRequest request,
        CancellationToken ct)
    {
        if (!AllowedStatuses.Contains(request.Status))
            return BadRequest(new { error = $"Unsupported status '{request.Status}'." });

        var existing = await storeService.GetRideByIdAsync(id, ct);
        if (existing is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var isAdmin = User.IsInRole("Admin");
        var isDriver = User.IsInRole("Driver");
        var isRiderOwner = existing.RiderUserId == userId;
        var isAssignedDriver = isDriver && existing.DriverUserId == userId;
        var canDriverClaimSearching = isDriver && existing.Status == "searching" && string.IsNullOrEmpty(existing.DriverUserId);

        if (!isAdmin && !isRiderOwner && !isAssignedDriver && !canDriverClaimSearching)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "You are not authorized to modify this ride." });

        var driverUserId = isDriver ? userId : existing.DriverUserId;
        var fromDriver = request.FromDriver && isDriver;

        var (ride, profile, txn) = await storeService.UpdateRideAsync(id, driverUserId, async (r, dp, settings) =>
        {
            var previousStatus = r.Status;
            if (fromDriver && (!r.DriverControlled || string.IsNullOrEmpty(r.DriverUserId)))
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

        await BroadcastRideMutationAsync(ride, profile, txn, ct);

        var callerRide = isDriver && !isAdmin ? ride.WithMaskedOtp() : ride;
        return Ok(new RideMutationResponse(callerRide, profile, txn));
    }

    [HttpPost("{id}/verify-otp")]
    [Authorize(Roles = "Driver")]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<RideMutationResponse>> VerifyOtp(
        string id,
        [FromBody] VerifyOtpRequest request,
        CancellationToken ct)
    {
        var existing = await storeService.GetRideByIdAsync(id, ct);
        if (existing is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        var driverUserId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        if (!string.IsNullOrEmpty(existing.DriverUserId) && existing.DriverUserId != driverUserId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "This ride is assigned to another driver." });

        if (existing.OtpAttempts >= Ride.MaxOtpAttempts)
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = "Too many incorrect PIN attempts. Ask the rider to cancel and rebook." });

        if (existing.OtpExpiresAt.HasValue && existing.OtpExpiresAt.Value < DateTimeOffset.UtcNow)
            return BadRequest(new { error = "Ride PIN has expired. Please request a new ride." });

        if (!string.Equals(existing.Otp, request.Otp.Trim(), StringComparison.Ordinal))
        {
            var (updatedWrong, _, _) = await storeService.UpdateRideAsync(id, driverUserId, (r, _, _) =>
            {
                r.OtpAttempts += 1;
                return Task.FromResult<PaymentTransaction?>(null);
            }, ct);

            var remaining = Math.Max(0, Ride.MaxOtpAttempts - (updatedWrong?.OtpAttempts ?? Ride.MaxOtpAttempts));
            if (remaining == 0)
            {
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    new { error = "Too many incorrect PIN attempts. PIN verification locked." });
            }

            return BadRequest(new { error = $"Incorrect PIN. {remaining} attempt{(remaining == 1 ? "" : "s")} remaining." });
        }

        var (ride, profile, _) = await storeService.UpdateRideAsync(id, driverUserId, (r, dp, _) =>
        {
            if (!r.DriverControlled || string.IsNullOrEmpty(r.DriverUserId))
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

        await BroadcastRideMutationAsync(ride!, profile, null, ct);
        return Ok(new RideMutationResponse(ride!.WithMaskedOtp(), profile));
    }

    [HttpPost("{id}/rate")]
    [Authorize]
    [ProducesResponseType(typeof(RideMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RideMutationResponse>> RateRide(
        string id,
        [FromBody] RateRideRequest request,
        CancellationToken ct)
    {
        var existing = await storeService.GetRideByIdAsync(id, ct);
        if (existing is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        if (!User.IsInRole("Admin") && existing.RiderUserId != userId)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Only the rider who booked this trip can rate or tip." });

        var (ride, profile, txn) = await storeService.UpdateRideAsync(id, existing.DriverUserId, async (r, dp, _) =>
        {
            r.Rating = request.Rating;
            r.Tip = request.Tip;
            return await storeService.ApplyTipToTransactionAsync(r.Id, request.Tip, dp, ct);
        }, ct);

        if (ride is null)
            return NotFound(new { error = $"Ride '{id}' was not found." });

        await BroadcastRideMutationAsync(ride, profile, txn, ct);
        return Ok(new RideMutationResponse(ride, profile, txn));
    }

    private async Task BroadcastRideMutationAsync(
        Ride ride,
        DriverProfile profile,
        PaymentTransaction? txn,
        CancellationToken ct)
    {
        var riderResponse = new RideMutationResponse(ride, profile, txn);
        var driverResponse = new RideMutationResponse(ride.WithMaskedOtp(), profile, txn);

        await hubContext.Clients.Group(RideHub.UserGroup(ride.RiderUserId)).SendAsync("RideUpdated", riderResponse, ct);
        await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("RideUpdated", riderResponse, ct);

        if (!string.IsNullOrWhiteSpace(ride.DriverUserId))
        {
            await hubContext.Clients.Group(RideHub.UserGroup(ride.DriverUserId)).SendAsync("RideUpdated", driverResponse, ct);
        }
        else
        {
            await hubContext.Clients.Group(RideHub.DriverRoleGroup).SendAsync("RideUpdated", driverResponse, ct);
        }

        if (txn is not null)
        {
            await hubContext.Clients.Group(RideHub.UserGroup(ride.RiderUserId)).SendAsync("TransactionCreated", txn, ct);
            await hubContext.Clients.Group(RideHub.AdminRoleGroup).SendAsync("TransactionCreated", txn, ct);
            if (!string.IsNullOrWhiteSpace(txn.DriverUserId))
            {
                await hubContext.Clients.Group(RideHub.UserGroup(txn.DriverUserId)).SendAsync("TransactionCreated", txn, ct);
            }
        }
    }

    private bool IsOutsideTuni(string landmarkId, double? lat, double? lng)
    {
        if (lat.HasValue && lng.HasValue)
            return !routingService.IsInsideServiceArea(new MapPoint(lat.Value, lng.Value));

        var hub = routingService.GetLandmark(landmarkId);
        return hub is not null && !routingService.IsInsideServiceArea(new MapPoint(hub.Lat, hub.Lng));
    }
}
