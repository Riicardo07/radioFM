using Microsoft.AspNetCore.Mvc;
using RadioFreeDAM.Api.Data;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Permite a la app comprobar que el servidor responde (pantalla de Ajustes).</summary>
[Route("api/health")]
public class HealthController(AppDbContext db) : ApiControllerBase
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
            serverTime = DateTime.UtcNow
        });
    }
}
