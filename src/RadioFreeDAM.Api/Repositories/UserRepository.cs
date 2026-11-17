using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Repositories;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);

    /// <summary>Versión actual de los tokens del usuario (0 si nunca se ha cambiado).</summary>
    Task<int> GetTokenVersionAsync(int userId, CancellationToken ct = default);

    /// <summary>Invalida todos los tokens emitidos hasta ahora y devuelve la nueva versión.</summary>
    Task<int> IncrementTokenVersionAsync(int userId, CancellationToken ct = default);

    Task UpdatePasswordAsync(int userId, string passwordHash, CancellationToken ct = default);

    /// <summary>Borra el usuario y, en cascada, sus favoritas, playlists, historial y datos de seguridad.</summary>
    Task<bool> DeleteAsync(int userId, CancellationToken ct = default);
}

/// <summary>Único punto de acceso a las tablas de usuarios.</summary>
public class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(int id, CancellationToken ct = default) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
        db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> GetTokenVersionAsync(int userId, CancellationToken ct = default) =>
        await db.UserSecurity.AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => (int?)s.TokenVersion)
            .FirstOrDefaultAsync(ct) ?? 0;

    public async Task<int> IncrementTokenVersionAsync(int userId, CancellationToken ct = default)
    {
        var security = await GetOrCreateSecurityAsync(userId, ct);
        security.TokenVersion++;
        await db.SaveChangesAsync(ct);
        return security.TokenVersion;
    }

    public async Task UpdatePasswordAsync(int userId, string passwordHash, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new InvalidOperationException("Usuario no encontrado.");
        user.PasswordHash = passwordHash;

        var security = await GetOrCreateSecurityAsync(userId, ct);
        security.PasswordChangedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> DeleteAsync(int userId, CancellationToken ct = default)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct)) return false;

        // Todo o nada: si algo falla a mitad, no queda una cuenta a medio borrar.
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Borrado explícito de los datos dependientes: no dependemos de que la BD tenga activadas
        // las claves foráneas en cascada (SQLite las trae desactivadas por defecto en algunas versiones).
        await db.Favorites.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.SpotifyStations.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.YouTubeStations.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.PlayHistory.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserSecurity.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.SecurityEvents.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);

        await db.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);

        // Las entidades que hubiera cargadas en memoria ya no existen en la BD.
        db.ChangeTracker.Clear();
        return true;
    }

    private async Task<UserSecurity> GetOrCreateSecurityAsync(int userId, CancellationToken ct)
    {
        var security = await db.UserSecurity.FirstOrDefaultAsync(s => s.UserId == userId, ct);
        if (security is null)
        {
            security = new UserSecurity { UserId = userId };
            db.UserSecurity.Add(security);
        }
        return security;
    }
}
