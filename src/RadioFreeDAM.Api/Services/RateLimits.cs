namespace RadioFreeDAM.Api.Services;

/// <summary>Nombres de las políticas de límite de peticiones.</summary>
public static class RateLimits
{
    /// <summary>Login, registro y operaciones de cuenta: 10 por minuto y por IP.</summary>
    public const string Auth = "auth";

    /// <summary>Endpoints que hacen peticiones a servicios externos: 40 por minuto y por usuario.</summary>
    public const string External = "external";
}
