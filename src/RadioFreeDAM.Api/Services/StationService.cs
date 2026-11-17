using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using RadioFreeDAM.Api.Dtos;

namespace RadioFreeDAM.Api.Services;

public interface IStationService
{
    IReadOnlyList<GenreDto> GetGenres();
    Task<ServiceResult<List<StationDto>>> SearchAsync(string? search, string? genre, string? country, int? limit, CancellationToken ct = default);
}

/// <summary>
/// Obtiene el catálogo de Radio Browser y lo ADAPTA a nuestro formato (StationDto):
/// elige la URL de streaming buena, quita duplicados y emisoras sin audio, y cachea unos minutos.
/// Si Radio Browser se cae, la app sigue teniendo emisoras:
///   1) última copia buena guardada en disco (<see cref="CatalogSnapshotStore"/>),
///   2) emisoras de reserva incluidas en la API (<see cref="SeedCatalog"/>).
/// </summary>
public class StationService(
    IRadioBrowserClient radioBrowser,
    IMemoryCache cache,
    IOptions<RadioBrowserOptions> options,
    CatalogSnapshotStore snapshots,
    ILogger<StationService> logger) : IStationService
{
    private const int MaxLimit = 150;

    /// <summary>Géneros que ofrece la app. Cada uno se traduce a una o varias etiquetas de Radio Browser.</summary>
    private static readonly (GenreDto Genre, string[] Tags)[] Genres =
    {
        (new GenreDto("all", "Top", "⭐"), Array.Empty<string>()),
        (new GenreDto("rap", "Rap / Hip-Hop", "🎤"), new[] { "hip hop", "rap", "hiphop" }),
        (new GenreDto("trap", "Trap / Urbano", "🔥"), new[] { "trap", "urbano" }),
        (new GenreDto("latin", "Reggaeton / Latino", "💃"), new[] { "reggaeton", "latin" }),
        (new GenreDto("pop", "Pop", "🎵"), new[] { "pop" }),
        (new GenreDto("rock", "Rock", "🎸"), new[] { "rock" }),
        (new GenreDto("electronic", "Electrónica", "🎧"), new[] { "electronic", "dance" }),
        (new GenreDto("lofi", "Lo-fi / Chill", "🌙"), new[] { "lofi", "chillout" }),
        (new GenreDto("jazz", "Jazz", "🎷"), new[] { "jazz" }),
        (new GenreDto("news", "Noticias", "📰"), new[] { "news" })
    };

    public IReadOnlyList<GenreDto> GetGenres() => Genres.Select(g => g.Genre).ToList();

    public async Task<ServiceResult<List<StationDto>>> SearchAsync(string? search, string? genre, string? country, int? limit, CancellationToken ct = default)
    {
        var take = Math.Clamp(limit ?? options.Value.DefaultLimit, 1, MaxLimit);
        var genreId = string.IsNullOrWhiteSpace(genre) ? "all" : genre.Trim().ToLowerInvariant();
        var entry = Genres.FirstOrDefault(g => g.Genre.Id == genreId);
        if (entry.Genre is null)
            return ServiceResult<List<StationDto>>.Fail(ServiceError.Validation, $"Género desconocido: {genre}");

        search = search?.Trim();
        if (search?.Length > 100) search = search[..100];

        var cacheKey = $"stations|{search}|{genreId}|{country}|{take}";
        if (cache.TryGetValue(cacheKey, out List<StationDto>? cached) && cached is not null)
            return ServiceResult<List<StationDto>>.Ok(cached);

        try
        {
            var raw = new List<RadioBrowserStation>();
            if (entry.Tags.Length == 0)
            {
                raw.AddRange(await radioBrowser.SearchAsync(search, null, country, take, ct));
            }
            else
            {
                // Varias etiquetas (p. ej. "hip hop", "rap", "hiphop") en paralelo y luego se unen.
                var tasks = entry.Tags.Select(t => radioBrowser.SearchAsync(search, t, country, take, ct));
                foreach (var part in await Task.WhenAll(tasks)) raw.AddRange(part);
            }

            var stations = raw
                .Where(s => !string.IsNullOrWhiteSpace(s.Name) && IsHttpUrl(StreamOf(s)))
                .GroupBy(s => s.StationUuid)
                .Select(g => g.First())
                .GroupBy(s => (s.Name.Trim().ToLowerInvariant(), StreamOf(s)))
                .Select(g => g.First())
                .OrderByDescending(s => s.ClickCount)
                .Take(take)
                .Select(s => ToDto(s))
                .ToList();

            cache.SetLimited(cacheKey, stations, TimeSpan.FromMinutes(options.Value.CacheMinutes));
            snapshots.Save(cacheKey, stations);
            return ServiceResult<List<StationDto>>.Ok(stations);
        }
        catch (RadioBrowserException ex)
        {
            var fallback = snapshots.Load(cacheKey);
            var source = "copia guardada";
            if (fallback is null || fallback.Count == 0)
            {
                fallback = SeedCatalog.Search(search, entry.Tags, take);
                // Género sin emisoras de reserva: mejor enseñar las de reserva que una pantalla vacía.
                if (fallback.Count == 0 && string.IsNullOrWhiteSpace(search)) fallback = SeedCatalog.Search(null, [], take);
                source = "emisoras de reserva";
            }

            if (fallback.Count == 0 && !string.IsNullOrWhiteSpace(search))
                return ServiceResult<List<StationDto>>.Ok(fallback); // búsqueda sin resultados, no es un error

            if (fallback.Count == 0)
                return ServiceResult<List<StationDto>>.Fail(ServiceError.External, ex.Message);

            logger.LogWarning("Radio Browser no disponible: se sirven {Source} ({Count} emisoras)", source, fallback.Count);
            // Caché corta: en cuanto Radio Browser vuelva, se recupera el catálogo real.
            cache.SetLimited(cacheKey, fallback, TimeSpan.FromSeconds(30));
            return ServiceResult<List<StationDto>>.Ok(fallback);
        }
    }

    public static string StreamOf(RadioBrowserStation s) =>
        (string.IsNullOrWhiteSpace(s.UrlResolved) ? s.Url : s.UrlResolved)?.Trim() ?? string.Empty;

    public static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https");

    public static StationDto ToDto(RadioBrowserStation s) => ToDto(s, null);

    public static StationDto ToDto(RadioBrowserStation s, double? distanceKm) => new(
        s.StationUuid,
        s.Name.Trim(),
        StreamOf(s),
        IsHttpUrl(s.Favicon ?? string.Empty) ? s.Favicon : null,
        string.IsNullOrWhiteSpace(s.Tags) ? null : s.Tags,
        string.IsNullOrWhiteSpace(s.Country) ? null : s.Country,
        string.IsNullOrWhiteSpace(s.Codec) ? null : s.Codec,
        s.Bitrate,
        string.IsNullOrWhiteSpace(s.Homepage) ? null : s.Homepage,
        s.ClickCount,
        s.ClickTrend,
        s.Votes,
        string.IsNullOrWhiteSpace(s.State) ? null : s.State,
        distanceKm is null ? null : Math.Round(distanceKm.Value, 1));
}
