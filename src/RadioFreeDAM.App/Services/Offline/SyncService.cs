using System.Text.Json;
using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>
/// Envía a la API los cambios hechos sin conexión (en orden) y después recarga favoritas e
/// historial para que todo quede igual que en el servidor.
/// </summary>
public class SyncService(ApiClient api, OfflineQueue queue, FavoritesService favorites, HistoryService history, SessionService session)
{
    private readonly SemaphoreSlim _running = new(1, 1);

    public async Task SyncAsync()
    {
        if (session.IsGuest || !session.IsLoggedIn) return;
        if (!await _running.WaitAsync(0)) return; // ya hay una sincronización en marcha
        try
        {
            var pending = await queue.PeekAllAsync();
            if (pending.Count == 0) return;

            var done = 0;
            foreach (var op in pending)
            {
                try
                {
                    await SendAsync(op);
                }
                catch (ApiException ex) when (ex.IsUnavailable)
                {
                    break; // el servidor se ha vuelto a caer: se reintenta más tarde
                }
                catch (ApiException ex) when (ex.IsUnauthorized)
                {
                    return; // sesión caducada: se pedirá iniciar sesión
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Un cambio que el servidor rechaza (ya existía, ya no existe...) se descarta.
                    Helpers.CrashLog.Write("SyncService.Discard", ex);
                }
                done++;
            }

            await queue.RemoveFirstAsync(done);
            if (done > 0)
            {
                try
                {
                    await favorites.LoadAsync();
                    await history.LoadAsync();
                }
                catch (ApiException) { /* se recargarán al entrar en cada pantalla */ }
            }
        }
        finally
        {
            _running.Release();
        }
    }

    private async Task SendAsync(PendingOperation op)
    {
        switch (op.Type)
        {
            case PendingOperation.AddFavorite:
                try { await api.PostAsync<FavoriteDto>("/api/favorites", JsonSerializer.Deserialize<AddFavoriteRequest>(op.Payload)!); }
                catch (ApiException ex) when (ex.IsConflict) { }
                break;

            case PendingOperation.RemoveFavorite:
                var id = JsonSerializer.Deserialize<string>(op.Payload)!;
                try { await api.DeleteAsync("/api/favorites/" + Uri.EscapeDataString(id)); }
                catch (ApiException ex) when (ex.IsNotFound) { }
                break;

            case PendingOperation.RecordPlay:
                await api.PostAsync<HistoryEntryDto>("/api/history", JsonSerializer.Deserialize<RecordPlayRequest>(op.Payload)!);
                break;
        }
    }
}
