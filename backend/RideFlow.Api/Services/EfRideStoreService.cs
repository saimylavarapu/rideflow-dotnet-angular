using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using RideFlow.Api.Data;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

/// <summary>
/// Entity Framework Core repository backed by SQLite (Data/rideflow.db).
/// Swap UseSqlite for UseSqlServer or UseNpgsql in Program.cs to target SQL Server / PostgreSQL.
/// </summary>
public sealed class EfRideStoreService(RideFlowDbContext db) : IRideStoreService
{
    private static readonly string[] ActiveStatuses = ["searching", "enroute_pickup", "arrived", "in_trip"];

    public async Task<PlatformSetting> GetPlatformSettingsAsync(CancellationToken ct = default)
    {
        var setting = await db.PlatformSettings.FirstOrDefaultAsync(p => p.Id == 1, ct);
        if (setting is null)
        {
            setting = new PlatformSetting { Id = 1, CommissionPercent = 18.0m };
            db.PlatformSettings.Add(setting);
            await db.SaveChangesAsync(ct);
        }
        return setting;
    }

    public async Task<DriverProfile> GetDriverProfileAsync(string? userId = null, CancellationToken ct = default)
    {
        DriverProfile? profile = null;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            profile = await db.DriverProfiles.FirstOrDefaultAsync(d => d.UserId == userId, ct);
        }

        profile ??= await db.DriverProfiles.OrderBy(d => d.Id).FirstOrDefaultAsync(ct);

        if (profile is null)
        {
            profile = new DriverProfile { UserId = userId ?? "user-driver-demo" };
            db.DriverProfiles.Add(profile);
            await db.SaveChangesAsync(ct);
        }

        return profile;
    }

    public async Task<IReadOnlyList<Ride>> GetRidesAsync(CancellationToken ct = default)
    {
        var rides = await db.Rides.AsNoTracking().ToListAsync(ct);
        return rides.OrderByDescending(r => r.CreatedAt).Take(50).ToList();
    }

    public async Task<Ride?> GetActiveRideAsync(CancellationToken ct = default)
    {
        var candidates = await db.Rides
            .AsNoTracking()
            .Where(r => ActiveStatuses.Contains(r.Status))
            .ToListAsync(ct);

        return candidates.OrderByDescending(r => r.CreatedAt).FirstOrDefault();
    }

    public Task<Ride?> GetRideByIdAsync(string id, CancellationToken ct = default) =>
        db.Rides.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<Ride> AddRideAsync(Ride ride, CancellationToken ct = default)
    {
        db.Rides.Add(ride);
        await db.SaveChangesAsync(ct);
        return ride;
    }

    public async Task<(Ride? Ride, DriverProfile DriverProfile, PaymentTransaction? Transaction)> UpdateRideAsync(
        string id,
        string? driverUserId,
        Func<Ride, DriverProfile, PlatformSetting, Task<PaymentTransaction?>> mutator,
        CancellationToken ct = default)
    {
        var setting = await GetPlatformSettingsAsync(ct);
        var profile = await GetDriverProfileAsync(driverUserId, ct);
        var ride = await db.Rides.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (ride is null)
            return (null, profile, null);

        var txn = await mutator(ride, profile, setting);
        await db.SaveChangesAsync(ct);
        return (ride, profile, txn);
    }

    public async Task<DriverProfile> UpdateDriverOnlineAsync(
        string? userId,
        bool online,
        CancellationToken ct = default)
    {
        var profile = await GetDriverProfileAsync(userId, ct);
        if (online && !profile.AccountStatus.Equals("Approved", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Your driver account is suspended by Admin and cannot go online.");

        profile.Online = online;
        await db.SaveChangesAsync(ct);
        return profile;
    }

    public async Task<PaymentTransaction> RecordRidePaymentAsync(
        Ride ride,
        DriverProfile driver,
        decimal commissionPercent,
        CancellationToken ct = default)
    {
        var existing = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.RideId == ride.Id, ct);
        if (existing is not null)
            return existing;

        var rider = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == ride.RiderUserId, ct);
        var platformCommission = Math.Round(ride.Fare * commissionPercent / 100m, 0, MidpointRounding.AwayFromZero);
        var driverShare = Math.Max(0m, ride.Fare - platformCommission);
        var isCash = ride.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase);

        // Online (UPI/Card/Wallet): platform collects gross fare & credits DriverShare to Driver Wallet.
        // Cash: driver collected gross cash directly, so platform debits its commission from Driver Wallet.
        var walletDelta = isCash ? -platformCommission : driverShare;

        driver.EarningsToday += driverShare;
        driver.WalletBalance += walletDelta;
        driver.TripsToday += 1;

        var refSuffix = RandomNumberGenerator.GetInt32(100000, 999999);
        var gatewayRef = ride.PaymentMethod.ToUpperInvariant() switch
        {
            "UPI" => $"UPI/435192{refSuffix}",
            "CARD" => $"CARD/rzp_pay_{refSuffix}",
            "WALLET" => $"WALLET/RFW{refSuffix}",
            _ => $"CASH/DIRECT_{refSuffix}",
        };

        var txn = new PaymentTransaction
        {
            Id = $"TXN-{RandomNumberGenerator.GetInt32(100000, 999999)}",
            RideId = ride.Id,
            RiderUserId = ride.RiderUserId,
            RiderName = rider?.FullName ?? "Rider",
            DriverUserId = driver.UserId,
            DriverName = ride.DriverName,
            RouteLabel = $"{ride.PickupName} → {ride.DropoffName}",
            PaymentMethod = ride.PaymentMethod,
            GatewayRef = gatewayRef,
            GrossAmount = ride.Fare,
            CommissionPercent = commissionPercent,
            PlatformCommission = platformCommission,
            DriverShare = driverShare,
            TipAmount = ride.Tip,
            DriverWalletDelta = walletDelta,
            Status = "Paid",
            CreatedAt = DateTimeOffset.UtcNow,
        };

        db.PaymentTransactions.Add(txn);
        return txn;
    }

    public async Task<PaymentTransaction?> ApplyTipToTransactionAsync(
        string rideId,
        decimal newTip,
        DriverProfile driver,
        CancellationToken ct = default)
    {
        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.RideId == rideId, ct);
        if (txn is null)
            return null;

        var tipDelta = newTip - txn.TipAmount;
        if (tipDelta > 0)
        {
            txn.TipAmount = newTip;
            txn.DriverWalletDelta += tipDelta;
            driver.EarningsToday += tipDelta;
            driver.WalletBalance += tipDelta;
        }
        return txn;
    }
}
