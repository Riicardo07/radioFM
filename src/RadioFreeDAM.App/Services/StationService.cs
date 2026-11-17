using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.Services;

/// <summary>De dónde salen las emisoras que se están mostrando.</summary>
public enum CatalogSource
{
    /// <summary>De nuestra API, en directo.</summary>
    Live,
    /// <summary>Última copia guardada en el dispositivo (API sin conexión).</summary>
    Saved,
    /// <summary>Directamente de Radio Browser (nuestra API caída).</summary>
    Direct,
    /// <summary>Emisoras de reserva incluidas en la app (no responde nada).</summary>
    Backup
}

public record StationsResult(List<Station> Stations, CatalogSource Source);

/// <summary>
/// Catálogo de emisoras. Normalmente lo pide a NUESTRA API (que consulta Radio Browser), pero
/// no depende de ella: si no responde usa, por orden, la copia guardada, Radio Browser directo
/// y las emisoras de reserva incluidas en la app.
/// </summary>
public class StationService(ApiClient api, RadioBrowserDirect direct, BundledCatalog bundled, LocalStore store)
{
    private const int Limit = 60;
    private List<Genre>? _genres;

    public async Task<StationsResult> GetStationsAsync(string? search, string? genreId, CancellationToken ct = default)
    {
        var query = new List<string> { $"limit={Limit}" };
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        if (!string.IsNullOrWhiteSpace(genreId) && genreId != "all") query.Add("genre=" + Uri.EscapeDataString(genreId));
        var path = "/api/stations?" + string.Join('&', query);

        try
        {
            var (dtos, fromCache) = await api.GetWithSourceAsync<List<StationDto>>(path, ct);
            return new(dtos.Select(ToStation).ToList(), fromCache ? CatalogSource.Saved : CatalogSource.Live);
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            ct.ThrowIfCancellationRequested();
        }

        var tags = GenreCatalog.TagsOf(genreId);
        try
        {
            var dtos = await direct.SearchAsync(search, tags, Limit, ct);
            // Se guarda como si viniera de la API: la próxima vez sin conexión aparece al momento.
            _ = store.WriteAsync(LocalStore.PublicScope, "GET " + path, dtos);
            return new(dtos.Select(ToStation).ToList(), CatalogSource.Direct);
        }
        catch (ApiException)
        {
            ct.ThrowIfCancellationRequested();
        }

        var backup = await bundled.SearchAsync(search, tags, Limit);
        return new(backup.Select(ToStation).ToList(), CatalogSource.Backup);
    }

    public async Task<List<Genre>> GetGenresAsync(CancellationToken ct = default)
    {
        if (_genres is { Count: > 0 }) return _genres;
        try
        {
            _genres = await api.GetAsync<List<Genre>>("/api/stations/genres", ct);
        }
        catch (ApiException)
        {
            // Sin servidor: los mismos géneros, incluidos en la app.
            return GenreCatalog.Genres;
        }
        return _genres;
    }

    public static Station ToStation(StationDto d) => new()
    {
        Id = d.Id,
        Name = d.Name,
        StreamUrl = d.StreamUrl,
        FaviconUrl = d.FaviconUrl,
        Tags = d.Tags,
        Country = d.Country,
        Codec = d.Codec,
        Bitrate = d.Bitrate,
        Homepage = d.Homepage,
        ClickCount = d.ClickCount,
        ClickTrend = d.ClickTrend,
        Votes = d.Votes,
        DistanceKm = d.DistanceKm
    };

    /// <summary>
    /// Lo más escuchado cerca. Sin coordenadas, la API usa la ubicación aproximada por IP.
    /// Sin conexión se enseña la última lista que se cargó.
    /// </summary>
    public Task<NearbyResult> GetNearbyAsync(double? lat, double? lon, CancellationToken ct = default)
    {
        var path = lat is not null && lon is not null
            ? FormattableString.Invariant($"/api/stations/nearby?lat={lat:0.##}&lon={lon:0.##}")
            : "/api/stations/nearby";
        return api.GetAsync<NearbyResult>(path, ct, CacheMode.Fallback, cacheKey: "nearby");
    }

    /// <summary>Canción que suena ahora en la emisora (si la emisora la envía). Siempre en directo.</summary>
    public Task<NowPlayingInfo> GetNowPlayingAsync(string streamUrl, CancellationToken ct = default) =>
        api.GetAsync<NowPlayingInfo>("/api/stations/nowplaying?url=" + Uri.EscapeDataString(streamUrl), ct, CacheMode.None);
}
