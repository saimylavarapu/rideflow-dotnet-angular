using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using RideFlow.Api.Data;
using RideFlow.Api.Models;
using RideFlow.Api.Services;

namespace RideFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting("auth")]
public sealed class AuthController(
    RideFlowDbContext db,
    IJwtTokenService tokenService) : ControllerBase
{
    private readonly PasswordHasher<AppUser> _passwordHasher = new();

    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(
        [FromBody] RegisterRequest request,
        CancellationToken ct)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var role = request.Role.Equals("Driver", StringComparison.OrdinalIgnoreCase) ? "Driver" : "Rider";

        if (await db.Users.AnyAsync(u => u.Email == normalizedEmail, ct))
            return Conflict(new { error = "An account with this email already exists." });

        var user = new AppUser
        {
            FullName = request.FullName.Trim(),
            Email = normalizedEmail,
            Role = role,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);

        if (role == "Driver")
        {
            db.DriverProfiles.Add(new DriverProfile
            {
                UserId = user.Id,
                Name = user.FullName,
                Vehicle = string.IsNullOrWhiteSpace(request.Vehicle) ? "Maruti Suzuki Dzire" : request.Vehicle.Trim(),
                Plate = string.IsNullOrWhiteSpace(request.Plate) ? "KA-01-RF-2026" : request.Plate.Trim().ToUpperInvariant(),
                Rating = 4.95,
                Online = true,
                EarningsToday = 0,
                TripsToday = 0,
            });
        }

        await db.SaveChangesAsync(ct);

        var (token, expiresAt) = tokenService.CreateToken(user);
        return Created(string.Empty, new AuthResponse(
            token,
            expiresAt,
            new UserSummaryDto(user.Id, user.FullName, user.Email, user.Role)
        ));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken ct)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        if (user is null)
            return Unauthorized(new { error = "Invalid email or password." });

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
            return Unauthorized(new { error = "Invalid email or password." });

        var (token, expiresAt) = tokenService.CreateToken(user);
        return Ok(new AuthResponse(
            token,
            expiresAt,
            new UserSummaryDto(user.Id, user.FullName, user.Email, user.Role)
        ));
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserSummaryDto>> Me(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return Unauthorized();

        return Ok(new UserSummaryDto(user.Id, user.FullName, user.Email, user.Role));
    }
}
