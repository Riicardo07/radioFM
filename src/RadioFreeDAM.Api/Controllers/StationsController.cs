using Microsoft.AspNetCore.Mvc;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Catálogo de emisoras. La app pregunta aquí; nosotros preguntamos a Radio Browser.</summary>
[Route("api/stations")]
public class StationsController(IStationService stations) : ApiControllerBase
{
    /// <summary>
    /// GET /api/stations?search=los40&amp;genre=rap&amp;country=ES&amp;limit=50
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] string? search,
        [FromQuery] string? genre,
        [FromQuery] string? country,
        [FromQuery] int? limit,
        CancellationToken ct) =>
        FromResult(await stations.SearchAsync(search, genre, country, limit, ct));

    /// <summary>GET /api/stations/genres → géneros disponibles (incluye Rap / Hip-Hop).</summary>
    [HttpGet("genres")]
    public IActionResult Genres() => Ok(stations.GetGenres());
}
