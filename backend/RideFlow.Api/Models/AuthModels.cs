using System.ComponentModel.DataAnnotations;

namespace RideFlow.Api.Models;

public sealed class AppUser
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [Required, MaxLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Allowed values: "Rider" or "Driver".</summary>
    [Required, MaxLength(20)]
    public string Role { get; set; } = "Rider";

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record UserSummaryDto(
    string Id,
    string FullName,
    string Email,
    string Role
);

public sealed record RegisterRequest(
    [Required, MinLength(2), MaxLength(100)] string FullName,
    [Required, EmailAddress, MaxLength(160)] string Email,
    [Required, MinLength(6), MaxLength(100)] string Password,
    [Required] string Role = "Rider",
    string? Vehicle = null,
    string? Plate = null
);

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password
);

public sealed record AuthResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    UserSummaryDto User
);
