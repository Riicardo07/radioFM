using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace RadioFreeDAM.Api.Services;

/// <summary>Referencia a un contenido de Spotify sacada de un link.</summary>
public record SpotifyRef(string Kind, string Id)
{
    public string OpenUrl => $"https://open.spotify.com/{Kind}/{Id}";
    public string EmbedUrl => $"https://open.spotify.com/embed/{Kind}/{Id}?utm_source=generator&theme=0";
}

/// <summary>Datos públicos que devuelve Spotify sin necesidad de claves (oEmbed).</summary>
public record SpotifyInfo(string Title, string? ThumbnailUrl);

public interface ISpotifyClient
{
    /// <summary>Convierte cualquier link de Spotify (incluidos los cortos spotify.link) en tipo + id.</summary>
    Task<SpotifyRef?> ResolveLinkAsync(string url, CancellationToken ct = default);

    /// <summary>Título y portada públicos. Devuelve null si no existe o es privada.</summary>
    Task<SpotifyInfo?> GetInfoAsync(SpotifyRef reference, CancellationToken ct = default);
}

public class SpotifyException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Acceso a Spotify sin cuenta de desarrollador: análisis de links y endpoint público oEmbed
/// (https://open.spotify.com/oembed). No descarga ni reproduce audio: eso lo hace el reproductor
/// oficial de Spotify incrustado en la app.
/// </summary>
public partial class SpotifyClient(HttpClient http, ILogger<SpotifyClient> logger) : ISpotifyClient
{
    // open.spotify.com/playlist/ID, open.spotify.com/intl-es/album/ID, /embed/playlist/ID ...
    [GeneratedRegex(@"open\.spotify\.com/(?:intl-[a-z\-]+/)?(?:embed/)?(playlist|album)/([A-Za-z0-9]{22})", RegexOptions.IgnoreCase)]
    private static partial Regex WebLinkRegex();

    // spotify:playlist:ID
    [GeneratedRegex(@"^spotify:(playlist|album):([A-Za-z0-9]{22})$", RegexOptions.IgnoreCase)]
    private static partial Regex UriRegex();

    public static SpotifyRef? Parse(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        url = url.Trim();
        var m = WebLinkRegex().Match(url);
        if (!m.Success) m = UriRegex().Match(url);
        return m.Success ? new SpotifyRef(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value) : null;
    }

    public async Task<SpotifyRef?> ResolveLinkAsync(string url, CancellationToken ct = default)
    {
        var direct = Parse(url);
        if (direct is not null) return direct;

        // Links cortos de la app móvil (spotify.link/xxxx): seguimos la redirección.
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        if (host is not ("spotify.link" or "spotify.app.link")) return null;

        try
        {
            using var res = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            var finalUrl = res.RequestMessage?.RequestUri?.ToString();
            return Parse(finalUrl) ?? Parse(res.Headers.Location?.ToString());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("No se pudo resolver el link corto {Url}: {Msg}", url, ex.Message);
            throw new SpotifyException("No se pudo contactar con Spotify para leer ese link.", ex);
        }
    }

    public async Task<SpotifyInfo?> GetInfoAsync(SpotifyRef reference, CancellationToken ct = default)
    {
        var endpoint = "https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(reference.OpenUrl);
        try
        {
            using var res = await http.GetAsync(endpoint, ct);
            if (res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.Forbidden)
                return null;
            res.EnsureSuccessStatusCode();

            var data = await res.Content.ReadFromJsonAsync<OEmbedResponse>(cancellationToken: ct);
            if (data is null || string.IsNullOrWhiteSpace(data.Title)) return null;
            return new SpotifyInfo(data.Title.Trim(), data.ThumbnailUrl);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning("oEmbed de Spotify falló para {Url}: {Msg}", reference.OpenUrl, ex.Message);
            throw new SpotifyException("Spotify no responde ahora mismo. Inténtalo en un rato.", ex);
        }
    }

    private class OEmbedResponse
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("thumbnail_url")] public string? ThumbnailUrl { get; set; }
    }
}
