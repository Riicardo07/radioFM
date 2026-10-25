using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>
/// Historial de escucha (se guarda en la API). Guarda una copia local para que Inicio,
/// Perfil e Historial muestren lo mismo y avisa con HistoryChanged.
/// </summary>
public class HistoryService(ApiClient api)
{
    private List<HistoryEntryDto> _items = new();

    public event EventHandler? HistoryChanged;

    public IReadOnlyList<HistoryEntryDto> Items => _items;
    public int TotalPlays => _items.Sum(i => i.PlayCount);

    public async Task<IReadOnlyList<HistoryEntryDto>> LoadAsync(CancellationToken ct = default)
    {
        _items = await api.GetAsync<List<HistoryEntryDto>>("/api/history?limit=50", ct);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return _items;
    }

    /// <summary>Registra una escucha. Nunca lanza: si falla, la reproducción sigue igual.</summary>
    public async Task RecordAsync(RecordPlayRequest request)
    {
        try
        {
            var saved = await api.PostAsync<HistoryEntryDto>("/api/history", request);
            _items.RemoveAll(i => i.Id == saved.Id || (i.Kind == saved.Kind && i.ItemId == saved.ItemId));
            _items.Insert(0, saved);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (ApiException) { /* el historial es secundario */ }
    }

    public async Task RemoveAsync(int id)
    {
        try { await api.DeleteAsync($"/api/history/{id}"); }
        catch (ApiException ex) when (ex.IsNotFound) { }
        _items.RemoveAll(i => i.Id == id);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearAsync()
    {
        await api.DeleteAsync("/api/history");
        _items.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Reset()
    {
        _items.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
