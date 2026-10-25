using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

public interface IHistoryService
{
    Task<ServiceResult<List<HistoryEntryDto>>> GetAsync(int userId, int? limit, CancellationToken ct = default);
    Task<ServiceResult<HistoryEntryDto>> RecordAsync(int userId, RecordPlayRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default);
    Task<ServiceResult<int>> ClearAsync(int userId, CancellationToken ct = default);
}

/// <summary>Historial de escucha: qué emisoras ha oído el usuario, cuántas veces y cuándo fue la última.</summary>
public class HistoryService(IHistoryRepository history, IUserRepository users) : IHistoryService
{
    private const int MaxLimit = 100;
    private static readonly string[] Kinds = { "radio", "spotify", "youtube" };

    public async Task<ServiceResult<List<HistoryEntryDto>>> GetAsync(int userId, int? limit, CancellationToken ct = default)
    {
        var take = Math.Clamp(limit ?? 30, 1, MaxLimit);
        var list = await history.GetRecentAsync(userId, take, ct);
        return ServiceResult<List<HistoryEntryDto>>.Ok(list.Select(ToDto).ToList());
    }

    public async Task<ServiceResult<HistoryEntryDto>> RecordAsync(int userId, RecordPlayRequest r, CancellationToken ct = default)
    {
        var kind = r.Kind?.Trim().ToLowerInvariant() ?? string.Empty;
        var itemId = r.ItemId?.Trim() ?? string.Empty;
        var name = r.Name?.Trim() ?? string.Empty;
        var playUrl = r.PlayUrl?.Trim() ?? string.Empty;

        if (!Kinds.Contains(kind))
            return Fail(ServiceError.Validation, "Tipo de emisora no válido.");
        if (itemId.Length is 0 or > 80)
            return Fail(ServiceError.Validation, "Falta el identificador de la emisora.");
        if (name.Length == 0)
            return Fail(ServiceError.Validation, "Falta el nombre de la emisora.");
        if (!Uri.TryCreate(playUrl, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            return Fail(ServiceError.Validation, "La dirección de reproducción no es válida.");
        if (kind == "spotify" && !playUrl.StartsWith("https://open.spotify.com/embed/", StringComparison.OrdinalIgnoreCase))
            return Fail(ServiceError.Validation, "La dirección de Spotify no es válida.");
        if (kind == "youtube" && !YouTubeClient.IsYouTubeUrl(playUrl))
            return Fail(ServiceError.Validation, "La dirección de YouTube no es válida.");

        if (await users.GetByIdAsync(userId, ct) is null)
            return Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        var now = DateTime.UtcNow;
        var entry = await history.FindAsync(userId, kind, itemId, ct);

        if (entry is null)
        {
            entry = new PlayHistoryEntry
            {
                UserId = userId,
                Kind = kind,
                ItemId = itemId,
                FirstPlayedAt = now,
                PlayCount = 0
            };
            Apply(entry, r, name, playUrl, now);
            try
            {
                await history.AddAsync(entry, ct);
            }
            catch (DbUpdateException)
            {
                // Dos peticiones a la vez para la misma emisora: la otra ya la creó, la actualizamos.
                entry = await history.FindAsync(userId, kind, itemId, ct);
                if (entry is null) throw;
                Apply(entry, r, name, playUrl, now);
                await history.SaveAsync(ct);
            }
        }
        else
        {
            Apply(entry, r, name, playUrl, now);
            await history.SaveAsync(ct);
        }

        return ServiceResult<HistoryEntryDto>.Ok(ToDto(entry));
    }

    public async Task<ServiceResult<bool>> RemoveAsync(int userId, int id, CancellationToken ct = default) =>
        await history.RemoveAsync(userId, id, ct)
            ? ServiceResult<bool>.Ok(true)
            : ServiceResult<bool>.Fail(ServiceError.NotFound, "Esa entrada ya no está en tu historial.");

    public async Task<ServiceResult<int>> ClearAsync(int userId, CancellationToken ct = default) =>
        ServiceResult<int>.Ok(await history.ClearAsync(userId, ct));

    /// <summary>Actualiza los datos visibles (por si la emisora cambió de nombre o logo) y suma una escucha.</summary>
    private static void Apply(PlayHistoryEntry e, RecordPlayRequest r, string name, string playUrl, DateTime now)
    {
        e.Name = Truncate(name, 200)!;
        e.Subtitle = Truncate(r.Subtitle?.Trim(), 200);
        e.ImageUrl = Truncate(r.ImageUrl?.Trim(), 1000);
        e.PlayUrl = Truncate(playUrl, 1000)!;
        e.LastPlayedAt = now;
        e.PlayCount++;
    }

    private static string? Truncate(string? s, int max) =>
        string.IsNullOrEmpty(s) ? null : (s.Length <= max ? s : s[..max]);

    private static ServiceResult<HistoryEntryDto> Fail(ServiceError e, string m) => ServiceResult<HistoryEntryDto>.Fail(e, m);

    private static HistoryEntryDto ToDto(PlayHistoryEntry h) => new(
        h.Id, h.Kind, h.ItemId, h.Name, h.Subtitle, h.ImageUrl, h.PlayUrl, h.PlayCount,
        DateTime.SpecifyKind(h.FirstPlayedAt, DateTimeKind.Utc),
        DateTime.SpecifyKind(h.LastPlayedAt, DateTimeKind.Utc));
}
