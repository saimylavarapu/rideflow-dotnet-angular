using RideFlow.Api.Dtos;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

public sealed class RoutingService : IRoutingService
{
    private static readonly IReadOnlyList<Landmark> Landmarks =
    [
        new("hebbal", "Hebbal Flyover", "North Ring Rd", 340, 110, "Airport Hub"),
        new("yelahanka", "Airport Expressway", "NH-44 Toll", 560, 78, "Airport"),
        new("majestic", "Majestic Central", "City Railway Stn", 185, 295, "Transit"),
        new("cubbon", "Cubbon Park", "Central CBD", 325, 300, "Park"),
        new("mg_road", "MG Road Metro", "Brigade Rd Junction", 455, 285, "Metro"),
        new("indiranagar", "Indiranagar 100ft Rd", "HAL 2nd Stage", 640, 255, "Lifestyle"),
        new("whitefield", "Whitefield ITPL", "EPIP Tech Park", 870, 240, "Tech Park"),
        new("jayanagar", "Jayanagar 4th Block", "South Bengaluru", 280, 495, "Residential"),
        new("koramangala", "Koramangala 4th Block", "80ft Road", 525, 455, "Startup Hub"),
        new("bellandur", "Bellandur EcoSpace", "Outer Ring Rd", 760, 445, "IT Corridor"),
        new("hsr", "HSR Layout Sector 2", "27th Main Rd", 610, 585, "Residential"),
        new("ecity", "Electronic City Ph-1", "Hosur Elevated Rd", 755, 650, "Tech Hub"),
    ];

    private static readonly IReadOnlyList<RoadEdge> Roads =
    [
        new("hebbal", "yelahanka", 8.4),
        new("hebbal", "majestic", 7.2),
        new("hebbal", "cubbon", 6.8),
        new("hebbal", "indiranagar", 8.9),
        new("yelahanka", "whitefield", 14.5),
        new("majestic", "cubbon", 2.8),
        new("majestic", "jayanagar", 5.6),
        new("cubbon", "mg_road", 2.4),
        new("cubbon", "jayanagar", 4.9),
        new("cubbon", "koramangala", 6.1),
        new("mg_road", "indiranagar", 4.2),
        new("mg_road", "koramangala", 4.6),
        new("indiranagar", "whitefield", 11.4),
        new("indiranagar", "koramangala", 5.1),
        new("indiranagar", "bellandur", 7.8),
        new("whitefield", "bellandur", 9.2),
        new("jayanagar", "koramangala", 5.4),
        new("jayanagar", "hsr", 7.6),
        new("koramangala", "bellandur", 6.2),
        new("koramangala", "hsr", 3.4),
        new("bellandur", "hsr", 4.8),
        new("bellandur", "ecity", 10.6),
        new("hsr", "ecity", 8.2),
    ];

    private static readonly IReadOnlyList<GeoFeature> Features =
    [
        new("park", "Cubbon Park", 300, 270, 52, 34),
        new("park", "Lalbagh", 255, 420, 42, 28),
        new("lake", "Ulsoor Lake", 545, 245, 38, 20),
        new("lake", "Bellandur Lake", 675, 458, 56, 24),
        new("lake", "Hebbal Lake", 375, 122, 40, 18),
    ];

    private static readonly IReadOnlyList<VehicleTier> Tiers =
    [
        new("moto", "2W", "Moto", "Beat traffic on a bike", 1, 2, 20, 7, 1.0m, 30, 28, "Fastest"),
        new("auto", "3W", "Auto", "Doorstep auto-rickshaw", 3, 3, 30, 13, 1.2m, 45, 22, "Popular"),
        new("go", "GO", "RideGo", "Affordable AC hatchbacks", 4, 4, 50, 15, 1.8m, 75, 25, "Best value"),
        new("premier", "PR", "Premier", "Comfort sedans, top drivers", 4, 5, 75, 20, 2.2m, 110, 26, "Top rated"),
        new("xl", "XL", "RideXL", "Spacious SUVs for groups", 6, 7, 100, 25, 2.8m, 150, 24, "6 seats"),
    ];

