using Microsoft.AspNetCore.Mvc;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>
/// Permite a la app comprobar que el servidor responde (Ajustes y búsqueda automática del servidor).
/// También dice si el catálogo externo funciona: "ok", "degradado" o "caido" (entonces se usan
/// la copia guardada y las emisoras de reserva).
/// </summary>
[Route("api/health")]
public class HealthController(AppDbContext db, RadioBrowserHealth radioBrowser) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var dbOk = await db.Database.CanConnectAsync(ct);
        return Ok(new
        {
            status = "ok",
            service = "RadioFreeDAM.Api",
            database = dbOk ? "ok" : "error",
            catalog = radioBrowser.Status,
            serverTime = DateTime.UtcNow
        });
    }
}
