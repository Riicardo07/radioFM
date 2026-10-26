namespace RadioFreeDAM.Api.Services;

public enum ServiceError
{
    None,
    Validation,   // 400
    Unauthorized, // 401
    NotFound,     // 404
    Conflict,     // 409
    TooManyRequests, // 429 (cuenta bloqueada temporalmente)
    External      // 502 (fallo de Radio Browser)
}

/// <summary>
/// Resultado de una operación de negocio. Los servicios no conocen HTTP:
/// devuelven éxito o un tipo de error, y el controlador lo traduce a un código de estado.
/// </summary>
public class ServiceResult<T>
{
    public bool Success => Error == ServiceError.None;
    public T? Value { get; private init; }
    public ServiceError Error { get; private init; }
    public string Message { get; private init; } = string.Empty;

    public static ServiceResult<T> Ok(T value) => new() { Value = value };
    public static ServiceResult<T> Fail(ServiceError error, string message) => new() { Error = error, Message = message };
}
