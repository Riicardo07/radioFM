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
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct) =>
        FromResult(await auth.RegisterAsync(request, ct), StatusCodes.Status201Created);

    /// <summary>POST /api/auth/login → 200 con token, 401, o 429 si la cuenta está bloqueada.</summary>
    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Auth)]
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

    /// <summary>POST /api/auth/change-password → nuevo token; los anteriores dejan de valer.</summary>
    [Authorize]
    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await auth.ChangePasswordAsync(userId, request, ct));
    }

    /// <summary>POST /api/auth/logout-all → cierra la sesión en todos los dispositivos.</summary>
    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await auth.LogoutEverywhereAsync(userId, ct), StatusCodes.Status204NoContent);
    }

    /// <summary>GET /api/auth/activity → últimos inicios de sesión, intentos fallidos y cambios de la cuenta.</summary>
    [Authorize]
    [HttpGet("activity")]
    public async Task<IActionResult> Activity(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await auth.GetActivityAsync(userId, ct));
    }

    /// <summary>POST /api/auth/delete-account { password } → borra la cuenta y todos sus datos.</summary>
    [Authorize]
    [HttpPost("delete-account")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountRequest request, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Unauthorized(new ErrorResponse("Token no válido."));
        return FromResult(await auth.DeleteAccountAsync(userId, request, ct), StatusCodes.Status204NoContent);
    }
}
