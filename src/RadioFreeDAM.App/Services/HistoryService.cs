using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.Services;

/// <summary>
/// Historial de escucha (se guarda en la API). Guarda una copia local para que Inicio,
/// Perfil e Historial muestren lo mismo y avisa con HistoryChanged.
/// Sin conexión sigue apuntando las escuchas en el dispositivo y las envía al volver.
/// </summary>
public class HistoryService(ApiClient api, LocalStore store, SessionService session, OfflineQueue queue)
{
    private const string StoreKey = "history";
    private const int MaxLocal = 50;
    private List<HistoryEntryDto> _items = new();

    public event EventHandler? HistoryChanged;

    public IReadOnlyList<HistoryEntryDto> Items => _items;
    public int TotalPlays => _items.Sum(i => i.PlayCount);

    public async Task<IReadOnlyList<HistoryEntryDto>> LoadAsync(CancellationToken ct = default)
    {
        try
        {
            if (session.IsGuest) throw new ApiException("Invitado", unavailable: true);
            _items = await api.GetAsync<List<HistoryEntryDto>>("/api/history?limit=50", ct, CacheMode.None);
            await SaveLocalAsync();
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            var local = await store.ReadAsync<List<HistoryEntryDto>>(session.StorageScope, StoreKey);
            if (local is null && !session.IsGuest && _items.Count == 0) throw;
            if (local is not null) _items = local;
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return _items;
    }

    /// <summary>Registra una escucha. Nunca lanza: si falla, la reproducción sigue igual.</summary>
    public async Task RecordAsync(RecordPlayRequest request)
    {
        HistoryEntryDto saved;
        try
        {
            if (session.IsGuest) throw new ApiException("Invitado", unavailable: true);
            saved = await api.PostAsync<HistoryEntryDto>("/api/history", request);
        }
        catch (ApiException ex) when (ex.IsUnavailable)
        {
            // Sin servidor: se apunta en el dispositivo y se envía cuando vuelva.
            await queue.EnqueueAsync(PendingOperation.RecordPlay, request);
            saved = LocalEntry(request);
        }
        catch (ApiException)
        {
            return; // el historial es secundario
        }

        _items.RemoveAll(i => i.Id == saved.Id || (i.Kind == saved.Kind && i.ItemId == saved.ItemId));
        _items.Insert(0, saved);
        if (_items.Count > MaxLocal) _items.RemoveRange(MaxLocal, _items.Count - MaxLocal);
        await SaveLocalAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task RemoveAsync(int id)
    {
        // Las entradas apuntadas sin conexión (id negativo) solo existen en el dispositivo.
        if (id > 0 && !session.IsGuest)
        {
            try { await api.DeleteAsync($"/api/history/{id}"); }
            catch (ApiException ex) when (ex.IsNotFound) { }
        }
        _items.RemoveAll(i => i.Id == id);
        await SaveLocalAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearAsync()
    {
        if (!session.IsGuest) await api.DeleteAsync("/api/history");
        _items.Clear();
        await SaveLocalAsync();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Reset()
    {
        _items.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Entrada provisional (se sustituye por la del servidor al sincronizar).</summary>
    private HistoryEntryDto LocalEntry(RecordPlayRequest r)
    {
        var now = DateTime.UtcNow;
        var previous = _items.FirstOrDefault(i => i.Kind == r.Kind && i.ItemId == r.ItemId);
        return new HistoryEntryDto(
            previous?.Id ?? -Random.Shared.Next(1, int.MaxValue),
            r.Kind, r.ItemId, r.Name, r.Subtitle, r.ImageUrl, r.PlayUrl,
            (previous?.PlayCount ?? 0) + 1,
            previous?.FirstPlayedAt ?? now,
            now);
    }

    private Task SaveLocalAsync() => store.WriteAsync(session.StorageScope, StoreKey, _items);
}
