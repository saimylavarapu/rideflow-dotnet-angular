using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using RideFlow.Api.Dtos;
using RideFlow.Api.Models;

namespace RideFlow.Api.Services;

/// <summary>
/// Free OpenStreetMap + OSRM real road routing and Nominatim search service
/// with automatic in-memory caching and offline Haversine/Dijkstra fallback.
/// </summary>
public sealed class RoutingService(IHttpClientFactory httpClientFactory) : IRoutingService
{
    private static readonly MapPoint BengaluruCenter = new(12.9716, 77.5946);

    private static readonly IReadOnlyList<Landmark> Landmarks =
    [
        new("hebbal", "Hebbal Flyover", "North Ring Rd", 13.0358, 77.5970, "Airport Hub"),
        new("yelahanka", "Airport Rd (Yelahanka)", "NH-44 Expressway", 13.1007, 77.5963, "Airport"),
        new("majestic", "Majestic Central", "KSR Railway Stn", 12.9767, 77.5713, "Transit"),
        new("cubbon", "Cubbon Park", "Central CBD", 12.9763, 77.5929, "Park"),
        new("mg_road", "MG Road Metro", "Brigade Rd Junction", 12.9756, 77.6066, "Metro"),
        new("indiranagar", "Indiranagar 100ft Rd", "HAL 2nd Stage", 12.9784, 77.6408, "Lifestyle"),
        new("whitefield", "Whitefield ITPL", "EPIP Tech Park", 12.9850, 77.7366, "Tech Park"),
        new("jayanagar", "Jayanagar 4th Block", "South Bengaluru", 12.9299, 77.5838, "Residential"),
        new("koramangala", "Koramangala 4th Block", "80ft Road", 12.9352, 77.6245, "Startup Hub"),
        new("bellandur", "Bellandur EcoSpace", "Outer Ring Rd", 12.9279, 77.6762, "IT Corridor"),
        new("hsr", "HSR Layout Sector 2", "27th Main Rd", 12.9116, 77.6473, "Residential"),
        new("ecity", "Electronic City Ph-1", "Hosur Elevated Rd", 12.8452, 77.6602, "Tech Hub"),
    ];

