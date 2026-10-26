using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Catálogo de emisoras. La app pregunta aquí; nosotros preguntamos a Radio Browser.</summary>
[Route("api/stations")]
public class StationsController(IStationService stations, INearbyService nearby, INowPlayingService nowPlaying) : ApiControllerBase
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

    /// <summary>
    /// GET /api/stations/nearby?lat=40.41&amp;lon=-3.70 → lo más escuchado ahora cerca del usuario.
    /// Sin lat/lon se usa la ubicación aproximada por IP.
    /// </summary>
    [Authorize]
    [EnableRateLimiting(RateLimits.External)]
    [HttpGet("nearby")]
    public async Task<IActionResult> Nearby([FromQuery] double? lat, [FromQuery] double? lon, CancellationToken ct) =>
        FromResult(await nearby.GetAsync(lat, lon, HttpContext.Connection.RemoteIpAddress, ct));

    /// <summary>GET /api/stations/nowplaying?url=... → canción que suena ahora (si la emisora la envía).</summary>
    [Authorize]
    [EnableRateLimiting(RateLimits.External)]
    [HttpGet("nowplaying")]
    public async Task<IActionResult> NowPlaying([FromQuery] string? url, CancellationToken ct) =>
        FromResult(await nowPlaying.GetAsync(url, ct));
}