    private static readonly Dictionary<string, PromoDefinition> Promos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WELCOME20"] = new("WELCOME20", "percent", 20, 80, 0, "20% off (up to ₹80)"),
        ["RIDE50"] = new("RIDE50", "flat", 50, 50, 100, "Flat ₹50 off on rides ₹100+"),
        ["FIRSTFREE"] = new("FIRSTFREE", "flat", 100, 100, 0, "Up to ₹100 off your ride"),
    };

    private static readonly Dictionary<string, DriverSummary[]> DriverPool = new(StringComparer.OrdinalIgnoreCase)
    {
        ["moto"] =
        [
            new("Naveen Kumar", 4.88, 1420, "Honda Activa 6G", "KA-01-HT-2291"),
            new("Suresh R.", 4.91, 980, "TVS Apache RTR", "KA-05-JK-8140"),
        ],
        ["auto"] =
        [
            new("Ramesh Babu", 4.85, 3120, "Bajaj RE Compact Auto", "KA-05-AD-3094"),
            new("Manjunath S.", 4.89, 2450, "Piaggio Ape Auto", "KA-03-AC-6612"),
        ],
        ["go"] =
        [
            new("Kiran Gowda", 4.93, 2180, "Maruti Suzuki WagonR", "KA-01-AG-7712"),
            new("Deepak Verma", 4.87, 1640, "Hyundai Grand i10", "KA-51-MD-5520"),
        ],
        ["premier"] =
        [
            new("Arjun Nair", 4.96, 3410, "Maruti Suzuki Dzire", "KA-03-MN-4821"),
            new("Prakash Shetty", 4.94, 2890, "Honda Amaze VX", "KA-01-MZ-9033"),
        ],
        ["xl"] =
        [
            new("Vikram Reddy", 4.95, 1920, "Toyota Innova Crysta", "KA-03-XL-1188"),
            new("Imran Pasha", 4.90, 2310, "Maruti Ertiga ZXi", "KA-04-MJ-7410"),
        ],
    };

    private readonly Dictionary<string, Landmark> _landmarkById =
        Landmarks.ToDictionary(l => l.Id, StringComparer.OrdinalIgnoreCase);

    public CityDataResponse GetCityData() => new(Landmarks, Roads, Features, Tiers);

    public Landmark? GetLandmark(string id) =>
        _landmarkById.TryGetValue(id, out var landmark) ? landmark : null;

    public VehicleTier GetTier(string id) =>
        Tiers.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Tiers[2];

    public RouteResult? FindShortestRoute(string startId, string endId)
    {
        if (!_landmarkById.ContainsKey(startId) || !_landmarkById.ContainsKey(endId))
            return null;

        if (startId.Equals(endId, StringComparison.OrdinalIgnoreCase))
        {
            var single = _landmarkById[startId];
            return new RouteResult([single.Id], [new MapPoint(single.X, single.Y)], 0);
        }

        var adj = Landmarks.ToDictionary(l => l.Id, _ => new List<(string To, double Km)>());
        foreach (var edge in Roads)
        {
            adj[edge.FromId].Add((edge.ToId, edge.DistanceKm));
            adj[edge.ToId].Add((edge.FromId, edge.DistanceKm));
        }

        var dist = Landmarks.ToDictionary(l => l.Id, _ => double.PositiveInfinity);
        var prev = new Dictionary<string, string>();
        var unvisited = new HashSet<string>(Landmarks.Select(l => l.Id));
        dist[startId] = 0;

        while (unvisited.Count > 0)
        {
            var current = unvisited.OrderBy(id => dist[id]).First();
            if (double.IsPositiveInfinity(dist[current]) || current == endId)
                break;

            unvisited.Remove(current);

            foreach (var (to, km) in adj[current])
            {
                if (!unvisited.Contains(to)) continue;
                var candidate = dist[current] + km;
                if (candidate < dist[to])
                {
                    dist[to] = candidate;
                    prev[to] = current;
                }
            }
        }

        if (!prev.ContainsKey(endId))
            return null;

        var pathIds = new List<string>();
        var cursor = endId;
        while (true)
        {
            pathIds.Insert(0, cursor);
            if (!prev.TryGetValue(cursor, out var parent)) break;
            cursor = parent;
        }

        var points = pathIds
            .Select(id => _landmarkById[id])
            .Select(l => new MapPoint(l.X, l.Y))
            .ToList();

        return new RouteResult(pathIds, points, Math.Round(dist[endId], 1));
    }

    public RouteResult? BuildApproachRoute(string pickupId, string dropoffId)
    {
        var origin = Landmarks.FirstOrDefault(l =>
            !l.Id.Equals(pickupId, StringComparison.OrdinalIgnoreCase) &&
            !l.Id.Equals(dropoffId, StringComparison.OrdinalIgnoreCase))?.Id ?? "cubbon";
        return FindShortestRoute(origin, pickupId);
    }

    public FareEstimateResponse? CalculateEstimates(FareEstimateRequest request)
    {
        if (request.PickupId.Equals(request.DropoffId, StringComparison.OrdinalIgnoreCase))
            return null;

        var route = FindShortestRoute(request.PickupId, request.DropoffId);
        if (route is null) return null;

        var surge = Math.Clamp(request.Surge, 1.0, 2.0);
        var normalizedPromo = (request.PromoCode ?? string.Empty).Trim().ToUpperInvariant();
        var hasPromoInput = !string.IsNullOrEmpty(normalizedPromo);
        var promoFound = hasPromoInput && Promos.TryGetValue(normalizedPromo, out var promoDef) ? promoDef : null;

        var estimates = Tiers.Select(tier =>
        {
            var durationMin = Math.Max(4, (int)Math.Round((route.DistanceKm / tier.SpeedKmph) * 60.0 * (surge > 1.0 ? 1.18 : 1.0)));
            var computed = (tier.BaseFare + (decimal)route.DistanceKm * tier.PerKm + durationMin * tier.PerMin) * (decimal)surge;
            var rawFare = Math.Max(tier.MinFare, Math.Round(computed, 0, MidpointRounding.AwayFromZero));

            decimal discount = 0;
            if (promoFound is not null)
            {
                if (promoFound.Type == "percent")
                {
                    discount = Math.Min(promoFound.MaxDiscount, Math.Round(rawFare * promoFound.Value / 100m, 0, MidpointRounding.AwayFromZero));
                }
                else if (rawFare >= promoFound.MinFare)
                {
                    discount = Math.Min(rawFare, promoFound.Value);
                }
            }

            var finalFare = Math.Max(0m, rawFare - discount);
            var eta = tier.EtaOffsetMin + (surge > 1.0 ? 2 : 0);

            return new TierEstimateDto(
                tier.Id,
                tier.Code,
                tier.Name,
                tier.Subtitle,
                tier.Seats,
                tier.Badge,
                eta,
                durationMin,
                rawFare,
                discount,
                finalFare
            );
        }).ToList();

        string? promoMsg = null;
        if (promoFound is not null)
            promoMsg = $"Promo {promoFound.Code} applied: {promoFound.Label}";
        else if (hasPromoInput)
            promoMsg = "Invalid promo code. Try WELCOME20, RIDE50, or FIRSTFREE.";

        return new FareEstimateResponse(
            route,
            surge,
            promoFound?.Code,
            promoMsg,
            !hasPromoInput || promoFound is not null,
            estimates
        );
    }

    public DriverSummary PickDriverForTier(string tierId)
    {
        var candidates = DriverPool.TryGetValue(tierId, out var list) ? list : DriverPool["go"];
        return candidates[Random.Shared.Next(candidates.Length)];
    }
}
