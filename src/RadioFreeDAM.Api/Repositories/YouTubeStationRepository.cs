using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface IYouTubeStationRepository
{
    Task<List<YouTubeStation>> GetByUserAsync(int userId, CancellationToken ct = default);
    Task<bool> ExistsAsync(int userId, string kind, string youTubeId, CancellationToken ct = default);
    Task AddAsync(YouTubeStation station, CancellationToken ct = default);
    Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default);
}

/// <summary>Único punto de acceso a la tabla de emisoras YouTube.</summary>
public class YouTubeStationRepository(AppDbContext db) : IYouTubeStationRepository
{
    public async Task<List<YouTubeStation>> GetByUserAsync(int userId, CancellationToken ct = default)
    {
        var list = await db.YouTubeStations.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct);
        return list.OrderByDescending(s => s.CreatedAt).ToList();
    }

    public Task<bool> ExistsAsync(int userId, string kind, string youTubeId, CancellationToken ct = default) =>
        db.YouTubeStations.AnyAsync(s => s.UserId == userId && s.Kind == kind && s.YouTubeId == youTubeId, ct);

    public async Task AddAsync(YouTubeStation station, CancellationToken ct = default)
    {
        db.YouTubeStations.Add(station);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> RemoveAsync(int userId, int id, CancellationToken ct = default)
    {
        var s = await db.YouTubeStations.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);
        if (s is null) return false;
        db.YouTubeStations.Remove(s);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
