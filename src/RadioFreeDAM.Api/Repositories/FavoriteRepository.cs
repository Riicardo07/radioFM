using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface IFavoriteRepository
{
    Task<List<Favorite>> GetByUserAsync(int userId, CancellationToken ct = default);
    Task<bool> ExistsAsync(int userId, string stationId, CancellationToken ct = default);
    Task AddAsync(Favorite favorite, CancellationToken ct = default);
    Task<bool> RemoveAsync(int userId, string stationId, CancellationToken ct = default);
}

/// <summary>Único punto de acceso a la tabla de favoritas.</summary>
public class FavoriteRepository(AppDbContext db) : IFavoriteRepository
{
    public Task<List<Favorite>> GetByUserAsync(int userId, CancellationToken ct = default) =>
        db.Favorites.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderByDescending(f => f.AddedAt)
            .ToListAsync(ct);

    public Task<bool> ExistsAsync(int userId, string stationId, CancellationToken ct = default) =>
        db.Favorites.AnyAsync(f => f.UserId == userId && f.StationId == stationId, ct);

    public async Task AddAsync(Favorite favorite, CancellationToken ct = default)
    {
        db.Favorites.Add(favorite);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> RemoveAsync(int userId, string stationId, CancellationToken ct = default)
    {
        var fav = await db.Favorites.FirstOrDefaultAsync(f => f.UserId == userId && f.StationId == stationId, ct);
        if (fav is null) return false;
        db.Favorites.Remove(fav);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
