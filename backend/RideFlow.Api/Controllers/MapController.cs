using Microsoft.AspNetCore.Mvc;
using RideFlow.Api.Dtos;
using RideFlow.Api.Models;
using RideFlow.Api.Services;

namespace RideFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class MapController(IRoutingService routingService) : ControllerBase
{
    [HttpGet("city-data")]
    [ProducesResponseType(typeof(CityDataResponse), StatusCodes.Status200OK)]
    public ActionResult<CityDataResponse> GetCityData() => Ok(routingService.GetCityData());

    [HttpGet("route")]
    [ProducesResponseType(typeof(RouteResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RouteResult>> GetRoute(
        [FromQuery] string from,
        [FromQuery] string to,
        CancellationToken ct)
    {
        var route = await routingService.FindShortestRouteAsync(from, to, ct: ct);
        return route is null
            ? BadRequest(new { error = "Invalid pickup or drop-off location ID." })
            : Ok(route);
    }

    [HttpGet("search")]
    [ProducesResponseType(typeof(IReadOnlyList<PlaceSearchResult>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlaceSearchResult>>> SearchPlaces(
        [FromQuery] string q,
        CancellationToken ct)
    {
        var places = await routingService.SearchPlacesAsync(q, ct);
        return Ok(places);
    }
}
