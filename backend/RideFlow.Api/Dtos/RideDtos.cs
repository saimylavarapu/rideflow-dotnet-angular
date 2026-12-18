using System.ComponentModel.DataAnnotations;
using RideFlow.Api.Models;

namespace RideFlow.Api.Dtos;

public sealed record CityDataResponse(
    IReadOnlyList<Landmark> Landmarks,
    IReadOnlyList<RoadEdge> Roads,
    IReadOnlyList<VehicleTier> Tiers,
    MapPoint Center
);

public sealed record FareEstimateRequest(
    [Required] string PickupId,
    [Required] string DropoffId,
    double Surge = 1.0,
    string? PromoCode = null,
    double? PickupLat = null,
    double? PickupLng = null,
    string? PickupName = null,
    double? DropoffLat = null,
    double? DropoffLng = null,
    string? DropoffName = null
);

public sealed record TierEstimateDto(
    string TierId,
    string Code,
    string Name,
    string Subtitle,
    int Seats,
    string Badge,
    int PickupEtaMin,
    int DurationMin,
    decimal RawFare,
    decimal Discount,
    decimal FinalFare
);

public sealed record FareEstimateResponse(
    RouteResult Route,
    double Surge,
    string? AppliedPromo,
    string? PromoMessage,
    bool PromoValid,
    IReadOnlyList<TierEstimateDto> Estimates
);

public sealed record CreateRideRequest(
    [Required] string PickupId,
    [Required] string DropoffId,
    [Required] string TierId,
    string PaymentMethod = "UPI",
    double Surge = 1.0,
    string? PromoCode = null,
    bool DriverControlled = false,
    double? PickupLat = null,
    double? PickupLng = null,
    string? PickupName = null,
    double? DropoffLat = null,
    double? DropoffLng = null,
    string? DropoffName = null
);

public sealed record CreateRideResponse(
    Ride Ride,
    RouteResult Route,
    RouteResult? ApproachRoute
);

public sealed record UpdateRideStatusRequest(
    [Required] string Status,
    bool FromDriver = false
);

public sealed record VerifyOtpRequest(
    [Required, StringLength(4, MinimumLength = 4)] string Otp
);

public sealed record RateRideRequest(
    [Range(1, 5)] int Rating,
    [Range(0, 5000)] decimal Tip
);

public sealed record UpdateDriverStatusRequest(bool Online);

public sealed record RideMutationResponse(
    Ride Ride,
    DriverProfile DriverProfile,
    PaymentTransaction? Transaction = null
);

// Support & Helpline DTOs
public sealed record HelplineInfoResponse(
    string HelplinePhone,
    string SupportEmail,
    string EmergencyNumber,
    decimal CommissionPercent,
    IReadOnlyList<FaqItemDto> Faqs
);

public sealed record FaqItemDto(string Question, string Answer);

public sealed record CreateTicketRequest(
    string? RideId,
    [Required, MaxLength(60)] string Category,
    [Required, MinLength(3), MaxLength(140)] string Subject,
    [Required, MinLength(5), MaxLength(1200)] string Description
);

public sealed record UpdateTicketRequest(
    [Required] string Status,
    [MaxLength(1000)] string? AdminNote
);

// Payments & Ledger DTOs
public sealed record MyPaymentsResponse(
    string Role,
    decimal CommissionPercent,
    decimal TotalPaidByRider,
    DriverProfile? DriverProfile,
    IReadOnlyList<PaymentTransaction> Transactions,
    IReadOnlyList<DriverPayout> Payouts
);

public sealed record WithdrawResponse(
    DriverPayout Payout,
    DriverProfile DriverProfile
);

// Razorpay Checkout & Webhook DTOs
public sealed record CreateRazorpayOrderRequest(
    [Required] string RideId
);

public sealed record RazorpayOrderResponse(
    string Mode,
    string KeyId,
    string OrderId,
    string TransactionId,
    string RideId,
    long AmountPaise,
    decimal AmountInr,
    string Currency,
    string CustomerName,
    string CustomerEmail,
    string Description,
    string? SandboxPaymentId = null,
    string? SandboxSignature = null
);

public sealed record VerifyRazorpayPaymentRequest(
    [Required] string RideId,
    [Required] string OrderId,
    [Required] string PaymentId,
    [Required] string Signature
);

public sealed record RazorpayVerifyResponse(
    PaymentTransaction Transaction,
    DriverProfile? DriverProfile,
    bool AlreadyCaptured
);

// Admin Portal DTOs
public sealed record UpdateCommissionRequest(
    [Range(1, 50)] decimal CommissionPercent
);

public sealed record UpdateDriverAccountStatusRequest(
    [Required] string AccountStatus
);

public sealed record AdminMetricsDto(
    decimal GrossRideVolume,
    decimal PlatformCommissionEarned,
    decimal TotalDriverShare,
    decimal TotalTips,
    decimal PendingDriverPayouts,
    decimal TotalSettledPayouts,
    decimal RefundedAmount,
    int CompletedRidesCount,
    int OpenTicketsCount,
    int TotalUsersCount,
    decimal CommissionPercent
);

public sealed record AdminOverviewResponse(
    AdminMetricsDto Metrics,
    PlatformSetting Settings,
    IReadOnlyList<PaymentTransaction> Transactions,
    IReadOnlyList<DriverPayout> Payouts,
    IReadOnlyList<SupportTicket> Tickets,
    IReadOnlyList<DriverProfile> Drivers
);
