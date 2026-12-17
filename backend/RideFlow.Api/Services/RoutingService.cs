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
    private static readonly MapPoint TuniCenter = new(17.3590, 82.5430);
    public double ServiceRadiusKm => 4.0;

    private static readonly IReadOnlyList<Landmark> Landmarks =
    [
        new("tuni_railway", "Tuni Railway Station", "Tuni Town Rd · SCR", 17.36104, 82.54332, "Railway"),
        new("tuni_bus_stand", "Tuni APSRTC Bus Stand", "Bus Stand Rd · NH-16", 17.36856, 82.54323, "Bus Hub"),
        new("tuni_bypass", "Tuni NH-16 Bypass", "NH-16 Service Rd", 17.35891, 82.54169, "Highway"),
        new("s_annavaram", "S. Annavaram (Maridamma Temple)", "Tuni Bypass Rd", 17.36036, 82.54052, "Temple"),
        new("post_office_st", "Post Office Street", "Tuni Main Center", 17.35863, 82.54434, "Market"),
        new("pedda_veedhi", "Pedda Veedhi", "Old Town · Tuni Urban", 17.35909, 82.54804, "Town Center"),
        new("bellapu_veedhi", "Bellapu Veedhi", "Tuni Urban East", 17.35852, 82.54794, "Residential"),
        new("raja_ground", "Raja Ground", "Tuni–Paltheru Rd", 17.35598, 82.54170, "Landmark"),
        new("tuni_hospital", "Govt. Area Hospital, Tuni", "Gosha Hospital Rd", 17.35496, 82.54128, "Hospital"),
        new("durgadas_st", "Durgadas Street", "Red Convent Area", 17.35408, 82.54381, "Residential"),
        new("sri_prakash", "Sri Prakash Vidya Niketan", "Red Convent Rd, Tuni", 17.35440, 82.54409, "School"),
        new("samithi_office", "Samithi Office Street", "Tuni Mandal Office", 17.35348, 82.54389, "Govt Hub"),
        new("tuni_town_rd", "Tuni Town Road (West)", "Tuni Urban West", 17.35680, 82.53782, "Commercial"),
        new("tuni_urban_south", "Tuni Urban South", "Kakinada Rd Side", 17.35309, 82.53523, "Residential"),
    ];

    private static readonly IReadOnlyList<RoadEdge> Roads =
    [
        new("tuni_bus_stand", "tuni_railway", 1.1),
        new("tuni_bus_stand", "tuni_bypass", 1.3),
        new("tuni_bus_stand", "pedda_veedhi", 1.5),
        new("tuni_railway", "tuni_bypass", 0.5),
        new("tuni_railway", "post_office_st", 0.6),
        new("tuni_railway", "s_annavaram", 0.6),
        new("tuni_bypass", "s_annavaram", 0.4),
        new("tuni_bypass", "raja_ground", 0.6),
        new("tuni_bypass", "tuni_town_rd", 0.8),
        new("s_annavaram", "tuni_town_rd", 0.7),
        new("post_office_st", "pedda_veedhi", 0.6),
        new("post_office_st", "raja_ground", 0.7),
        new("post_office_st", "durgadas_st", 0.8),
        new("pedda_veedhi", "bellapu_veedhi", 0.3),
        new("bellapu_veedhi", "sri_prakash", 0.9),
        new("raja_ground", "tuni_hospital", 0.4),
        new("raja_ground", "tuni_town_rd", 0.7),
        new("tuni_hospital", "durgadas_st", 0.6),
        new("tuni_hospital", "tuni_urban_south", 1.1),
        new("durgadas_st", "sri_prakash", 0.3),
        new("durgadas_st", "samithi_office", 0.4),
        new("sri_prakash", "samithi_office", 0.4),
        new("tuni_town_rd", "tuni_urban_south", 0.9),
    ];

    private static readonly IReadOnlyList<VehicleTier> Tiers =
    [
        new("moto", "2W", "Moto", "Quick Tuni street bike ride", 1, 2, 20, 7, 1.0m, 25, 24, "Fastest"),
        new("auto", "3W", "Auto", "Doorstep Tuni auto-rickshaw", 3, 3, 25, 12, 1.2m, 35, 20, "Popular"),
        new("go", "GO", "RideGo", "Affordable AC hatchbacks", 4, 4, 45, 15, 1.8m, 65, 22, "Best value"),
        new("premier", "PR", "Premier", "Comfort AC sedans", 4, 5, 70, 19, 2.2m, 95, 24, "Top rated"),
        new("xl", "XL", "RideXL", "Spacious family SUVs", 6, 7, 95, 24, 2.6m, 130, 22, "6 seats"),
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
            new("Srinivas Rao", 4.90, 1420, "Honda Activa 6G", "AP-05-HT-2291"),
            new("Suresh Babu", 4.91, 980, "TVS Apache RTR", "AP-39-JK-8140"),
        ],
        ["auto"] =
        [
            new("Ramesh Naidu", 4.88, 3120, "Bajaj RE Compact Auto", "AP-05-AD-3094"),
            new("Venkatesh K.", 4.89, 2450, "Piaggio Ape Auto", "AP-05-AC-6612"),
        ],
        ["go"] =
        [
            new("Kiran Kumar", 4.93, 2180, "Maruti Suzuki WagonR", "AP-05-AG-7712"),
            new("Prasad Reddy", 4.87, 1640, "Hyundai Grand i10", "AP-39-MD-5520"),
        ],
        ["premier"] =
        [
            new("Arjun Nair", 4.96, 3410, "Maruti Suzuki Dzire", "AP-05-RF-4821"),
            new("Satish Varma", 4.94, 2890, "Honda Amaze VX", "AP-05-MZ-9033"),
        ],
        ["xl"] =
        [
            new("Nageswara Rao", 4.95, 1920, "Toyota Innova Crysta", "AP-05-XL-1188"),
            new("Imran Shaik", 4.90, 2310, "Maruti Ertiga ZXi", "AP-39-MJ-7410"),
        ],
    };

    private readonly Dictionary<string, Landmark> _landmarkById =
        Landmarks.ToDictionary(l => l.Id, StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, RouteResult> _routeCache = new();

    public bool IsInsideServiceArea(MapPoint point) =>
        HaversineKm(TuniCenter, point) <= ServiceRadiusKm;

    public CityDataResponse GetCityData() => new(Landmarks, Roads, Tiers, TuniCenter);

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

        if (!IsInsideServiceArea(startPt) || !IsInsideServiceArea(endPt))
            return null;

        if (HaversineKm(startPt, endPt) < 0.05)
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

        // 2. Fallback to real-coordinate inside-Tuni street graph or Haversine route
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
        var pickupPt = customPickup ?? (GetLandmark(pickupId) is { } p ? new MapPoint(p.Lat, p.Lng) : TuniCenter);
        var nearbyOrigin = new MapPoint(pickupPt.Lat + 0.0025, pickupPt.Lng - 0.0025);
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

        // Local Tuni / Andhra Pradesh hub matches first
        foreach (var lm in Landmarks)
        {
            if (lm.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                lm.Area.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                lm.Tag.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(new PlaceSearchResult(lm.Id, lm.Name, lm.Area, lm.Lat, lm.Lng, false));
            }
        }

        // Live OpenStreetMap Nominatim search strictly bounded inside Tuni town (4 km geofence)
        try
        {
            var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            var encoded = Uri.EscapeDataString(trimmed);
            var url = $"https://nominatim.openstreetmap.org/search?format=json&limit=6&countrycodes=in&viewbox=82.505,17.390,82.575,17.325&bounded=1&q={encoded}";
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
                            double.TryParse(lonStr, CultureInfo.InvariantCulture, out var lng) &&
                            IsInsideServiceArea(new MapPoint(lat, lng)))
                        {
                            var parts = display.Split(',', StringSplitOptions.TrimEntries);
                            var shortName = parts.Length > 0 ? parts[0] : display;
                            var area = parts.Length > 1 ? string.Join(", ", parts.Skip(1).Take(2)) : "Tuni";
                            var customId = string.Create(CultureInfo.InvariantCulture, $"osm:{lat:F5},{lng:F5}");
                            results.Add(new PlaceSearchResult(customId, shortName, area, lat, lng, true));
                        }
                    }
                }
            }
        }
        catch
        {
            // Keep local Tuni hub matches if external Nominatim is unavailable
        }

        return results.Take(8).ToList();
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
        // If both endpoints are known Tuni / Andhra Pradesh hubs, run Dijkstra across road segments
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
