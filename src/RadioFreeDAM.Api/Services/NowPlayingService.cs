using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using RadioFreeDAM.Api.Dtos;

namespace RadioFreeDAM.Api.Services;

public interface INowPlayingService
{
    Task<ServiceResult<NowPlayingDto>> GetAsync(string? streamUrl, CancellationToken ct = default);
}

/// <summary>
/// Canción que suena ahora en una emisora. Muchas radios envían el título dentro del propio
/// stream (metadatos ICY/Shoutcast): pedimos el stream con la cabecera "Icy-MetaData: 1",
/// leemos hasta el primer bloque de metadatos y extraemos StreamTitle='Artista - Canción'.
/// </summary>
public partial class NowPlayingService(IHttpClientFactory httpFactory, IMemoryCache cache, ILogger<NowPlayingService> logger)
    : INowPlayingService
{
    public const string HttpClientName = "icy";
    private const int MaxMetaInt = 256 * 1024;
    private static readonly NowPlayingDto None = new(false, null, null, null);

    [GeneratedRegex(@"StreamTitle='(.*?)';", RegexOptions.Singleline)]
    private static partial Regex StreamTitleRegex();

    public async Task<ServiceResult<NowPlayingDto>> GetAsync(string? streamUrl, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(streamUrl?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return ServiceResult<NowPlayingDto>.Fail(ServiceError.Validation, "La dirección del stream no es válida.");

        var key = "np|" + uri;
        if (cache.TryGetValue(key, out NowPlayingDto? cached) && cached is not null)
            return ServiceResult<NowPlayingDto>.Ok(cached);

        var result = await ReadAsync(uri, ct);
        cache.Set(key, result, TimeSpan.FromSeconds(result.Available ? 20 : 60));
        return ServiceResult<NowPlayingDto>.Ok(result);
    }

    private async Task<NowPlayingDto> ReadAsync(Uri uri, CancellationToken ct)
    {
        try
        {
            // Seguridad: nunca conectar con direcciones de la red interna desde la API.
            if (await PointsToPrivateNetworkAsync(uri, ct)) return None;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));

            var http = httpFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("Icy-MetaData", "1");

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) return None;

            var metaIntText = Header(response, "icy-metaint");
            if (!int.TryParse(metaIntText, out var metaInt) || metaInt <= 0 || metaInt > MaxMetaInt) return None;

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);

            // Saltamos el audio hasta el primer bloque de metadatos.
            await SkipAsync(stream, metaInt, timeout.Token);

            var lengthByte = stream.ReadByte();
            if (lengthByte <= 0) return None;

            var buffer = new byte[lengthByte * 16];
            await stream.ReadExactlyAsync(buffer, timeout.Token);

            var text = Decode(buffer);
            var match = StreamTitleRegex().Match(text);
            if (!match.Success) return None;

            var title = match.Groups[1].Value.Trim();
            if (title.Length == 0 || title == "-") return None;

            string? artist = null, song = title;
            var dash = title.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0)
            {
                artist = title[..dash].Trim();
                song = title[(dash + 3)..].Trim();
            }

            return new NowPlayingDto(true, title, artist, song);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException
                                       or IOException or EndOfStreamException or NotSupportedException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogDebug("Sin metadatos para {Url}: {Message}", uri, ex.Message);
            return None;
        }
    }

    private static string? Header(HttpResponseMessage r, string name)
    {
        if (r.Headers.TryGetValues(name, out var v1)) return v1.FirstOrDefault();
        if (r.Content.Headers.TryGetValues(name, out var v2)) return v2.FirstOrDefault();
        return null;
    }

    private static async Task SkipAsync(Stream stream, int count, CancellationToken ct)
    {
        var buffer = new byte[8192];
        while (count > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, count)), ct);
            if (read == 0) throw new EndOfStreamException();
            count -= read;
        }
    }

    /// <summary>Casi todas las radios usan UTF-8; las antiguas, Latin-1.</summary>
    private static string Decode(byte[] bytes)
    {
        var end = Array.IndexOf(bytes, (byte)0);
        var span = end >= 0 ? bytes.AsSpan(0, end) : bytes.AsSpan();
        var utf8 = Encoding.UTF8.GetString(span);
        return utf8.Contains('�') ? Encoding.Latin1.GetString(span) : utf8;
    }

    private static async Task<bool> PointsToPrivateNetworkAsync(Uri uri, CancellationToken ct)
    {
        if (IPAddress.TryParse(uri.Host, out var literal)) return GeoClient.IsPrivate(literal);
        if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.Host, ct);
            return addresses.Length == 0 || addresses.Any(GeoClient.IsPrivate);
        }
        catch (System.Net.Sockets.SocketException)
        {
            return true;
        }
    }
}
