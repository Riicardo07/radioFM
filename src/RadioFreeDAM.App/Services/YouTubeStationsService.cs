using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>Emisoras de YouTube del usuario (se guardan en la API).</summary>
public class YouTubeStationsService(ApiClient api)
{
    public static bool IsYouTubeLink(string? text)
    {
        var t = text?.Trim().ToLowerInvariant() ?? "";
        return t.Contains("youtube.com/") || t.Contains("youtu.be/");
    }

    public Task<List<YouTubeStationDto>> GetAsync(CancellationToken ct = default) =>
        api.GetAsync<List<YouTubeStationDto>>("/api/youtube-stations", ct);

    public Task<YouTubeStationDto> AddAsync(string url) =>
        api.PostAsync<YouTubeStationDto>("/api/youtube-stations", new AddYouTubeStationRequest(url.Trim()));

    public Task RemoveAsync(int id) =>
        api.DeleteAsync($"/api/youtube-stations/{id}");
}
