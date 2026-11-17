using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>Géneros de la app (los mismos que la API) con sus etiquetas de Radio Browser.</summary>
public static class GenreCatalog
{
    public static readonly (Genre Genre, string[] Tags)[] All =
    {
        (new Genre("all", "Top", "⭐"), Array.Empty<string>()),
        (new Genre("rap", "Rap / Hip-Hop", "🎤"), new[] { "hip hop", "rap", "hiphop" }),
        (new Genre("trap", "Trap / Urbano", "🔥"), new[] { "trap", "urbano" }),
        (new Genre("latin", "Reggaeton / Latino", "💃"), new[] { "reggaeton", "latin" }),
        (new Genre("pop", "Pop", "🎵"), new[] { "pop" }),
        (new Genre("rock", "Rock", "🎸"), new[] { "rock" }),
        (new Genre("electronic", "Electrónica", "🎧"), new[] { "electronic", "dance" }),
        (new Genre("lofi", "Lo-fi / Chill", "🌙"), new[] { "lofi", "chillout" }),
        (new Genre("jazz", "Jazz", "🎷"), new[] { "jazz" }),
        (new Genre("news", "Noticias", "📰"), new[] { "news" })
    };

    public static List<Genre> Genres => All.Select(g => g.Genre).ToList();

    public static string[] TagsOf(string? genreId) =>
        All.FirstOrDefault(g => g.Genre.Id == (genreId ?? "all")).Tags ?? Array.Empty<string>();
}

/// <summary>
/// Plan B si NUESTRA API está caída: la app consulta Radio Browser directamente (API pública y
/// gratuita, sin claves). Solo se usa para leer el catálogo; nunca se envían datos del usuario.
/// </summary>
public class RadioBrowserDirect
{
    private static readonly string[] Servers =
    [
        "https://de1.api.radio-browser.info",
        "https://de2.api.radio-browser.info",
        "https://fi1.api.radio-browser.info",
        "https://at1.api.radio-browser.info"
    ];

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = 8 * 1024 * 1024 };
    private int _preferred;

    public RadioBrowserDirect() => _http.DefaultRequestHeaders.UserAgent.TryParseAdd("RadioFreeDAM/1.0");

    public async Task<List<StationDto>> SearchAsync(string? search, string[] tags, int limit, CancellationToken ct = default)
    {
        string?[] queries = tags.Length == 0 ? new string?[] { null } : tags.Cast<string?>().ToArray();
        var parts = await Task.WhenAll(queries.Select(tag => QueryAsync(search, tag, limit, ct)));

        return parts.SelectMany(p => p)
            .Where(s => !string.IsNullOrWhiteSpace(s.Name) && IsWeb(StreamOf(s)))
            .GroupBy(s => s.StationUuid).Select(g => g.First())
            .OrderByDescending(s => s.ClickCount)
            .Take(limit)
            .Select(s => new StationDto(
                s.StationUuid, s.Name.Trim(), StreamOf(s),
                IsWeb(s.Favicon) ? s.Favicon : null,
                s.Tags, s.Country, s.Codec, s.Bitrate,
                IsWeb(s.Homepage) ? s.Homepage : null,
                s.ClickCount, s.ClickTrend, s.Votes))
            .ToList();
    }

    private async Task<List<RbStation>> QueryAsync(string? search, string? tag, int limit, CancellationToken ct)
    {
        var query = $"/json/stations/search?limit={limit}&hidebroken=true&order=clickcount&reverse=true";
        if (!string.IsNullOrWhiteSpace(search)) query += "&name=" + Uri.EscapeDataString(search.Trim());
        if (!string.IsNullOrWhiteSpace(tag)) query += "&tag=" + Uri.EscapeDataString(tag);

        for (var i = 0; i < 2; i++) // dos servidores como mucho: no hacemos esperar
        {
            var index = (_preferred + i) % Servers.Length;
            try
            {
                var result = await _http.GetFromJsonAsync<List<RbStation>>(Servers[index] + query, ct) ?? new();
                _preferred = index;
                return result;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
            {
                if (ct.IsCancellationRequested) throw;
                Helpers.CrashLog.Write("RadioBrowserDirect", ex);
            }
        }
        throw new ApiException("Radio Browser tampoco responde.", unavailable: true);
    }

    private static string StreamOf(RbStation s) =>
        (string.IsNullOrWhiteSpace(s.UrlResolved) ? s.Url : s.UrlResolved)?.Trim() ?? string.Empty;

    private static bool IsWeb(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    private sealed class RbStation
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
        [JsonPropertyName("clicktrend")] public int ClickTrend { get; set; }
        [JsonPropertyName("votes")] public int Votes { get; set; }
    }
}

/// <summary>
/// Plan C: emisoras de reserva incluidas en la propia app (el mismo archivo que usa la API).
/// Así la radio funciona aunque no responda ni nuestra API ni Radio Browser.
/// </summary>
public class BundledCatalog
{
    private List<StationDto>? _stations;

    public async Task<List<StationDto>> SearchAsync(string? search, string[] tags, int limit)
    {
        var all = await LoadAsync();
        IEnumerable<StationDto> q = all;
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(s => s.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                             || (s.Tags?.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) ?? false));
        if (tags.Length > 0)
            q = q.Where(s => s.Tags is { } t && tags.Any(tag => t.Contains(tag, StringComparison.OrdinalIgnoreCase)));

        var result = q.Take(limit).ToList();
        // Un género sin emisoras de reserva enseña las demás en vez de una pantalla vacía.
        return result.Count == 0 && string.IsNullOrWhiteSpace(search) ? all.Take(limit).ToList() : result;
    }

    private async Task<List<StationDto>> LoadAsync()
    {
        if (_stations is not null) return _stations;
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync("stations.json");
            using var doc = await JsonDocument.ParseAsync(stream);
            _stations = doc.RootElement.GetProperty("stations").EnumerateArray()
                .Select(s => new StationDto(
                    s.GetProperty("id").GetString()!,
                    s.GetProperty("name").GetString()!,
                    s.GetProperty("streamUrl").GetString()!,
                    Str(s, "faviconUrl"), Str(s, "tags"), Str(s, "country"), Str(s, "codec"),
                    s.TryGetProperty("bitrate", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt32() : 0,
                    Str(s, "homepage")))
                .ToList();
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("BundledCatalog.Load", ex);
            _stations = new();
        }
        return _stations;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
