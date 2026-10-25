using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

public interface IYouTubeStationService
{
    Task<ServiceResult<List<YouTubeStationDto>>> GetAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<YouTubeStationDto>> AddAsync(int userId, AddYouTubeStationRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default);
}

/// <summary>Crear emisoras a partir de links de playlists o vídeos de YouTube.</summary>
public class YouTubeStationService(
    IYouTubeStationRepository stations,
    IUserRepository users,
    IYouTubeClient youTube) : IYouTubeStationService
{
    public async Task<ServiceResult<List<YouTubeStationDto>>> GetAsync(int userId, CancellationToken ct = default)
    {
        var list = await stations.GetByUserAsync(userId, ct);
        return ServiceResult<List<YouTubeStationDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<YouTubeStationDto>> AddAsync(int userId, AddYouTubeStationRequest request, CancellationToken ct = default)
    {
        var url = request.Url?.Trim() ?? string.Empty;
        if (url.Length is 0 or > 500)
            return Fail(ServiceError.Validation, "Pega el link de una playlist o un vídeo de YouTube.");

        var reference = YouTubeClient.Parse(url);
        if (reference is null)
            return Fail(ServiceError.Validation,
                "Ese link no es de YouTube. Ejemplo: https://www.youtube.com/playlist?list=…");

        if (await users.GetByIdAsync(userId, ct) is null)
            return Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        if (await stations.ExistsAsync(userId, reference.Kind, reference.Id, ct))
            return Fail(ServiceError.Conflict, "Ya tienes esa lista de YouTube como emisora.");

        try
        {
            var info = await youTube.GetInfoAsync(reference, ct);
            if (info is null)
                return Fail(ServiceError.NotFound, "YouTube no encuentra esa lista o vídeo. ¿Es privado o se ha borrado?");

            var entity = new YouTubeStation
            {
                UserId = userId,
                Kind = reference.Kind,
                YouTubeId = reference.Id,
                Name = info.Title.Length > 200 ? info.Title[..200] : info.Title,
                ImageUrl = info.ThumbnailUrl is { Length: <= 1000 } t ? t : null
            };

            try
            {
                await stations.AddAsync(entity, ct);
            }
            catch (DbUpdateException)
            {
                return Fail(ServiceError.Conflict, "Ya tienes esa lista de YouTube como emisora.");
            }

            return ServiceResult<YouTubeStationDto>.Ok(ToDto(entity));
        }
        catch (YouTubeException ex)
        {
            return Fail(ServiceError.External, ex.Message);
        }
    }

    public async Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default) =>
        await stations.RemoveAsync(userId, id, ct)
            ? ServiceResult<bool>.Ok(true)
            : ServiceResult<bool>.Fail(ServiceError.NotFound, "Esa emisora no existe.");

    private static ServiceResult<YouTubeStationDto> Fail(ServiceError e, string m) => ServiceResult<YouTubeStationDto>.Fail(e, m);

    private static YouTubeStationDto ToDto(YouTubeStation s)
    {
        var r = new YouTubeRef(s.Kind, s.YouTubeId);
        return new YouTubeStationDto(s.Id, s.Kind, s.YouTubeId, s.Name, s.ImageUrl, r.PlayUrl, r.OpenUrl,
            DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc));
    }
}
