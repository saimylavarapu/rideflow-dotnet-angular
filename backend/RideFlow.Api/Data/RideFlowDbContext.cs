using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RideFlow.Api.Models;

namespace RideFlow.Api.Data;

public sealed class RideFlowDbContext(DbContextOptions<RideFlowDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<DriverProfile> DriverProfiles => Set<DriverProfile>();
    public DbSet<Ride> Rides => Set<Ride>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<DriverPayout> DriverPayouts => Set<DriverPayout>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<DriverProfile>(entity =>
        {
            entity.HasIndex(d => d.UserId).IsUnique();
            entity.Property(d => d.EarningsToday).HasPrecision(10, 2);
            entity.Property(d => d.WalletBalance).HasPrecision(10, 2);
            entity.Property(d => d.TotalSettledPayouts).HasPrecision(10, 2);
        });

        modelBuilder.Entity<Ride>(entity =>
        {
            entity.HasIndex(r => r.CreatedAt);
            entity.Property(r => r.RawFare).HasPrecision(10, 2);
            entity.Property(r => r.Discount).HasPrecision(10, 2);
            entity.Property(r => r.Fare).HasPrecision(10, 2);
            entity.Property(r => r.Tip).HasPrecision(10, 2);
        });

        modelBuilder.Entity<PlatformSetting>(entity =>
        {
            entity.Property(p => p.CommissionPercent).HasPrecision(5, 2);
        });

        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.HasIndex(t => t.RideId);
            entity.HasIndex(t => t.GatewayOrderId);
            entity.HasIndex(t => t.CreatedAt);
            entity.Property(t => t.GrossAmount).HasPrecision(10, 2);
            entity.Property(t => t.CommissionPercent).HasPrecision(5, 2);
            entity.Property(t => t.PlatformCommission).HasPrecision(10, 2);
            entity.Property(t => t.DriverShare).HasPrecision(10, 2);
            entity.Property(t => t.TipAmount).HasPrecision(10, 2);
            entity.Property(t => t.DriverWalletDelta).HasPrecision(10, 2);
        });

        modelBuilder.Entity<DriverPayout>(entity =>
        {
            entity.HasIndex(p => p.CreatedAt);
            entity.Property(p => p.Amount).HasPrecision(10, 2);
        });

        modelBuilder.Entity<SupportTicket>(entity =>
        {
            entity.HasIndex(s => s.CreatedAt);
        });
    }
}

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, bool seedDemoData = true)
    {
        using var scope = services.CreateScope();
        var env = scope.ServiceProvider.GetRequiredService<IHostEnvironment>();
        Directory.CreateDirectory(Path.Combine(env.ContentRootPath, "Data"));

        var db = scope.ServiceProvider.GetRequiredService<RideFlowDbContext>();
        var rawConn = db.Database.GetConnectionString();
        if (!string.IsNullOrWhiteSpace(rawConn))
        {
            var sqliteBuilder = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(rawConn);
            if (!string.IsNullOrWhiteSpace(sqliteBuilder.DataSource) && sqliteBuilder.DataSource != ":memory:")
            {
                var fullPath = Path.IsPathRooted(sqliteBuilder.DataSource)
                    ? sqliteBuilder.DataSource
                    : Path.GetFullPath(sqliteBuilder.DataSource);
                var dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);
            }
        }

        await db.Database.MigrateAsync();

        if (!await db.PlatformSettings.AnyAsync())
        {
            db.PlatformSettings.Add(new PlatformSetting
            {
                Id = 1,
                CommissionPercent = 18.0m,
                HelplinePhone = "1800-120-RIDE (24×7)",
                SupportEmail = "support@rideflow.in",
                EmergencyNumber = "112 · RideFlow 24×7 Safety Desk",
                UpdatedBy = "System",
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        if (seedDemoData && !await db.Users.AnyAsync())
        {
            var hasher = new PasswordHasher<AppUser>();

            var demoRider = new AppUser
            {
                Id = "user-rider-demo",
                FullName = "Priya Sharma",
                Email = "rider@rideflow.in",
                Role = "Rider",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-14),
            };
            demoRider.PasswordHash = hasher.HashPassword(demoRider, "Rider@123");

            var demoDriver = new AppUser
            {
                Id = "user-driver-demo",
                FullName = "Arjun Nair",
                Email = "driver@rideflow.in",
                Role = "Driver",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-30),
            };
            demoDriver.PasswordHash = hasher.HashPassword(demoDriver, "Driver@123");

            var demoAdmin = new AppUser
            {
                Id = "user-admin-demo",
                FullName = "Vikram Menon",
                Email = "admin@rideflow.in",
                Role = "Admin",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-60),
            };
            demoAdmin.PasswordHash = hasher.HashPassword(demoAdmin, "Admin@123");

            db.Users.AddRange(demoRider, demoDriver, demoAdmin);

            db.DriverProfiles.Add(new DriverProfile
            {
                UserId = demoDriver.Id,
                Name = demoDriver.FullName,
                Vehicle = "Maruti Suzuki Dzire",
                Plate = "AP-05-RF-4821",
                UpiId = "arjun.nair@okhdfcbank",
                Rating = 4.92,
                Online = true,
                AccountStatus = "Approved",
                EarningsToday = 1240,
                WalletBalance = 1240,
                TotalSettledPayouts = 4850,
                TripsToday = 7,
            });

            var ride1Time = DateTimeOffset.UtcNow.AddHours(-5);
            var ride2Time = DateTimeOffset.UtcNow.AddHours(-22);

            db.Rides.AddRange(
                new Ride
                {
                    Id = "RF-8410",
                    RiderUserId = demoRider.Id,
                    DriverUserId = demoDriver.Id,
                    Otp = "4291",
                    PickupId = "tuni_railway",
                    PickupName = "Tuni Railway Station",
                    PickupLat = 17.36104,
                    PickupLng = 82.54332,
                    DropoffId = "raja_ground",
                    DropoffName = "Raja Ground",
                    DropoffLat = 17.35598,
                    DropoffLng = 82.54170,
                    TierId = "go",
                    TierName = "RideGo",
                    DistanceKm = 1.1,
                    DurationMin = 5,
                    RawFare = 71,
                    Discount = 0,
                    Fare = 71,
                    Tip = 20,
                    PaymentMethod = "UPI",
                    Status = "completed",
                    Rating = 5,
                    DriverName = "Arjun Nair",
                    DriverRating = 4.92,
                    DriverVehicle = "Maruti Suzuki Dzire",
                    DriverPlate = "AP-05-RF-4821",
                    DriverControlled = true,
                    CreatedAt = ride1Time,
                },
                new Ride
                {
                    Id = "RF-8392",
                    RiderUserId = demoRider.Id,
                    DriverUserId = demoDriver.Id,
                    Otp = "7730",
                    PickupId = "tuni_bus_stand",
                    PickupName = "Tuni APSRTC Bus Stand",
                    PickupLat = 17.36856,
                    PickupLng = 82.54323,
                    DropoffId = "pedda_veedhi",
                    DropoffName = "Pedda Veedhi",
                    DropoffLat = 17.35909,
                    DropoffLng = 82.54804,
                    TierId = "auto",
                    TierName = "Auto",
                    DistanceKm = 1.5,
                    DurationMin = 6,
                    RawFare = 50,
                    Discount = 0,
                    Fare = 50,
                    Tip = 0,
                    PaymentMethod = "Card",
                    Status = "completed",
                    Rating = 4,
                    DriverName = "Arjun Nair",
                    DriverRating = 4.92,
                    DriverVehicle = "Maruti Suzuki Dzire",
                    DriverPlate = "AP-05-RF-4821",
                    DriverControlled = true,
                    CreatedAt = ride2Time,
                }
            );

            db.PaymentTransactions.AddRange(
                new PaymentTransaction
                {
                    Id = "TXN-841001",
                    RideId = "RF-8410",
                    RiderUserId = demoRider.Id,
                    RiderName = demoRider.FullName,
                    DriverUserId = demoDriver.Id,
                    DriverName = demoDriver.FullName,
                    RouteLabel = "Tuni Railway Station → Raja Ground",
                    PaymentMethod = "UPI",
                    GatewayProvider = "Razorpay",
                    GatewayRef = "UPI/435192841001",
                    GatewayOrderId = "order_seed_841001",
                    GatewayPaymentId = "pay_seed_841001",
                    GatewaySignatureVerified = true,
                    PaidAt = ride1Time,
                    GrossAmount = 71,
                    CommissionPercent = 18.0m,
                    PlatformCommission = 13,
                    DriverShare = 58,
                    TipAmount = 20,
                    DriverWalletDelta = 78,
                    Status = "Paid",
                    CreatedAt = ride1Time,
                },
                new PaymentTransaction
                {
                    Id = "TXN-839202",
                    RideId = "RF-8392",
                    RiderUserId = demoRider.Id,
                    RiderName = demoRider.FullName,
                    DriverUserId = demoDriver.Id,
                    DriverName = demoDriver.FullName,
                    RouteLabel = "Tuni APSRTC Bus Stand → Pedda Veedhi",
                    PaymentMethod = "Card",
                    GatewayProvider = "Razorpay",
                    GatewayRef = "CARD/rzp_pay_839202",
                    GatewayOrderId = "order_seed_839202",
                    GatewayPaymentId = "pay_seed_839202",
                    GatewaySignatureVerified = true,
                    PaidAt = ride2Time,
                    GrossAmount = 50,
                    CommissionPercent = 18.0m,
                    PlatformCommission = 9,
                    DriverShare = 41,
                    TipAmount = 0,
                    DriverWalletDelta = 41,
                    Status = "Paid",
                    CreatedAt = ride2Time,
                }
            );

            db.DriverPayouts.Add(new DriverPayout
            {
                Id = "PAYOUT-9001",
                DriverUserId = demoDriver.Id,
                DriverName = demoDriver.FullName,
                UpiId = "arjun.nair@okhdfcbank",
                Amount = 4850,
                Status = "Settled",
                SettledBy = demoAdmin.FullName,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-1),
            });

            db.SupportTickets.Add(new SupportTicket
            {
                Id = "TKT-1042",
                RiderUserId = demoRider.Id,
                RiderName = demoRider.FullName,
                RiderEmail = demoRider.Email,
                RideId = "RF-8410",
                Category = "Lost Item",
                Priority = "Normal",
                Subject = "Left folding umbrella in back seat",
                Description = "I think I left my black umbrella in the cab near Raja Ground drop-off in Tuni. Could support help connect me with the driver?",
                Status = "Open",
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-2),
                UpdatedAt = DateTimeOffset.UtcNow.AddHours(-2),
            });

            await db.SaveChangesAsync();
        }
    }
}
