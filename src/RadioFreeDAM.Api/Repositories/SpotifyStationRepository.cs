using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface ISpotifyStationRepository
{
    Task<List<SpotifyStation>> GetByUserAsync(int userId, CancellationToken ct = default);
    Task<bool> ExistsAsync(int userId, string kind, string spotifyId, CancellationToken ct = default);
    Task AddAsync(SpotifyStation station, CancellationToken ct = default);
    Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default);
}

/// <summary>Único punto de acceso a la tabla de emisoras Spotify.</summary>
public class SpotifyStationRepository(AppDbContext db) : ISpotifyStationRepository
{
    public Task<List<SpotifyStation>> GetByUserAsync(int userId, CancellationToken ct = default) =>
        db.SpotifyStations.AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

    public Task<bool> ExistsAsync(int userId, string kind, string spotifyId, CancellationToken ct = default) =>
        db.SpotifyStations.AnyAsync(s => s.UserId == userId && s.Kind == kind && s.SpotifyId == spotifyId, ct);

    public async Task AddAsync(SpotifyStation station, CancellationToken ct = default)
    {
        db.SpotifyStations.Add(station);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default)
    {
        var s = await db.SpotifyStations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
        if (s is null) return false;
        db.SpotifyStations.Remove(s);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