    private static readonly IReadOnlyList<RoadEdge> Roads =
    [
        new("hebbal", "yelahanka", 8.4),
        new("hebbal", "majestic", 7.2),
        new("hebbal", "cubbon", 6.8),
        new("hebbal", "indiranagar", 8.9),
        new("yelahanka", "whitefield", 18.5),
        new("majestic", "cubbon", 2.8),
        new("majestic", "jayanagar", 5.8),
        new("cubbon", "mg_road", 2.1),
        new("cubbon", "jayanagar", 5.2),
        new("cubbon", "koramangala", 6.1),
        new("mg_road", "indiranagar", 4.2),
        new("mg_road", "koramangala", 5.0),
        new("indiranagar", "whitefield", 12.4),
        new("indiranagar", "koramangala", 5.4),
        new("indiranagar", "bellandur", 8.2),
        new("whitefield", "bellandur", 9.6),
        new("jayanagar", "koramangala", 5.4),
        new("jayanagar", "hsr", 7.8),
        new("koramangala", "bellandur", 6.4),
        new("koramangala", "hsr", 3.6),
        new("bellandur", "hsr", 4.9),
        new("bellandur", "ecity", 11.2),
        new("hsr", "ecity", 8.6),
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

    private readonly ConcurrentDictionary<string, RouteResult> _routeCache = new();

    public CityDataResponse GetCityData() => new(Landmarks, Roads, Tiers, BengaluruCenter);

    public Landmark? GetLandmark(string id) =>
        _landmarkById.TryGetValue(id, out var landmark) ? landmark : null;

    public VehicleTier GetTier(string id) =>
        Tiers.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Tiers[2];

    public async Task<RouteResult?> FindShortestRouteAsync(
        string startId,
        string endId,
        MapPoint? customStart = null,
        MapPoint? customEnd = null,
        CancellationToken ct = default)
    {
        var startPt = customStart ?? (GetLandmark(startId) is { } s ? new MapPoint(s.Lat, s.Lng) : null);
        var endPt = customEnd ?? (GetLandmark(endId) is { } e ? new MapPoint(e.Lat, e.Lng) : null);
        if (startPt is null || endPt is null)
            return null;

        if (HaversineKm(startPt, endPt) < 0.08)
            return new RouteResult([startId], [startPt], 0, 0, "local");

        var cacheKey = string.Create(
            CultureInfo.InvariantCulture,
            $"{startPt.Lat:F4},{startPt.Lng:F4}->{endPt.Lat:F4},{endPt.Lng:F4}"
        );

        if (_routeCache.TryGetValue(cacheKey, out var cached))
            return cached;

        // 1. Try real road routing via free OpenStreetMap OSRM server (3s timeout)
        var osrmRoute = await TryFetchOsrmRouteAsync(startId, endId, startPt, endPt, ct);
        if (osrmRoute is not null)
        {
            _routeCache[cacheKey] = osrmRoute;
            return osrmRoute;
        }

        // 2. Fallback to real-coordinate Bengaluru road graph or curved Haversine route
        var fallback = BuildFallbackRoute(startId, endId, startPt, endPt);
        _routeCache[cacheKey] = fallback;
        return fallback;
    }

    public Task<RouteResult?> BuildApproachRouteAsync(
        string pickupId,
        string dropoffId,
        MapPoint? customPickup = null,
        CancellationToken ct = default)
    {
        var pickupPt = customPickup ?? (GetLandmark(pickupId) is { } p ? new MapPoint(p.Lat, p.Lng) : BengaluruCenter);
        var nearbyOrigin = new MapPoint(pickupPt.Lat + 0.011, pickupPt.Lng - 0.013);
        return FindShortestRouteAsync("driver_origin", pickupId, nearbyOrigin, pickupPt, ct);
    }

    public async Task<FareEstimateResponse?> CalculateEstimatesAsync(
        FareEstimateRequest request,
        CancellationToken ct = default)
    {
        var customPickup = request.PickupLat.HasValue && request.PickupLng.HasValue
            ? new MapPoint(request.PickupLat.Value, request.PickupLng.Value)
            : null;
        var customDropoff = request.DropoffLat.HasValue && request.DropoffLng.HasValue
            ? new MapPoint(request.DropoffLat.Value, request.DropoffLng.Value)
            : null;

        if (customPickup is null && customDropoff is null &&
            request.PickupId.Equals(request.DropoffId, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var route = await FindShortestRouteAsync(request.PickupId, request.DropoffId, customPickup, customDropoff, ct);
        if (route is null || route.DistanceKm <= 0)
            return null;

        var surge = Math.Clamp(request.Surge, 1.0, 2.0);
        var normalizedPromo = (request.PromoCode ?? string.Empty).Trim().ToUpperInvariant();
        var hasPromoInput = !string.IsNullOrEmpty(normalizedPromo);
        var promoFound = hasPromoInput && Promos.TryGetValue(normalizedPromo, out var promoDef) ? promoDef : null;

        var estimates = Tiers.Select(tier =>
        {
            var speedAdjustedMin = (int)Math.Round((route.DistanceKm / tier.SpeedKmph) * 60.0);
            var baseMin = route.EstimatedDurationMin is > 0
                ? (int)Math.Round(route.EstimatedDurationMin.Value * (25.0 / tier.SpeedKmph))
                : speedAdjustedMin;
            var durationMin = Math.Max(4, (int)Math.Round(baseMin * (surge > 1.0 ? 1.18 : 1.0)));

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

    public async Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(
        string query,
        CancellationToken ct = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length < 2)
            return [];

        var results = new List<PlaceSearchResult>();

        // Local Bengaluru hub matches first
        foreach (var lm in Landmarks)
        {
            if (lm.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                lm.Area.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                lm.Tag.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(new PlaceSearchResult(lm.Id, lm.Name, lm.Area, lm.Lat, lm.Lng, false));
            }
        }

        // Live OpenStreetMap Nominatim search across India (graceful timeout fallback)
        try
        {
            var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            var encoded = Uri.EscapeDataString(trimmed);
            var url = $"https://nominatim.openstreetmap.org/search?format=json&limit=5&countrycodes=in&q={encoded}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("RideFlow-DotNet-Angular/1.0");

            using var resp = await client.SendAsync(req, ct);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var display = item.GetProperty("display_name").GetString() ?? trimmed;
                        var latStr = item.GetProperty("lat").GetString();
                        var lonStr = item.GetProperty("lon").GetString();
                        if (double.TryParse(latStr, CultureInfo.InvariantCulture, out var lat) &&
                            double.TryParse(lonStr, CultureInfo.InvariantCulture, out var lng))
                        {
                            var parts = display.Split(',', StringSplitOptions.TrimEntries);
                            var shortName = parts.Length > 0 ? parts[0] : display;
                            var area = parts.Length > 1 ? string.Join(", ", parts.Skip(1).Take(2)) : "India";
                            var customId = string.Create(CultureInfo.InvariantCulture, $"osm:{lat:F5},{lng:F5}");
                            results.Add(new PlaceSearchResult(customId, shortName, area, lat, lng, true));
                        }
                    }
                }
            }
        }
        catch
        {
            // Keep local hub matches if external Nominatim is unavailable
        }

        return results.Take(7).ToList();
    }

    public DriverSummary PickDriverForTier(string tierId)
    {
        var candidates = DriverPool.TryGetValue(tierId, out var list) ? list : DriverPool["go"];
        return candidates[Random.Shared.Next(candidates.Length)];
    }

    private async Task<RouteResult?> TryFetchOsrmRouteAsync(
        string startId,
        string endId,
        MapPoint startPt,
        MapPoint endPt,
        CancellationToken ct)
    {
        try
        {
            var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://router.project-osrm.org/route/v1/driving/{startPt.Lng:F6},{startPt.Lat:F6};{endPt.Lng:F6},{endPt.Lat:F6}?overview=full&geometries=geojson"
            );

            using var resp = await client.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
                return null;

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (!doc.RootElement.TryGetProperty("routes", out var routesEl) || routesEl.GetArrayLength() == 0)
                return null;

            var first = routesEl[0];
            var distanceMeters = first.GetProperty("distance").GetDouble();
            var durationSeconds = first.GetProperty("duration").GetDouble();
            var coords = first.GetProperty("geometry").GetProperty("coordinates");

            var points = new List<MapPoint>(coords.GetArrayLength());
            foreach (var coord in coords.EnumerateArray())
            {
                var lng = coord[0].GetDouble();
                var lat = coord[1].GetDouble();
                points.Add(new MapPoint(lat, lng));
            }

            if (points.Count < 2)
                return null;

            var km = Math.Max(0.4, Math.Round(distanceMeters / 1000.0, 1));
            var minutes = Math.Max(4, (int)Math.Round(durationSeconds / 60.0));
            return new RouteResult([startId, endId], points, km, minutes, "osrm");
        }
        catch
        {
            return null;
        }
    }

    private RouteResult BuildFallbackRoute(string startId, string endId, MapPoint startPt, MapPoint endPt)
    {
        // If both endpoints are known Bengaluru hubs, run Dijkstra across road segments
        if (_landmarkById.ContainsKey(startId) && _landmarkById.ContainsKey(endId))
        {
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
                if (double.IsPositiveInfinity(dist[current]) || current == endId) break;
                unvisited.Remove(current);

                foreach (var (to, km) in adj[current])
                {
                    if (!unvisited.Contains(to)) continue;
                    var alt = dist[current] + km;
                    if (alt < dist[to])
                    {
                        dist[to] = alt;
                        prev[to] = current;
                    }
                }
            }

            if (prev.ContainsKey(endId))
            {
                var pathIds = new List<string>();
                var cursor = endId;
                while (true)
                {
                    pathIds.Insert(0, cursor);
                    if (!prev.TryGetValue(cursor, out var parent)) break;
                    cursor = parent;
                }

                var hubPoints = pathIds.Select(id => _landmarkById[id]).Select(l => new MapPoint(l.Lat, l.Lng)).ToList();
                return new RouteResult(pathIds, hubPoints, Math.Round(dist[endId], 1), null, "graph-fallback");
            }
        }

        // Custom pin fallback: realistic road-factor (1.28x straight-line Haversine)
        var straightKm = HaversineKm(startPt, endPt);
        var roadKm = Math.Max(0.8, Math.Round(straightKm * 1.28, 1));
        var mid = new MapPoint(
            (startPt.Lat + endPt.Lat) / 2.0 + (endPt.Lng - startPt.Lng) * 0.08,
            (startPt.Lng + endPt.Lng) / 2.0 - (endPt.Lat - startPt.Lat) * 0.08
        );
        return new RouteResult([startId, endId], [startPt, mid, endPt], roadKm, null, "haversine-fallback");
    }

    private static double HaversineKm(MapPoint a, MapPoint b)
    {
        const double R = 6371.0;
        var dLat = (b.Lat - a.Lat) * Math.PI / 180.0;
        var dLng = (b.Lng - a.Lng) * Math.PI / 180.0;
        var lat1 = a.Lat * Math.PI / 180.0;
        var lat2 = b.Lat * Math.PI / 180.0;
        var sinLat = Math.Sin(dLat / 2.0);
        var sinLng = Math.Sin(dLng / 2.0);
        var h = sinLat * sinLat + Math.Cos(lat1) * Math.Cos(lat2) * sinLng * sinLng;
        return 2.0 * R * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }
}
