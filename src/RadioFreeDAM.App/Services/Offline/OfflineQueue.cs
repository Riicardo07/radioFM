using System.Text.Json;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>Cambio hecho sin conexión que hay que enviar a la API cuando vuelva.</summary>
public record PendingOperation(string Type, string Payload, DateTime CreatedAt)
{
    public const string AddFavorite = "favorite_add";
    public const string RemoveFavorite = "favorite_remove";
    public const string RecordPlay = "history_record";
}

/// <summary>
/// Cola (cifrada, en el dispositivo) de cambios hechos sin conexión: favoritas y escuchas.
/// Cada usuario tiene la suya. La envía <see cref="SyncService"/> en cuanto la API responde.
/// </summary>
public class OfflineQueue(LocalStore store, SessionService session)
{
    private const string Key = "pending-operations";
    private const int MaxItems = 500; // nunca crece sin límite
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task EnqueueAsync<T>(string type, T payload)
    {
        if (session.IsGuest) return; // el invitado no tiene cuenta con la que sincronizar
        await _lock.WaitAsync();
        try
        {
            var items = await store.ReadAsync<List<PendingOperation>>(session.StorageScope, Key) ?? new();
            items.Add(new PendingOperation(type, JsonSerializer.Serialize(payload), DateTime.UtcNow));
            if (items.Count > MaxItems) items.RemoveRange(0, items.Count - MaxItems);
            await store.WriteAsync(session.StorageScope, Key, items);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<List<PendingOperation>> PeekAllAsync()
    {
        if (session.IsGuest || session.User is null) return new();
        return await store.ReadAsync<List<PendingOperation>>(session.StorageScope, Key) ?? new();
    }

    /// <summary>Quita las primeras <paramref name="count"/> operaciones (ya enviadas o descartadas).</summary>
    public async Task RemoveFirstAsync(int count)
    {
        await _lock.WaitAsync();
        try
        {
            var items = await store.ReadAsync<List<PendingOperation>>(session.StorageScope, Key) ?? new();
            items.RemoveRange(0, Math.Min(count, items.Count));
            await store.WriteAsync(session.StorageScope, Key, items);
        }
        finally
        {
            _lock.Release();
        }
    }
}
