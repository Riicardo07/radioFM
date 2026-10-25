using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

[Route("api/auth")]
public class AuthController(IAuthService auth) : ApiControllerBase
{
    /// <summary>POST /api/auth/register → 201 con token, 400 si los datos no son válidos, 409 si el correo ya existe.</summary>
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct) =>
        FromResult(await auth.RegisterAsync(request, ct), StatusCodes.Status201Created);

    /// <summary>POST /api/auth/login → 200 con token o 401.</summary>
    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct) =>
        FromResult(await auth.LoginAsync(request, ct));

    /// <summary>GET /api/auth/me → datos del usuario del token (sirve para validar una sesión recordada).</summary>
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await auth.GetUserAsync(userId, ct));
    }
}
