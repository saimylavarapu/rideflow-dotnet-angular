using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

public interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAt) CreateToken(AppUser user);
}

public sealed class JwtTokenService(IConfiguration config) : IJwtTokenService
{
    public const string DefaultDevKey = "RideFlow-Local-Dev-Signing-Key-Change-In-Production-2026!";

    public static string ResolveSigningKey(IConfiguration config, IHostEnvironment env)
    {
        var key = Environment.GetEnvironmentVariable("RIDEFLOW_JWT_KEY")
            ?? config["Jwt:Key"]
            ?? DefaultDevKey;

        if (key.Length < 32)
            throw new InvalidOperationException("JWT signing key must be at least 32 characters long.");

        if (env.IsProduction() &&
            !string.Equals(Environment.GetEnvironmentVariable("RIDEFLOW_ALLOW_DEV_KEY"), "true", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(key, DefaultDevKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Default development JWT key cannot be used in Production. Set the RIDEFLOW_JWT_KEY environment variable.");
        }

        return key;
    }

    public (string Token, DateTimeOffset ExpiresAt) CreateToken(AppUser user)
    {
        var keyText = Environment.GetEnvironmentVariable("RIDEFLOW_JWT_KEY")
            ?? config["Jwt:Key"]
            ?? DefaultDevKey;
        var issuer = config["Jwt:Issuer"] ?? "RideFlow.Api";
        var audience = config["Jwt:Audience"] ?? "RideFlow.Web";
        var hours = config.GetValue("Jwt:ExpiresHours", 24);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyText));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(hours);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role),
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt.UtcDateTime,
            signingCredentials: creds
        );

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
