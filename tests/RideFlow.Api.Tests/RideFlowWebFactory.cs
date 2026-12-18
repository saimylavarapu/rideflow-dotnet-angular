using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using RideFlow.Api.Models;

namespace RideFlow.Api.Tests;

/// <summary>
/// Isolated WebApplicationFactory using a dedicated temporary SQLite file per test fixture
/// so EF Core Migrations, seed data, JWT auth, and ledger mutations run against real SQLite.
/// </summary>
public sealed class RideFlowWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"rideflow_test_{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting feeds into WebApplication.CreateBuilder BEFORE Program.cs executes
        builder.UseSetting("ConnectionStrings:RideFlowDb", $"Data Source={_dbPath}");
        builder.UseSetting("Jwt:Key", "RideFlow-Automated-Test-Key-Must-Be-At-Least-32-Chars-Long!");
        builder.UseSetting("Jwt:Issuer", "RideFlow.Api");
        builder.UseSetting("Jwt:Audience", "RideFlow.Web");
        builder.UseSetting("SeedDemoData", "true");
        builder.UseSetting("Swagger:Enabled", "false");
    }

    public async Task<AuthResponse> LoginAsync(string email, string password)
    {
        using var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return auth ?? throw new InvalidOperationException("Login returned empty payload.");
    }

    public async Task<(HttpClient Client, AuthResponse Auth)> CreateAuthenticatedClientAsync(string email, string password)
    {
        var auth = await LoginAsync(email, password);
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (client, auth);
    }

    public async Task<(HttpClient Client, AuthResponse Auth)> RegisterAndAuthenticateAsync(
        string fullName,
        string email,
        string password,
        string role = "Rider")
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(fullName, email, password, role));
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>()
            ?? throw new InvalidOperationException("Register returned empty payload.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (client, auth);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            SqliteConnection.ClearAllPools();
            TryDelete(_dbPath);
            TryDelete($"{_dbPath}-shm");
            TryDelete($"{_dbPath}-wal");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore transient file locks on temp SQLite files during teardown
        }
    }
}
