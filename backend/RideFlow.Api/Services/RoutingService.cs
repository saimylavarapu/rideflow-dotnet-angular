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
    private static readonly MapPoint TuniCenter = new(17.3610, 82.5433);

    private static readonly IReadOnlyList<Landmark> Landmarks =
    [
        new("tuni_railway", "Tuni Railway Station", "Tuni Town Rd · SCR", 17.3610, 82.5433, "Railway"),
        new("tuni_bus_stand", "Tuni APSRTC Bus Stand", "Bus Stand Rd · NH-16", 17.3686, 82.5432, "Bus Hub"),
        new("tuni_bypass", "Tuni NH-16 Bypass", "NH-16 Highway Junction", 17.3589, 82.5417, "Highway"),
        new("tuni_hospital", "Govt. Area Hospital, Tuni", "Gosha Hospital Rd", 17.3550, 82.5407, "Hospital"),
        new("s_annavaram", "S. Annavaram (Maridamma Temple)", "Tuni Bypass Rd", 17.3604, 82.5405, "Temple"),
        new("payakaraopeta", "Payakaraopeta Town", "Tandava River Bridge", 17.3642, 82.5572, "Twin Town"),
        new("kavalapadu", "Kavalapadu", "Tuni Mandal South", 17.3397, 82.5491, "Residential"),
        new("talupulamma_lova", "Sri Talupulamma Lova Temple", "Lova Hill Rd", 17.3554, 82.5119, "Temple"),
        new("hamsavaram", "Hamsavaram", "NH-16 South Corridor", 17.3162, 82.4897, "Town"),
        new("tetagunta", "Tetagunta", "Tuni Mandal West", 17.3145, 82.4424, "Village Hub"),
        new("d_polavaram", "D. Polavaram", "Kotananduru Rd", 17.4181, 82.5309, "North Tuni"),
        new("annavaram", "Annavaram Temple Town", "Ratnagiri Hill · NH-16", 17.2833, 82.4080, "Pilgrimage"),
        new("kotananduru", "Kotananduru", "Kakinada Dist. North", 17.4826, 82.4890, "Mandal HQ"),
        new("nakkapalli", "Nakkapalli (NH-16)", "Anakapalli Highway", 17.4106, 82.7163, "Highway Town"),
    ];

    private static readonly IReadOnlyList<RoadEdge> Roads =
    [
        new("tuni_railway", "tuni_bus_stand", 1.1),
        new("tuni_railway", "tuni_bypass", 0.9),
        new("tuni_railway", "payakaraopeta", 2.2),
        new("tuni_railway", "kavalapadu", 2.8),
        new("tuni_bus_stand", "payakaraopeta", 2.0),
        new("tuni_bus_stand", "d_polavaram", 6.5),
        new("tuni_bus_stand", "tuni_bypass", 1.4),
        new("tuni_bypass", "s_annavaram", 0.6),
        new("tuni_bypass", "tuni_hospital", 0.8),
        new("s_annavaram", "talupulamma_lova", 4.1),
        new("tuni_hospital", "kavalapadu", 2.4),
        new("tuni_hospital", "hamsavaram", 7.8),
        new("talupulamma_lova", "hamsavaram", 6.4),
        new("talupulamma_lova", "tetagunta", 9.6),
        new("hamsavaram", "tetagunta", 5.8),
        new("hamsavaram", "annavaram", 10.6),
        new("tetagunta", "annavaram", 6.2),
        new("d_polavaram", "kotananduru", 9.2),
        new("payakaraopeta", "nakkapalli", 18.8),
        new("payakaraopeta", "kavalapadu", 3.5),
    ];

    private static readonly IReadOnlyList<VehicleTier> Tiers =
    [
        new("moto", "2W", "Moto", "Quick local bike ride", 1, 2, 20, 7, 1.0m, 30, 28, "Fastest"),
        new("auto", "3W", "Auto", "Doorstep auto-rickshaw", 3, 3, 30, 13, 1.2m, 45, 24, "Popular"),
        new("go", "GO", "RideGo", "Affordable AC hatchbacks", 4, 4, 50, 15, 1.8m, 75, 28, "Best value"),
        new("premier", "PR", "Premier", "Comfort sedans for highway", 4, 5, 75, 20, 2.2m, 110, 32, "Top rated"),
        new("xl", "XL", "RideXL", "Spacious SUVs for family trips", 6, 7, 100, 25, 2.8m, 150, 30, "6 seats"),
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

        // 2. Fallback to real-coordinate Tuni / Andhra Pradesh road graph or curved Haversine route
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
        var nearbyOrigin = new MapPoint(pickupPt.Lat + 0.008, pickupPt.Lng - 0.009);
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

        // Live OpenStreetMap Nominatim search across India (graceful timeout fallback)
        try
        {
            var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            var encoded = Uri.EscapeDataString(trimmed);
            var url = $"https://nominatim.openstreetmap.org/search?format=json&limit=6&countrycodes=in&q={encoded}";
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
