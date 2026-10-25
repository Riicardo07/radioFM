using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>
/// Favoritas del usuario. Guarda en memoria los Ids para que todas las pantallas
/// pinten el corazón igual, y avisa con FavoritesChanged cuando algo cambia.
/// </summary>
public class FavoritesService(ApiClient api)
{
    private readonly HashSet<string> _ids = new();
    private List<Station> _items = new();

    public event EventHandler? FavoritesChanged;

    public IReadOnlyList<Station> Items => _items;
    public int Count => _items.Count;

    public bool IsFavorite(string stationId) => _ids.Contains(stationId);

    public async Task<IReadOnlyList<Station>> LoadAsync(CancellationToken ct = default)
    {
        var dtos = await api.GetAsync<List<FavoriteDto>>("/api/favorites", ct);
        _items = dtos.Select(d => new Station
        {
            Id = d.StationId,
            Name = d.Name,
            StreamUrl = d.StreamUrl,
            FaviconUrl = d.FaviconUrl,
            Tags = d.Tags,
            Country = d.Country,
            IsFavorite = true
        }).ToList();

        _ids.Clear();
        foreach (var s in _items) _ids.Add(s.Id);
        FavoritesChanged?.Invoke(this, EventArgs.Empty);
        return _items;
    }

    public async Task AddAsync(Station station)
    {
        try
        {
            await api.PostAsync<FavoriteDto>("/api/favorites", new AddFavoriteRequest(
                station.Id, station.Name, station.StreamUrl, station.FaviconUrl, station.Tags, station.Country));
        }
        catch (ApiException ex) when (ex.IsConflict)
        {
            // Ya estaba en el servidor: simplemente sincronizamos el estado local.
        }

        if (_ids.Add(station.Id))
        {
            _items.Insert(0, new Station
            {
                Id = station.Id, Name = station.Name, StreamUrl = station.StreamUrl,
                FaviconUrl = station.FaviconUrl, Tags = station.Tags, Country = station.Country,
                IsFavorite = true
            });
        }
        FavoritesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveAsync(string stationId)
    {
        try
        {
            await api.DeleteAsync("/api/favorites/" + Uri.EscapeDataString(stationId));
        }
        catch (ApiException ex) when (ex.IsNotFound)
        {
            // Ya no existía en el servidor.
        }

        _ids.Remove(stationId);
        _items.RemoveAll(s => s.Id == stationId);
        FavoritesChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task ToggleAsync(Station station) =>
        IsFavorite(station.Id) ? RemoveAsync(station.Id) : AddAsync(station);

    /// <summary>Al cerrar sesión no deben quedar favoritas del usuario anterior.</summary>
    public void Clear()
    {
        _ids.Clear();
        _items.Clear();
        FavoritesChanged?.Invoke(this, EventArgs.Empty);
    }
}
