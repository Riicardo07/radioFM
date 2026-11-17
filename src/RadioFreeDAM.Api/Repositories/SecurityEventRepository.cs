using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface ISecurityEventRepository
{
    Task AddAsync(SecurityEvent entry, CancellationToken ct = default);
    Task<List<SecurityEvent>> GetRecentAsync(int userId, int take, CancellationToken ct = default);
}

/// <summary>Actividad de seguridad. Solo se guardan las últimas <see cref="KeepPerUser"/> de cada usuario.</summary>
public class SecurityEventRepository(AppDbContext db) : ISecurityEventRepository
{
    public const int KeepPerUser = 50;

    public async Task AddAsync(SecurityEvent entry, CancellationToken ct = default)
    {
        db.SecurityEvents.Add(entry);
        await db.SaveChangesAsync(ct);

        // Poda: la tabla no crece sin límite.
        var oldIds = await db.SecurityEvents.AsNoTracking()
            .Where(e => e.UserId == entry.UserId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Skip(KeepPerUser)
            .Select(e => e.Id)
            .ToListAsync(ct);
        if (oldIds.Count > 0)
            await db.SecurityEvents.Where(e => oldIds.Contains(e.Id)).ExecuteDeleteAsync(ct);
    }

    public Task<List<SecurityEvent>> GetRecentAsync(int userId, int take, CancellationToken ct = default) =>
        db.SecurityEvents.AsNoTracking()
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Take(Math.Clamp(take, 1, KeepPerUser))
            .ToListAsync(ct);
}
