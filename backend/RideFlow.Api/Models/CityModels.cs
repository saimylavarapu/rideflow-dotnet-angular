namespace RideFlow.Api.Models;

public sealed record Landmark(
    string Id,
    string Name,
    string Area,
    double X,
    double Y,
    string Tag
);

public sealed record RoadEdge(
    string FromId,
    string ToId,
    double DistanceKm
);

public sealed record GeoFeature(
    string Type,
    string Name,
    double X,
    double Y,
    double Rx,
    double Ry
);

public sealed record MapPoint(double X, double Y);

public sealed record RouteResult(
    IReadOnlyList<string> PathIds,
    IReadOnlyList<MapPoint> Points,
    double DistanceKm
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
