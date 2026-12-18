using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using RideFlow.Api.Data;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

/// <summary>
/// Entity Framework Core repository backed by SQLite (or SQL Server / PostgreSQL via DI).
/// Enforces per-user data isolation on ride reads and atomic ledger calculations.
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

    public async Task<IReadOnlyList<Ride>> GetRidesForUserAsync(
        string userId,
        string role,
        CancellationToken ct = default)
    {
        IQueryable<Ride> query = db.Rides.AsNoTracking();

        if (role.Equals("Driver", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(r => r.DriverUserId == userId);
        }
        else if (!role.Equals("Admin", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(r => r.RiderUserId == userId);
        }

        var rides = await query.ToListAsync(ct);
        var ordered = rides.OrderByDescending(r => r.CreatedAt).Take(50).ToList();

        if (role.Equals("Driver", StringComparison.OrdinalIgnoreCase))
        {
            return ordered.Select(r => r.WithMaskedOtp()).ToList();
        }

        return ordered;
    }

    public async Task<Ride?> GetActiveRideForUserAsync(
        string userId,
        string role,
        CancellationToken ct = default)
    {
        var active = await db.Rides
            .AsNoTracking()
            .Where(r => ActiveStatuses.Contains(r.Status))
            .ToListAsync(ct);

        var ordered = active.OrderByDescending(r => r.CreatedAt).ToList();

        if (role.Equals("Admin", StringComparison.OrdinalIgnoreCase))
            return ordered.FirstOrDefault();

        if (role.Equals("Driver", StringComparison.OrdinalIgnoreCase))
        {
            // Prioritize driver's own assigned trip; otherwise show the latest incoming searching offer
            var assigned = ordered.FirstOrDefault(r => r.DriverUserId == userId);
            var incoming = assigned ?? ordered.FirstOrDefault(r =>
                r.Status == "searching" && (string.IsNullOrEmpty(r.DriverUserId) || r.DriverUserId == userId));
            return incoming?.WithMaskedOtp();
        }

        return ordered.FirstOrDefault(r => r.RiderUserId == userId);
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
        {
            if (ride.Status == "completed" && existing.DriverUserId != driver.UserId)
            {
                existing.DriverUserId = driver.UserId;
                existing.DriverName = ride.DriverName;
            }
            return existing;
        }

        var rider = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == ride.RiderUserId, ct);
        var platformCommission = Math.Round(ride.Fare * commissionPercent / 100m, 0, MidpointRounding.AwayFromZero);
        var driverShare = Math.Max(0m, ride.Fare - platformCommission);
        var isCash = ride.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase);
        var isRazorpay = ride.PaymentMethod.Equals("UPI", StringComparison.OrdinalIgnoreCase)
            || ride.PaymentMethod.Equals("Card", StringComparison.OrdinalIgnoreCase);

        if (ride.Status == "completed")
        {
            driver.TripsToday += 1;
        }

        if (isRazorpay)
        {
            // Online UPI/Card rides remain Pending Payment until Razorpay Checkout HMAC or Webhook confirms capture
            var pendingTxn = new PaymentTransaction
            {
                Id = $"TXN-{RandomNumberGenerator.GetInt32(100000, 999999)}",
                RideId = ride.Id,
                RiderUserId = ride.RiderUserId,
                RiderName = rider?.FullName ?? "Rider",
                DriverUserId = driver.UserId,
                DriverName = ride.DriverName,
                RouteLabel = $"{ride.PickupName} → {ride.DropoffName}",
                PaymentMethod = ride.PaymentMethod,
                GatewayProvider = "Razorpay",
                GatewayRef = "PENDING/RAZORPAY",
                GatewaySignatureVerified = false,
                GrossAmount = ride.Fare,
                CommissionPercent = commissionPercent,
                PlatformCommission = platformCommission,
                DriverShare = driverShare,
                TipAmount = ride.Tip,
                DriverWalletDelta = 0,
                Status = "Pending Payment",
                CreatedAt = DateTimeOffset.UtcNow,
            };

            db.PaymentTransactions.Add(pendingTxn);
            return pendingTxn;
        }

        var walletDelta = isCash ? -platformCommission : driverShare + ride.Tip;
        driver.EarningsToday += driverShare + ride.Tip;
        driver.WalletBalance += walletDelta;

        var refSuffix = RandomNumberGenerator.GetInt32(100000, 999999);
        var gatewayRef = isCash ? $"CASH/DIRECT_{refSuffix}" : $"WALLET/RFW{refSuffix}";
        var now = DateTimeOffset.UtcNow;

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
            GatewayProvider = isCash ? "Cash" : "Wallet",
            GatewayRef = gatewayRef,
            GatewaySignatureVerified = !isCash,
            PaidAt = now,
            GrossAmount = ride.Fare,
            CommissionPercent = commissionPercent,
            PlatformCommission = platformCommission,
            DriverShare = driverShare,
            TipAmount = ride.Tip,
            DriverWalletDelta = walletDelta,
            Status = "Paid",
            CreatedAt = now,
        };

        db.PaymentTransactions.Add(txn);
        return txn;
    }

    public async Task<(PaymentTransaction? Transaction, DriverProfile? DriverProfile, bool AlreadyCaptured)> CaptureRazorpayPaymentAsync(
        string orderId,
        string paymentId,
        CancellationToken ct = default)
    {
        var txn = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.GatewayOrderId == orderId, ct);
        if (txn is null)
            return (null, null, false);

        var driver = await GetDriverProfileAsync(txn.DriverUserId, ct);

        // Idempotent guard: prevent double wallet credit if both client verify and Razorpay webhook fire
        if (txn.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase) && txn.GatewaySignatureVerified)
            return (txn, driver, true);

        if (txn.Status.Equals("Refunded", StringComparison.OrdinalIgnoreCase))
            return (txn, driver, true);

        var totalCredit = txn.DriverShare + txn.TipAmount;
        txn.Status = "Paid";
        txn.GatewayProvider = "Razorpay";
        txn.GatewayPaymentId = paymentId;
        txn.GatewayRef = $"{txn.PaymentMethod.ToUpperInvariant()}/{paymentId}";
        txn.GatewaySignatureVerified = true;
        txn.PaidAt = DateTimeOffset.UtcNow;
        txn.DriverWalletDelta = totalCredit;

        driver.EarningsToday += totalCredit;
        driver.WalletBalance += totalCredit;

        await db.SaveChangesAsync(ct);
        return (txn, driver, false);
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
            if (txn.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            {
                txn.DriverWalletDelta += tipDelta;
                driver.EarningsToday += tipDelta;
                driver.WalletBalance += tipDelta;
            }
        }
        return txn;
    }
}
