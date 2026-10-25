using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RadioFreeDAM.Api.Services;

/// <summary>Referencia a una playlist o vídeo de YouTube sacada de un link.</summary>
public record YouTubeRef(string Kind, string Id)
{
    public string OpenUrl => Kind == "playlist"
        ? $"https://www.youtube.com/playlist?list={Id}"
        : $"https://www.youtube.com/watch?v={Id}";

    /// <summary>Página que abre el reproductor de la app (web móvil de YouTube, ligera y con su propio reproductor).</summary>
    public string PlayUrl => Kind == "playlist"
        ? $"https://m.youtube.com/playlist?list={Id}"
        : $"https://m.youtube.com/watch?v={Id}";
}

public record YouTubeInfo(string Title, string? ThumbnailUrl);

public class YouTubeException(string message, Exception? inner = null) : Exception(message, inner);

public interface IYouTubeClient
{
    /// <summary>Datos públicos (título y miniatura). Devuelve null si es privada o no existe.</summary>
    Task<YouTubeInfo?> GetInfoAsync(YouTubeRef reference, CancellationToken ct = default);
}

/// <summary>Links de YouTube y endpoint público oEmbed (https://www.youtube.com/oembed), sin claves.</summary>
public partial class YouTubeClient(HttpClient http, ILogger<YouTubeClient> logger) : IYouTubeClient
{
    private static readonly string[] Hosts =
        { "youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "youtu.be", "www.youtu.be" };

    [GeneratedRegex(@"[?&]list=([A-Za-z0-9_-]{10,64})")]
    private static partial Regex ListRegex();

    [GeneratedRegex(@"[?&]v=([A-Za-z0-9_-]{11})")]
    private static partial Regex VideoParamRegex();

    [GeneratedRegex(@"/(?:shorts|embed|live|v)/([A-Za-z0-9_-]{11})")]
    private static partial Regex VideoPathRegex();

    public static bool IsYouTubeUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) && Hosts.Contains(u.Host.ToLowerInvariant());

    public static YouTubeRef? Parse(string? url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        if (!Hosts.Contains(host)) return null;

        var full = uri.PathAndQuery;

        // Una lista tiene prioridad: es lo que convierte el link en "emisora".
        var list = ListRegex().Match(full);
        if (list.Success && !list.Groups[1].Value.StartsWith("RD", StringComparison.Ordinal)) // RD… = mixes automáticos
            return new YouTubeRef("playlist", list.Groups[1].Value);

        if (host.EndsWith("youtu.be"))
        {
            var id = uri.AbsolutePath.Trim('/');
            if (Regex.IsMatch(id, "^[A-Za-z0-9_-]{11}$")) return new YouTubeRef("video", id);
        }

        var v = VideoParamRegex().Match(full);
        if (v.Success) return new YouTubeRef("video", v.Groups[1].Value);

        var p = VideoPathRegex().Match(uri.AbsolutePath);
        if (p.Success) return new YouTubeRef("video", p.Groups[1].Value);

        // Mix automático (RD…) sin vídeo: lo aceptamos como lista.
        if (list.Success) return new YouTubeRef("playlist", list.Groups[1].Value);
        return null;
    }

    public async Task<YouTubeInfo?> GetInfoAsync(YouTubeRef reference, CancellationToken ct = default)
    {
        var endpoint = "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString(reference.OpenUrl);
        try
        {
            using var res = await http.GetAsync(endpoint, ct);
            if (res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return null;

            if (res.StatusCode == HttpStatusCode.BadRequest)
            {
                // Algunas listas no tienen oEmbed: la aceptamos con un nombre genérico.
                return new YouTubeInfo(reference.Kind == "playlist" ? "Playlist de YouTube" : "Vídeo de YouTube", null);
            }

            res.EnsureSuccessStatusCode();
            var data = await res.Content.ReadFromJsonAsync<OEmbed>(cancellationToken: ct);
            if (data is null || string.IsNullOrWhiteSpace(data.Title)) return null;
            return new YouTubeInfo(data.Title.Trim(), data.ThumbnailUrl);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning("oEmbed de YouTube falló para {Url}: {Msg}", reference.OpenUrl, ex.Message);
            throw new YouTubeException("YouTube no responde ahora mismo. Inténtalo en un rato.", ex);
        }
    }

    private class OEmbed
    {
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("thumbnail_url")] public string? ThumbnailUrl { get; set; }
    }
}
