using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Favoritas del usuario autenticado (el usuario sale del token, nunca de la URL).</summary>
[Authorize]
[Route("api/favorites")]
public class FavoritesController(IFavoriteService favorites) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await favorites.GetAsync(userId, ct));
    }

    /// <summary>POST /api/favorites → 201, o 409 si ya era favorita.</summary>
    [HttpPost]
    public async Task<IActionResult> Add([FromBody] AddFavoriteRequest request, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await favorites.AddAsync(userId, request, ct), StatusCodes.Status201Created);
    }

    /// <summary>DELETE /api/favorites/{stationId} → 204, o 404 si no existía.</summary>
    [HttpDelete("{stationId}")]
    public async Task<IActionResult> Remove(string stationId, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await favorites.RemoveAsync(userId, stationId, ct), StatusCodes.Status204NoContent);
    }
}
