using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using RideFlow.Api.Models;
using RideFlow.Api.Services;
using Xunit;

namespace RideFlow.Api.Tests;

public sealed class AuthAndRbacTests : IClassFixture<RideFlowWebFactory>
{
    private readonly RideFlowWebFactory _factory;

    public AuthAndRbacTests(RideFlowWebFactory factory) => _factory = factory;

    [Fact]
    public async Task HealthEndpoint_ReturnsOkWithSecurityHeaders()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task ProtectedEndpoints_RejectAnonymousRequests()
    {
        using var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/rides")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/payments/my")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/driver/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/overview")).StatusCode);
    }

    [Fact]
    public async Task Login_RejectsInvalidPassword_AndAcceptsSeededDemoUsers()
    {
        using var client = _factory.CreateClient();

        var bad = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("rider@rideflow.in", "WrongPass!"));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var rider = await _factory.LoginAsync("rider@rideflow.in", "Rider@123");
        var driver = await _factory.LoginAsync("driver@rideflow.in", "Driver@123");
        var admin = await _factory.LoginAsync("admin@rideflow.in", "Admin@123");

        Assert.Equal("Rider", rider.User.Role);
        Assert.Equal("Driver", driver.User.Role);
        Assert.Equal("Admin", admin.User.Role);
    }

    [Fact]
    public async Task Register_CreatesNewRiderAndPreventsDuplicateEmail()
    {
        var email = $"new.rider.{Guid.NewGuid():N}@rideflow.in";
        var (client, auth) = await _factory.RegisterAndAuthenticateAsync("Ananya Rao", email, "Secret@123", "Rider");
        using var _ = client;

        Assert.Equal("Rider", auth.User.Role);
        Assert.Equal(email, auth.User.Email);

        var meResponse = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var duplicate = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest("Duplicate User", email, "Secret@123", "Rider"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Rbac_EnforcesStrictRoleBoundariesAcrossRiderDriverAdmin()
    {
        var (riderClient, _) = await _factory.CreateAuthenticatedClientAsync("rider@rideflow.in", "Rider@123");
        var (driverClient, _) = await _factory.CreateAuthenticatedClientAsync("driver@rideflow.in", "Driver@123");
        var (adminClient, _) = await _factory.CreateAuthenticatedClientAsync("admin@rideflow.in", "Admin@123");

        using var _1 = riderClient;
        using var _2 = driverClient;
        using var _3 = adminClient;

        // Rider cannot access Driver or Admin endpoints
        Assert.Equal(HttpStatusCode.Forbidden, (await riderClient.GetAsync("/api/driver/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await riderClient.GetAsync("/api/admin/overview")).StatusCode);

        // Driver can access Driver profile, cannot access Admin endpoints
        Assert.Equal(HttpStatusCode.OK, (await driverClient.GetAsync("/api/driver/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driverClient.GetAsync("/api/admin/overview")).StatusCode);

        // Admin can access Admin overview
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/admin/overview")).StatusCode);
    }

    [Fact]
    public void JwtSigningKey_RejectsDefaultDevKeyInProduction_AndRejectsShortKeys()
    {
        var prodEnv = new StubHostEnvironment(Environments.Production);
        var devEnv = new StubHostEnvironment(Environments.Development);

        var defaultConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = JwtTokenService.DefaultDevKey
            })
            .Build();

        // Production must refuse the hardcoded dev key
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = JwtTokenService.ResolveSigningKey(defaultConfig, prodEnv);
        });

        // Development allows it
        var resolvedDev = JwtTokenService.ResolveSigningKey(defaultConfig, devEnv);
        Assert.Equal(JwtTokenService.DefaultDevKey, resolvedDev);

        // Short keys (< 32 chars) must always fail
        var shortConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "too-short" })
            .Build();
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = JwtTokenService.ResolveSigningKey(shortConfig, devEnv);
        });
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "RideFlow.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
