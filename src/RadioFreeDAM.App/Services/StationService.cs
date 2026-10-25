using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>Pide el catálogo de emisoras a NUESTRA API (que a su vez consulta Radio Browser).</summary>
public class StationService(ApiClient api)
{
    private List<Genre>? _genres;

    public async Task<List<Station>> GetStationsAsync(string? search, string? genreId, CancellationToken ct = default)
    {
        var query = new List<string> { "limit=60" };
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        if (!string.IsNullOrWhiteSpace(genreId) && genreId != "all") query.Add("genre=" + Uri.EscapeDataString(genreId));

        var dtos = await api.GetAsync<List<StationDto>>("/api/stations?" + string.Join('&', query), ct);
        return dtos.Select(ToStation).ToList();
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
            // Sin servidor mostramos al menos los básicos; el error se verá al cargar emisoras.
            return new List<Genre> { new("all", "Top", "⭐"), new("rap", "Rap / Hip-Hop", "🎤") };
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
        Homepage = d.Homepage
    };
}
