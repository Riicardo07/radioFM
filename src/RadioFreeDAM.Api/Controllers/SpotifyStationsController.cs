using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Emisoras creadas por el usuario a partir de links de Spotify.</summary>
[Authorize]
[Route("api/spotify-stations")]
public class SpotifyStationsController(ISpotifyStationService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await service.GetAsync(userId, ct));
    }

    /// <summary>POST { "url": "https://open.spotify.com/playlist/..." } → 201, 400, 404, 409, 502.</summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.External)]
    public async Task<IActionResult> Add([FromBody] AddSpotifyStationRequest request, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await service.AddAsync(userId, request, ct), StatusCodes.Status201Created);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await service.RemoveAsync(userId, id, ct), StatusCodes.Status204NoContent);
    }
}
