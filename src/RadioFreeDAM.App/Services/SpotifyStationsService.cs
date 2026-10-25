using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>Emisoras Spotify del usuario (se guardan en la API, igual que las favoritas).</summary>
public class SpotifyStationsService(ApiClient api)
{
    public Task<List<SpotifyStationDto>> GetAsync(CancellationToken ct = default) =>
        api.GetAsync<List<SpotifyStationDto>>("/api/spotify-stations", ct);

    public Task<SpotifyStationDto> AddAsync(string url) =>
        api.PostAsync<SpotifyStationDto>("/api/spotify-stations", new AddSpotifyStationRequest(url.Trim()));

    public Task RemoveAsync(int id) =>
        api.DeleteAsync($"/api/spotify-stations/{id}");
}
