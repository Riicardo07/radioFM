using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Controllers;

/// <summary>Utilidades comunes: traducir ServiceResult a respuestas HTTP y leer el usuario del token.</summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected int? CurrentUserId
    {
        get
        {
            var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
            return int.TryParse(sub, out var id) ? id : null;
        }
    }

    protected IActionResult FromResult<T>(ServiceResult<T> result, int successStatus = StatusCodes.Status200OK)
    {
        if (result.Success)
            return successStatus == StatusCodes.Status204NoContent
                ? NoContent()
                : StatusCode(successStatus, result.Value);

        var status = result.Error switch
        {
            ServiceError.Validation => StatusCodes.Status400BadRequest,
            ServiceError.Unauthorized => StatusCodes.Status401Unauthorized,
            ServiceError.NotFound => StatusCodes.Status404NotFound,
            ServiceError.Conflict => StatusCodes.Status409Conflict,
            ServiceError.TooManyRequests => StatusCodes.Status429TooManyRequests,
            ServiceError.External => StatusCodes.Status502BadGateway,
            _ => StatusCodes.Status500InternalServerError
        };
        return StatusCode(status, new ErrorResponse(result.Message));
    }
}
