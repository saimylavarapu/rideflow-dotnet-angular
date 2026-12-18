using System.ComponentModel.DataAnnotations;

namespace RideFlow.Api.Models;

public sealed class PlatformSetting
{
    [Key]
    public int Id { get; set; } = 1;

    [Range(1, 50)]
    public decimal CommissionPercent { get; set; } = 18.0m;

    [MaxLength(60)]
    public string HelplinePhone { get; set; } = "1800-120-RIDE (24×7)";

    [MaxLength(120)]
    public string SupportEmail { get; set; } = "support@rideflow.in";

    [MaxLength(80)]
    public string EmergencyNumber { get; set; } = "112 · RideFlow 24×7 Safety Desk";

    public string UpdatedBy { get; set; } = "System";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PaymentTransaction
{
    [Key]
    public string Id { get; set; } = string.Empty;

    public string RideId { get; set; } = string.Empty;
    public string RiderUserId { get; set; } = string.Empty;
    public string RiderName { get; set; } = string.Empty;
    public string? DriverUserId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string RouteLabel { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = "UPI";
    public string GatewayProvider { get; set; } = "Razorpay";
    public string GatewayRef { get; set; } = string.Empty;
    public string? GatewayOrderId { get; set; }
    public string? GatewayPaymentId { get; set; }
    public bool GatewaySignatureVerified { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public string? GatewayRefundId { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal CommissionPercent { get; set; }
    public decimal PlatformCommission { get; set; }
    public decimal DriverShare { get; set; }
    public decimal TipAmount { get; set; }
    public decimal DriverWalletDelta { get; set; }
    public string Status { get; set; } = "Paid";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DriverPayout
{
    [Key]
    public string Id { get; set; } = string.Empty;

    public string DriverUserId { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string UpiId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Settled";
    public string SettledBy { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SupportTicket
{
    [Key]
    public string Id { get; set; } = string.Empty;

    public string RiderUserId { get; set; } = string.Empty;
    public string RiderName { get; set; } = string.Empty;
    public string RiderEmail { get; set; } = string.Empty;
    public string? RideId { get; set; }
    public string Category { get; set; } = "Fare / Overcharge";
    public string Priority { get; set; } = "Normal";
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string? AdminNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
