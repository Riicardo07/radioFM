using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

public interface IFavoriteService
{
    Task<ServiceResult<List<FavoriteDto>>> GetAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<FavoriteDto>> AddAsync(int userId, AddFavoriteRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> RemoveAsync(int userId, string stationId, CancellationToken ct = default);
}

/// <summary>Reglas de negocio de las favoritas.</summary>
public class FavoriteService(IFavoriteRepository favorites, IUserRepository users) : IFavoriteService
{
    public async Task<ServiceResult<List<FavoriteDto>>> GetAsync(int userId, CancellationToken ct = default)
    {
        var list = await favorites.GetByUserAsync(userId, ct);
        return ServiceResult<List<FavoriteDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<FavoriteDto>> AddAsync(int userId, AddFavoriteRequest r, CancellationToken ct = default)
    {
        var stationId = r.StationId?.Trim() ?? string.Empty;
        var name = r.Name?.Trim() ?? string.Empty;
        var stream = r.StreamUrl?.Trim() ?? string.Empty;

        if (stationId.Length is 0 or > 64)
            return Fail(ServiceError.Validation, "Falta el identificador de la emisora.");
        if (name.Length == 0)
            return Fail(ServiceError.Validation, "Falta el nombre de la emisora.");
        if (!Uri.TryCreate(stream, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return Fail(ServiceError.Validation, "La dirección de streaming no es válida.");

        // El favorito debe pertenecer a un usuario existente.
        if (await users.GetByIdAsync(userId, ct) is null)
            return Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        if (await favorites.ExistsAsync(userId, stationId, ct))
            return Fail(ServiceError.Conflict, "Esta emisora ya está en tus favoritas.");

        var fav = new Favorite
        {
            UserId = userId,
            StationId = stationId,
            Name = Truncate(name, 200)!,
            StreamUrl = stream,
            FaviconUrl = Truncate(r.FaviconUrl?.Trim(), 1000),
            Tags = Truncate(r.Tags?.Trim(), 500),
            Country = Truncate(r.Country?.Trim(), 100)
        };

        try
        {
            await favorites.AddAsync(fav, ct);
        }
        catch (DbUpdateException)
        {
            return Fail(ServiceError.Conflict, "Esta emisora ya está en tus favoritas.");
        }

        return ServiceResult<FavoriteDto>.Ok(ToDto(fav));
    }

    public async Task<ServiceResult<bool>> RemoveAsync(int userId, string stationId, CancellationToken ct = default)
    {
        var removed = await favorites.RemoveAsync(userId, stationId, ct);
        return removed
            ? ServiceResult<bool>.Ok(true)
            : ServiceResult<bool>.Fail(ServiceError.NotFound, "Esa emisora no está en tus favoritas.");
    }

    private static ServiceResult<FavoriteDto> Fail(ServiceError e, string msg) => ServiceResult<FavoriteDto>.Fail(e, msg);

    private static string? Truncate(string? s, int max) =>
        string.IsNullOrEmpty(s) ? null : (s.Length <= max ? s : s[..max]);

    private static FavoriteDto ToDto(Favorite f) =>
        new(f.StationId, f.Name, f.StreamUrl, f.FaviconUrl, f.Tags, f.Country, f.AddedAt);
}
