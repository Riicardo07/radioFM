using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace RadioFreeDAM.Api.Services;

public class RadioBrowserOptions
{
    public List<string> Servers { get; set; } = new() { "https://de1.api.radio-browser.info" };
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
}

public class RadioBrowserException(string message, Exception? inner = null) : Exception(message, inner);

public interface IRadioBrowserClient
{
    Task<List<RadioBrowserStation>> SearchAsync(string? name, string? tag, string? countryCode, int limit, CancellationToken ct = default);
}

/// <summary>
/// Cliente HTTP de la API externa Radio Browser (https://api.radio-browser.info).
/// Prueba varios servidores espejo por si alguno no responde.
/// </summary>
public class RadioBrowserClient(HttpClient http, IOptions<RadioBrowserOptions> options, ILogger<RadioBrowserClient> logger)
    : IRadioBrowserClient
{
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

        var path = "/json/stations/search?" + string.Join('&', query);
        Exception? last = null;

        foreach (var server in _opt.Servers)
        {
            try
            {
                var result = await http.GetFromJsonAsync<List<RadioBrowserStation>>(server.TrimEnd('/') + path, ct);
                return result ?? new List<RadioBrowserStation>();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                if (ct.IsCancellationRequested) throw;
                last = ex;
                logger.LogWarning("Radio Browser no responde en {Server}: {Message}", server, ex.Message);
            }
        }

        throw new RadioBrowserException("No se pudo obtener el catálogo de emisoras de Radio Browser.", last);
    }
}
