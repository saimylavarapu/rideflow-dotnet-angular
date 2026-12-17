using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

public interface IRideStoreService
{
    Task<PlatformSetting> GetPlatformSettingsAsync(CancellationToken ct = default);
    Task<DriverProfile> GetDriverProfileAsync(string? userId = null, CancellationToken ct = default);
    Task<IReadOnlyList<Ride>> GetRidesAsync(CancellationToken ct = default);
    Task<Ride?> GetActiveRideAsync(CancellationToken ct = default);
    Task<Ride?> GetRideByIdAsync(string id, CancellationToken ct = default);
    Task<Ride> AddRideAsync(Ride ride, CancellationToken ct = default);
    Task<(Ride? Ride, DriverProfile DriverProfile, PaymentTransaction? Transaction)> UpdateRideAsync(
        string id,
        string? driverUserId,
        Func<Ride, DriverProfile, PlatformSetting, Task<PaymentTransaction?>> mutator,
        CancellationToken ct = default);
    Task<DriverProfile> UpdateDriverOnlineAsync(string? userId, bool online, CancellationToken ct = default);
    Task<PaymentTransaction> RecordRidePaymentAsync(Ride ride, DriverProfile driver, decimal commissionPercent, CancellationToken ct = default);
    Task<PaymentTransaction?> ApplyTipToTransactionAsync(string rideId, decimal newTip, DriverProfile driver, CancellationToken ct = default);
}
