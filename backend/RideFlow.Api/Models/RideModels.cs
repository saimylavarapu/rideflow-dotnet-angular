using System.ComponentModel.DataAnnotations;

namespace RideFlow.Api.Models;

public sealed class DriverProfile
{
    [Key]
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = "Arjun Nair";
    public string Vehicle { get; set; } = "Maruti Suzuki Dzire";
    public string Plate { get; set; } = "AP-05-RF-4821";
    public string UpiId { get; set; } = "arjun.nair@okhdfcbank";
    public double Rating { get; set; } = 4.92;
    public bool Online { get; set; } = true;
    public string AccountStatus { get; set; } = "Approved";
    public decimal EarningsToday { get; set; } = 1240;
    public decimal WalletBalance { get; set; } = 1240;
    public decimal TotalSettledPayouts { get; set; } = 4850;
    public int TripsToday { get; set; } = 7;
}

public sealed class Ride
{
    public const int MaxOtpAttempts = 5;

    [Key]
    public string Id { get; set; } = string.Empty;

    public string RiderUserId { get; set; } = string.Empty;
    public string? DriverUserId { get; set; }
    public string Otp { get; set; } = string.Empty;
    public int OtpAttempts { get; set; }
    public DateTimeOffset? OtpExpiresAt { get; set; }
    public string PickupId { get; set; } = string.Empty;
    public string PickupName { get; set; } = string.Empty;
    public double? PickupLat { get; set; }
    public double? PickupLng { get; set; }
    public string DropoffId { get; set; } = string.Empty;
    public string DropoffName { get; set; } = string.Empty;
    public double? DropoffLat { get; set; }
    public double? DropoffLng { get; set; }
    public string TierId { get; set; } = "go";
    public string TierName { get; set; } = "RideGo";
    public double DistanceKm { get; set; }
    public int DurationMin { get; set; }
    public decimal RawFare { get; set; }
    public decimal Discount { get; set; }
    public decimal Fare { get; set; }
    public decimal Tip { get; set; }
    public string PaymentMethod { get; set; } = "UPI";
    public string Status { get; set; } = "searching";
    public int? Rating { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public double DriverRating { get; set; } = 4.9;
    public string DriverVehicle { get; set; } = string.Empty;
    public string DriverPlate { get; set; } = string.Empty;
    public bool DriverControlled { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Returns a detached copy with Otp masked so Driver clients never receive the rider's PIN.
    /// </summary>
    public Ride WithMaskedOtp() => new()
    {
        Id = Id,
        RiderUserId = RiderUserId,
        DriverUserId = DriverUserId,
        Otp = "••••",
        OtpAttempts = OtpAttempts,
        OtpExpiresAt = OtpExpiresAt,
        PickupId = PickupId,
        PickupName = PickupName,
        PickupLat = PickupLat,
        PickupLng = PickupLng,
        DropoffId = DropoffId,
        DropoffName = DropoffName,
        DropoffLat = DropoffLat,
        DropoffLng = DropoffLng,
        TierId = TierId,
        TierName = TierName,
        DistanceKm = DistanceKm,
        DurationMin = DurationMin,
        RawFare = RawFare,
        Discount = Discount,
        Fare = Fare,
        Tip = Tip,
        PaymentMethod = PaymentMethod,
        Status = Status,
        Rating = Rating,
        DriverName = DriverName,
        DriverRating = DriverRating,
        DriverVehicle = DriverVehicle,
        DriverPlate = DriverPlate,
        DriverControlled = DriverControlled,
        CreatedAt = CreatedAt,
    };
}
