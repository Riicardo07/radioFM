using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace RadioFreeDAM.Api.Services;

public class RadioBrowserOptions
{
    /// <summary>Servidores espejo por defecto (si appsettings no indica ninguno).</summary>
    public static readonly string[] DefaultServers =
    [
        "https://de1.api.radio-browser.info",
        "https://de2.api.radio-browser.info",
        "https://fi1.api.radio-browser.info",
        "https://at1.api.radio-browser.info"
    ];

    // Vacía por defecto: si tuviera valores, la configuración los AÑADIRÍA en vez de sustituirlos.
    public List<string> Servers { get; set; } = new();
    public int CacheMinutes { get; set; } = 5;
    public int DefaultLimit { get; set; } = 60;
}

/// <summary>Formato original de una emisora en Radio Browser. Solo lo conoce la API.</summary>
public class RadioBrowserStation
{
    [JsonPropertyName("stationuuid")] public string StationUuid { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("url_resolved")] public string? UrlResolved { get; set; }
    [JsonPropertyName("homepage")] public string? Homepage { get; set; }
    [JsonPropertyName("favicon")] public string? Favicon { get; set; }
    [JsonPropertyName("tags")] public string? Tags { get; set; }
    [JsonPropertyName("country")] public string? Country { get; set; }
    [JsonPropertyName("codec")] public string? Codec { get; set; }
    [JsonPropertyName("bitrate")] public int Bitrate { get; set; }
    [JsonPropertyName("clickcount")] public int ClickCount { get; set; }
    [JsonPropertyName("lastcheckok")] public int LastCheckOk { get; set; }
    [JsonPropertyName("clicktrend")] public int ClickTrend { get; set; }
    [JsonPropertyName("votes")] public int Votes { get; set; }
    [JsonPropertyName("state")] public string? State { get; set; }
    [JsonPropertyName("countrycode")] public string? CountryCode { get; set; }
    [JsonPropertyName("geo_lat")] public double? GeoLat { get; set; }
    [JsonPropertyName("geo_long")] public double? GeoLong { get; set; }
}

public class RadioBrowserException(string message, Exception? inner = null) : Exception(message, inner);

public interface IRadioBrowserClient
{
    Task<List<RadioBrowserStation>> SearchAsync(string? name, string? tag, string? countryCode, int limit, CancellationToken ct = default);

    /// <summary>Búsqueda con parámetros libres de Radio Browser (p. ej. countrycode, state, has_geo_info).</summary>
    Task<List<RadioBrowserStation>> SearchAsync(IDictionary<string, string> parameters, CancellationToken ct = default);
}

/// <summary>
/// Estado compartido de Radio Browser (una sola instancia para toda la API):
/// - Recuerda qué servidor espejo funcionó la última vez para empezar por él.
/// - "Cortacircuitos": tras varios fallos seguidos deja de intentarlo un rato y la API responde al
///   momento con la caché o las emisoras de reserva, en vez de hacer esperar a la app.
/// </summary>
public class RadioBrowserHealth(TimeProvider? time = null)
{
    public const int FailuresToOpen = 3;
    public static readonly TimeSpan OpenTime = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _lock = new();
    private int _failures;
    private DateTimeOffset _openUntil = DateTimeOffset.MinValue;

    /// <summary>Índice del último servidor que respondió bien.</summary>
    public int PreferredServer { get; private set; }

    /// <summary>true mientras no se debe molestar a Radio Browser.</summary>
    public bool IsOpen
    {
        get { lock (_lock) return _time.GetUtcNow() < _openUntil; }
    }

    /// <summary>"ok", "degradado" (fallando) o "caido" (cortacircuitos abierto).</summary>
    public string Status
    {
        get
        {
            lock (_lock)
                return _time.GetUtcNow() < _openUntil ? "caido" : _failures > 0 ? "degradado" : "ok";
        }
    }

    public void ReportSuccess(int serverIndex)
    {
        lock (_lock)
        {
            _failures = 0;
            _openUntil = DateTimeOffset.MinValue;
            PreferredServer = serverIndex;
        }
    }

    public void ReportFailure()
    {
        lock (_lock)
        {
            if (++_failures >= FailuresToOpen) _openUntil = _time.GetUtcNow().Add(OpenTime);
        }
    }
}

/// <summary>
/// Cliente HTTP de la API externa Radio Browser (https://api.radio-browser.info).
/// Prueba varios servidores espejo (empezando por el último que funcionó), con un tiempo máximo
/// por servidor, y no insiste si Radio Browser está caído (ver <see cref="RadioBrowserHealth"/>).
/// </summary>
public class RadioBrowserClient(
    HttpClient http,
    IOptions<RadioBrowserOptions> options,
    RadioBrowserHealth health,
    ILogger<RadioBrowserClient> logger) : IRadioBrowserClient
{
    private static readonly TimeSpan PerServerTimeout = TimeSpan.FromSeconds(5);
    private readonly RadioBrowserOptions _opt = options.Value;

    public async Task<List<RadioBrowserStation>> SearchAsync(string? name, string? tag, string? countryCode, int limit, CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"limit={limit}",
            "hidebroken=true",
            "order=clickcount",
            "reverse=true"
        };
        if (!string.IsNullOrWhiteSpace(name)) query.Add("name=" + Uri.EscapeDataString(name.Trim()));
        if (!string.IsNullOrWhiteSpace(tag)) query.Add("tag=" + Uri.EscapeDataString(tag.Trim()));
        if (!string.IsNullOrWhiteSpace(countryCode)) query.Add("countrycode=" + Uri.EscapeDataString(countryCode.Trim()));

        return await GetAsync("/json/stations/search?" + string.Join('&', query), ct);
    }

    public Task<List<RadioBrowserStation>> SearchAsync(IDictionary<string, string> parameters, CancellationToken ct = default)
    {
        var query = new Dictionary<string, string>(parameters) { ["hidebroken"] = "true" };
        var path = "/json/stations/search?" + string.Join('&',
            query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        return GetAsync(path, ct);
    }

    private async Task<List<RadioBrowserStation>> GetAsync(string path, CancellationToken ct)
    {
        if (health.IsOpen)
            throw new RadioBrowserException("Radio Browser no está disponible ahora mismo.");

        IReadOnlyList<string> servers = _opt.Servers.Count > 0 ? _opt.Servers : RadioBrowserOptions.DefaultServers;
        Exception? last = null;

        for (var i = 0; i < servers.Count; i++)
        {
            var index = (health.PreferredServer + i) % servers.Count;
            var server = servers[index];
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(PerServerTimeout);
                var result = await http.GetFromJsonAsync<List<RadioBrowserStation>>(server.TrimEnd('/') + path, timeout.Token);
                health.ReportSuccess(index);
                return result ?? new List<RadioBrowserStation>();
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException
                                           or System.Text.Json.JsonException)
            {
                if (ct.IsCancellationRequested) throw;
                last = ex;
                logger.LogWarning("Radio Browser no responde en {Server}: {Message}", server, ex.Message);
            }
        }

        health.ReportFailure();
        throw new RadioBrowserException("No se pudo obtener el catálogo de emisoras de Radio Browser.", last);
    }
}
