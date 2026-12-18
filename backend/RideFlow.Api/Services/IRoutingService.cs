using RideFlow.Api.Dtos;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

public interface IRoutingService
{
    double ServiceRadiusKm { get; }
    bool IsInsideServiceArea(MapPoint point);
    CityDataResponse GetCityData();
    Landmark? GetLandmark(string id);
    VehicleTier GetTier(string id);
    Task<RouteResult?> FindShortestRouteAsync(
        string startId,
        string endId,
        MapPoint? customStart = null,
        MapPoint? customEnd = null,
        CancellationToken ct = default);
    Task<RouteResult?> BuildApproachRouteAsync(
        string pickupId,
        string dropoffId,
        MapPoint? customPickup = null,
        CancellationToken ct = default);
    Task<FareEstimateResponse?> CalculateEstimatesAsync(
        FareEstimateRequest request,
        CancellationToken ct = default);
    Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(
        string query,
        CancellationToken ct = default);
    DriverSummary PickDriverForTier(string tierId);
}
