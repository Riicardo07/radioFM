using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

public interface ISpotifyStationService
{
    Task<ServiceResult<List<SpotifyStationDto>>> GetAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<SpotifyStationDto>> AddAsync(int userId, AddSpotifyStationRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default);
}

/// <summary>Crear emisoras a partir de links de playlists/álbumes de Spotify.</summary>
public class SpotifyStationService(
    ISpotifyStationRepository stations,
    IUserRepository users,
    ISpotifyClient spotify) : ISpotifyStationService
{
    public async Task<ServiceResult<List<SpotifyStationDto>>> GetAsync(int userId, CancellationToken ct = default)
    {
        var list = await stations.GetByUserAsync(userId, ct);
        return ServiceResult<List<SpotifyStationDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<SpotifyStationDto>> AddAsync(int userId, AddSpotifyStationRequest request, CancellationToken ct = default)
    {
        var url = request.Url?.Trim() ?? string.Empty;
        if (url.Length is 0 or > 500)
            return Fail(ServiceError.Validation, "Pega el link de una playlist o un álbum de Spotify.");

        if (await users.GetByIdAsync(userId, ct) is null)
            return Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        try
        {
            var reference = await spotify.ResolveLinkAsync(url, ct);
            if (reference is null)
                return Fail(ServiceError.Validation,
                    "Ese link no es de una playlist o álbum de Spotify. Ejemplo: https://open.spotify.com/playlist/…");

            if (await stations.ExistsAsync(userId, reference.Kind, reference.Id, ct))
                return Fail(ServiceError.Conflict, "Ya tienes esa playlist como emisora.");

            var info = await spotify.GetInfoAsync(reference, ct);
            if (info is null)
                return Fail(ServiceError.NotFound, "Spotify no encuentra esa playlist. ¿Es privada o se ha borrado?");

            var entity = new SpotifyStation
            {
                UserId = userId,
                Kind = reference.Kind,
                SpotifyId = reference.Id,
                Name = info.Title.Length > 200 ? info.Title[..200] : info.Title,
                ImageUrl = info.ThumbnailUrl is { Length: <= 1000 } t ? t : null
            };

            try
            {
                await stations.AddAsync(entity, ct);
            }
            catch (DbUpdateException)
            {
                return Fail(ServiceError.Conflict, "Ya tienes esa playlist como emisora.");
            }

            return ServiceResult<SpotifyStationDto>.Ok(ToDto(entity));
        }
        catch (SpotifyException ex)
        {
            return Fail(ServiceError.External, ex.Message);
        }
    }

    public async Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default) =>
        await stations.RemoveAsync(userId, id, ct)
            ? ServiceResult<bool>.Ok(true)
            : ServiceResult<bool>.Fail(ServiceError.NotFound, "Esa emisora no existe.");

    private static ServiceResult<SpotifyStationDto> Fail(ServiceError e, string m) => ServiceResult<SpotifyStationDto>.Fail(e, m);

    private static SpotifyStationDto ToDto(SpotifyStation s)
    {
        var r = new SpotifyRef(s.Kind, s.SpotifyId);
        return new SpotifyStationDto(s.Id, s.Kind, s.SpotifyId, s.Name, s.ImageUrl, r.EmbedUrl, r.OpenUrl, s.CreatedAt);
    }
}
