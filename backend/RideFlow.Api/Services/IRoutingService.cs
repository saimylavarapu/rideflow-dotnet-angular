using RideFlow.Api.Dtos;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

public interface IRoutingService
{
    CityDataResponse GetCityData();
    Landmark? GetLandmark(string id);
    VehicleTier GetTier(string id);
    RouteResult? FindShortestRoute(string startId, string endId);
    RouteResult? BuildApproachRoute(string pickupId, string dropoffId);
    FareEstimateResponse? CalculateEstimates(FareEstimateRequest request);
    DriverSummary PickDriverForTier(string tierId);
}
