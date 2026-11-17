using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.Services;

/// <summary>Error de comunicación con la API, con un mensaje listo para enseñar al usuario.</summary>
public class ApiException(string message, HttpStatusCode? status = null, bool unavailable = false) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = status;
    public bool IsUnauthorized => StatusCode == HttpStatusCode.Unauthorized;
    public bool IsConflict => StatusCode == HttpStatusCode.Conflict;
    public bool IsNotFound => StatusCode == HttpStatusCode.NotFound;

    /// <summary>
    /// El servidor no está disponible (sin red, apagado, tarda demasiado o error 5xx) o la función
    /// necesita una cuenta. Las pantallas usan entonces los datos guardados en el dispositivo.
    /// </summary>
    public bool IsUnavailable { get; } = unavailable;
}

/// <summary>Qué hacer con la copia local de una respuesta GET.</summary>
public enum CacheMode
{
    /// <summary>Guardar cada respuesta buena y usarla si el servidor no responde.</summary>
    Fallback,

    /// <summary>Sin copia local (datos en tiempo real, como la canción que suena).</summary>
    None
}

/// <summary>
/// Único punto de la app que hace peticiones HTTP a nuestra API.
/// Añade el token, convierte JSON, traduce los fallos de red a mensajes claros y, si el servidor
/// no responde, devuelve la última respuesta guardada (cifrada) en el dispositivo.
/// </summary>
public class ApiClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Endpoints que funcionan sin cuenta (modo invitado).</summary>
    private static readonly string[] PublicPaths = ["/api/stations?", "/api/stations/genres", "/api/health", "/api/auth/login", "/api/auth/register"];

    private static readonly TimeSpan NormalTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan OfflineTimeout = TimeSpan.FromSeconds(4);

    private readonly SettingsService _settings;
    private readonly SessionService _session;
    private readonly ServerStatus _status;
    private readonly LocalStore _store;
    private readonly HttpClient _http;

    public ApiClient(SettingsService settings, SessionService session, ServerStatus status, LocalStore store)
    {
        _settings = settings;
        _session = session;
        _status = status;
        _store = store;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // Identifica el dispositivo en la actividad de la cuenta ("Cuenta y seguridad").
        if (!_http.DefaultRequestHeaders.UserAgent.TryParseAdd(UserAgent()))
            _http.DefaultRequestHeaders.UserAgent.TryParseAdd("RadioFreeDAM/1.0");
    }

    /// <summary>Se lanza cuando la API rechaza el token (sesión caducada o usuario borrado).</summary>
    public event EventHandler? SessionExpired;

    public async Task<T> GetAsync<T>(string path, CancellationToken ct = default, CacheMode cache = CacheMode.Fallback, string? cacheKey = null) =>
        (await GetWithSourceAsync<T>(path, ct, cache, cacheKey)).Value;

    /// <summary>Como GetAsync, pero dice si el dato viene de la copia guardada (sin conexión).</summary>
    public async Task<(T Value, bool FromCache)> GetWithSourceAsync<T>(string path, CancellationToken ct = default,
        CacheMode cache = CacheMode.Fallback, string? cacheKey = null)
    {
        var scope = IsPublic(path) ? LocalStore.PublicScope : _session.StorageScope;
        var key = "GET " + (cacheKey ?? path);

        // Sin conexión y con copia guardada: respuesta inmediata (la reconexión la vigila ConnectionMonitor).
        if (cache == CacheMode.Fallback && _status.IsOffline)
        {
            var saved = await _store.ReadAsync<T>(scope, key);
            if (saved is not null) return (saved, true);
        }

        try
        {
            var value = await SendAsync<T>(HttpMethod.Get, path, null, ct);
            if (cache == CacheMode.Fallback) _ = _store.WriteAsync(scope, key, value);
            return (value, false);
        }
        catch (ApiException ex) when (ex.IsUnavailable && cache == CacheMode.Fallback)
        {
            var saved = await _store.ReadAsync<T>(scope, key);
            if (saved is not null) return (saved, true);
            throw;
        }
    }

    public Task<T> PostAsync<T>(string path, object body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Post, path, body, ct);

    public Task DeleteAsync(string path, CancellationToken ct = default) =>
        SendAsync<object?>(HttpMethod.Delete, path, null, ct);

    /// <summary>Comprueba si el servidor responde en la URL indicada (Ajustes y búsqueda automática).</summary>
    public async Task<bool> PingAsync(string baseUrl, CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var res = await _http.GetAsync(SettingsService.Normalize(baseUrl) + "/api/health", cts.Token);
            if (!res.IsSuccessStatusCode) return false;
            // Debe ser NUESTRA API, no cualquier servidor que conteste en ese puerto.
            var body = await res.Content.ReadAsStringAsync(cts.Token);
            return body.Contains("RadioFreeDAM.Api", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsPublic(string path) =>
        PublicPaths.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase) || path == p.TrimEnd('?'));

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (_session.IsGuest && !IsPublic(path))
            throw new ApiException("Para esto necesitas una cuenta. Inicia sesión o crea una cuenta gratis.", unavailable: true);

        if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
        {
            _status.MarkOffline();
            throw new ApiException("No hay conexión a internet.", unavailable: true);
        }

        using var request = new HttpRequestMessage(method, _settings.ApiBaseUrl + path);
        if (_session.Token is { } token)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: Json);

        // Con el servidor caído no hacemos esperar: el tiempo máximo es mucho más corto.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_status.IsOffline ? OfflineTimeout : NormalTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _status.MarkOffline();
            throw new ApiException("El servidor tarda demasiado en responder. Inténtalo de nuevo.", unavailable: true);
        }
        catch (HttpRequestException)
        {
            _status.MarkOffline();
            throw new ApiException(
                $"No se puede conectar con el servidor ({_settings.ApiBaseUrl}). " +
                "Comprueba que la API está arrancada o pulsa «Buscar servidor» en Ajustes.", unavailable: true);
        }

        using (response)
        {
            _status.MarkOnline();

            if (response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object))
                    return default!;
                var result = await response.Content.ReadFromJsonAsync<T>(Json, ct);
                return result ?? throw new ApiException("Respuesta vacía del servidor.");
            }

            var message = await ReadErrorMessageAsync(response, ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized && _session.Token is not null)
                SessionExpired?.Invoke(this, EventArgs.Empty);

            throw new ApiException(message, response.StatusCode, unavailable: (int)response.StatusCode >= 500);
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
            HttpStatusCode.TooManyRequests => "Demasiadas peticiones. Espera un minuto y vuelve a probar.",
            HttpStatusCode.BadGateway => "El catálogo de emisoras no está disponible ahora mismo.",
            HttpStatusCode.NotFound => "No encontrado.",
            _ => $"Error del servidor ({(int)response.StatusCode})."
        };
    }

    /// <summary>"RadioFreeDAM/1.1 (Android 14; Phone; Physical)" → solo plataforma y tipo de dispositivo.</summary>
    private static string UserAgent()
    {
        try
        {
            var version = AppInfo.Current.VersionString;
            var platform = DeviceInfo.Platform.ToString();
            var os = DeviceInfo.VersionString;
            var idiom = DeviceInfo.Idiom.ToString();
            var kind = DeviceInfo.DeviceType == DeviceType.Virtual ? "Emulator" : "Physical";
            return $"RadioFreeDAM/{version} ({platform} {os}; {idiom}; {kind})";
        }
        catch
        {
            return "RadioFreeDAM/1.0";
        }
    }
}
