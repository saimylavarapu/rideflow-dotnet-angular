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
    public ActionResult<RouteResult> GetRoute([FromQuery] string from, [FromQuery] string to)
    {
        var route = routingService.FindShortestRoute(from, to);
        return route is null
            ? BadRequest(new { error = "Invalid pickup or drop-off location ID." })
            : Ok(route);
    }
}
