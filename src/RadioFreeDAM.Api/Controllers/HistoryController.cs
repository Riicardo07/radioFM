using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Historial de escucha del usuario autenticado.</summary>
[Authorize]
[Route("api/history")]
public class HistoryController(IHistoryService history) : ApiControllerBase
{
    /// <summary>GET /api/history?limit=30 → últimas emisoras escuchadas (más reciente primero).</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int? limit, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await history.GetAsync(userId, limit, ct));
    }

    /// <summary>POST /api/history → registra una escucha (crea o actualiza la entrada).</summary>
    [HttpPost]
    public async Task<IActionResult> Record([FromBody] RecordPlayRequest request, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await history.RecordAsync(userId, request, ct));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await history.RemoveAsync(userId, id, ct), StatusCodes.Status204NoContent);
    }

    /// <summary>DELETE /api/history → borra todo el historial.</summary>
    [HttpDelete]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await history.ClearAsync(userId, ct), StatusCodes.Status204NoContent);
    }
}
