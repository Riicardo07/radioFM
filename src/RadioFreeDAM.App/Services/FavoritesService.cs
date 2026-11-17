using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.Services;

/// <summary>
/// Favoritas del usuario. Guarda en memoria los Ids para que todas las pantallas
/// pinten el corazón igual, y avisa con FavoritesChanged cuando algo cambia.
/// Funciona también sin conexión: hay una copia cifrada en el dispositivo y los cambios
/// hechos sin servidor se envían solos cuando vuelve (OfflineQueue + SyncService).
/// </summary>
public class FavoritesService(ApiClient api, LocalStore store, SessionService session, OfflineQueue queue)
{
    private const string StoreKey = "favorites";
    private readonly HashSet<string> _ids = new();
    private List<Station> _items = new();

    public event EventHandler? FavoritesChanged;

    public IReadOnlyList<Station> Items => _items;
    public int Count => _items.Count;

    public bool IsFavorite(string stationId) => _ids.Contains(stationId);

    public async Task<IReadOnlyList<Station>> LoadAsync(CancellationToken ct = default)
    {
        List<FavoriteDto> dtos;
        try
        {
            if (session.IsGuest) throw new ApiException("Invitado", unavailable: true);
            dtos = await api.GetAsync<List<FavoriteDto>>("/api/favorites", ct, CacheMode.None);
            await SaveLocalAsync(dtos);
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            // Sin servidor: la copia del dispositivo (que ya incluye los cambios hechos sin conexión).
            var local = await store.ReadAsync<List<FavoriteDto>>(session.StorageScope, StoreKey);
            if (local is null && !session.IsGuest && _items.Count == 0) throw;
            dtos = local ?? ToDtos();
        }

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
        var request = new AddFavoriteRequest(
            station.Id, station.Name, station.StreamUrl, station.FaviconUrl, station.Tags, station.Country);
        try
        {
            if (session.IsGuest) throw new ApiException("Invitado", unavailable: true);
            await api.PostAsync<FavoriteDto>("/api/favorites", request);
        }
        catch (ApiException ex) when (ex.IsConflict)
        {
            // Ya estaba en el servidor: simplemente sincronizamos el estado local.
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            await queue.EnqueueAsync(PendingOperation.AddFavorite, request);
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
        await SaveLocalAsync(ToDtos());
        FavoritesChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveAsync(string stationId)
    {
        try
        {
            if (session.IsGuest) throw new ApiException("Invitado", unavailable: true);
            await api.DeleteAsync("/api/favorites/" + Uri.EscapeDataString(stationId));
        }
        catch (ApiException ex) when (ex.IsNotFound)
        {
            // Ya no existía en el servidor.
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            await queue.EnqueueAsync(PendingOperation.RemoveFavorite, stationId);
        }

        _ids.Remove(stationId);
        _items.RemoveAll(s => s.Id == stationId);
        await SaveLocalAsync(ToDtos());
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

    private List<FavoriteDto> ToDtos() => _items
        .Select(s => new FavoriteDto(s.Id, s.Name, s.StreamUrl, s.FaviconUrl, s.Tags, s.Country, DateTime.UtcNow))
        .ToList();

    private Task SaveLocalAsync(List<FavoriteDto> dtos) => store.WriteAsync(session.StorageScope, StoreKey, dtos);
}
