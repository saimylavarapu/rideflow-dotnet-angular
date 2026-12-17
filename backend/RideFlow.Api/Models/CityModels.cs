namespace RideFlow.Api.Models;

public sealed record Landmark(
    string Id,
    string Name,
    string Area,
    double Lat,
    double Lng,
    string Tag
);

public sealed record RoadEdge(
    string FromId,
    string ToId,
    double DistanceKm
);

public sealed record MapPoint(double Lat, double Lng);

public sealed record RouteResult(
    IReadOnlyList<string> PathIds,
    IReadOnlyList<MapPoint> Points,
    double DistanceKm,
    int? EstimatedDurationMin = null,
    string Source = "osrm"
);

public sealed record PlaceSearchResult(
    string Id,
    string Name,
    string Area,
    double Lat,
    double Lng,
    bool IsCustom
);

public sealed record VehicleTier(
    string Id,
    string Code,
    string Name,
    string Subtitle,
    int Seats,
    int EtaOffsetMin,
    decimal BaseFare,
    decimal PerKm,
    decimal PerMin,
    decimal MinFare,
    double SpeedKmph,
    string Badge
);

public sealed record DriverSummary(
    string Name,
    double Rating,
    int TripsCompleted,
    string Vehicle,
    string Plate
);

public sealed record PromoDefinition(
    string Code,
    string Type,
    decimal Value,
    decimal MaxDiscount,
    decimal MinFare,
    string Label
);
