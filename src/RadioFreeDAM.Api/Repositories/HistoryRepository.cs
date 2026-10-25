using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface IHistoryRepository
{
    Task<List<PlayHistoryEntry>> GetRecentAsync(int userId, int limit, CancellationToken ct = default);
    Task<PlayHistoryEntry?> FindAsync(int userId, string kind, string itemId, CancellationToken ct = default);
    Task AddAsync(PlayHistoryEntry entry, CancellationToken ct = default);
    Task SaveAsync(CancellationToken ct = default);
    Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default);
    Task<int> ClearAsync(int userId, CancellationToken ct = default);
}

/// <summary>Único punto de acceso a la tabla del historial de escucha.</summary>
public class HistoryRepository(AppDbContext db) : IHistoryRepository
{
    public async Task<List<PlayHistoryEntry>> GetRecentAsync(int userId, int limit, CancellationToken ct = default)
    {
        // SQLite no ordena DateTime en el servidor de forma fiable con todos los proveedores:
        // traemos las del usuario y ordenamos en memoria (son pocas filas).
        var list = await db.PlayHistory.AsNoTracking().Where(h => h.UserId == userId).ToListAsync(ct);
        return list.OrderByDescending(h => h.LastPlayedAt).Take(limit).ToList();
    }

    public Task<PlayHistoryEntry?> FindAsync(int userId, string kind, string itemId, CancellationToken ct = default) =>
        db.PlayHistory.FirstOrDefaultAsync(h => h.UserId == userId && h.Kind == kind && h.ItemId == itemId, ct);

    public async Task AddAsync(PlayHistoryEntry entry, CancellationToken ct = default)
    {
        db.PlayHistory.Add(entry);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default)
    {
        var entry = await db.PlayHistory.FirstOrDefaultAsync(h => h.Id == id && h.UserId == userId, ct);
        if (entry is null) return false;
        db.PlayHistory.Remove(entry);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public Task<int> ClearAsync(int userId, CancellationToken ct = default) =>
        db.PlayHistory.Where(h => h.UserId == userId).ExecuteDeleteAsync(ct);
}
