using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>Error de comunicación con la API, con un mensaje listo para enseñar al usuario.</summary>
public class ApiException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = status;
    public bool IsUnauthorized => StatusCode == HttpStatusCode.Unauthorized;
    public bool IsConflict => StatusCode == HttpStatusCode.Conflict;
    public bool IsNotFound => StatusCode == HttpStatusCode.NotFound;
}

/// <summary>
/// Único punto de la app que hace peticiones HTTP a nuestra API.
/// Añade el token, convierte JSON y traduce los fallos de red a mensajes claros.
/// </summary>
public class ApiClient(SettingsService settings, SessionService session)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Se lanza cuando la API rechaza el token (sesión caducada o usuario borrado).</summary>
    public event EventHandler? SessionExpired;

    public Task<T> GetAsync<T>(string path, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Get, path, null, ct);

    public Task<T> PostAsync<T>(string path, object body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Post, path, body, ct);

    public Task DeleteAsync(string path, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Delete, path, null, ct);

    /// <summary>Comprueba si el servidor responde en la URL indicada (pantalla Ajustes).</summary>
    public async Task<bool> PingAsync(string baseUrl, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            using var res = await _http.GetAsync(SettingsService.Normalize(baseUrl) + "/api/health", cts.Token);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
            throw new ApiException("No hay conexión a internet.");

        using var request = new HttpRequestMessage(method, settings.ApiBaseUrl + path);
        if (session.Token is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Json);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiException("El servidor tarda demasiado en responder. Inténtalo de nuevo.");
        }
        catch (HttpRequestException)
        {
            throw new ApiException(
                $"No se puede conectar con el servidor ({settings.ApiBaseUrl}). " +
                "Comprueba que la API está arrancada y la dirección en Ajustes.");
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object))
                    return default!;
                var result = await response.Content.ReadFromJsonAsync<T>(Json, ct);
                return result ?? throw new ApiException("Respuesta vacía del servidor.");
            }

            var message = await ReadErrorMessageAsync(response, ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized && session.Token is not null)
                SessionExpired?.Invoke(this, EventArgs.Empty);

            throw new ApiException(message, response.StatusCode);
        }
    }

    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(Json, ct);
            if (!string.IsNullOrWhiteSpace(error?.Message)) return error.Message!;
        }
        catch { /* el cuerpo no era JSON */ }

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Tu sesión ha caducado. Vuelve a iniciar sesión.",
            HttpStatusCode.BadGateway => "El catálogo de emisoras no está disponible ahora mismo.",
            HttpStatusCode.NotFound => "No encontrado.",
            _ => $"Error del servidor ({(int)response.StatusCode})."
        };
    }
}
