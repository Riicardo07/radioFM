using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>
/// Reproduce el contenido de una emisora Spotify con el reproductor OFICIAL de Spotify (embed).
/// Sin sesión de Spotify suenan fragmentos de 30 s; tras iniciar sesión, las canciones completas.
/// </summary>
public partial class SpotifyPlayerViewModel(PlayerViewModel radio) : BaseViewModel, IQueryAttributable
{
    private const string LoginUrl = "https://accounts.spotify.com/login?continue=";

    [ObservableProperty] private SpotifyStationDto? station;
    [ObservableProperty] private WebViewSource? webSource;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("station", out var value) && value is SpotifyStationDto s)
        {
            // Solo un audio a la vez: paramos la radio.
            radio.Stop();
            Station = s;
            Title = s.Name;
            WebSource = Url(s.EmbedUrl);
        }
    }

    /// <summary>Inicia sesión dentro del reproductor para escuchar canciones completas.</summary>
    [RelayCommand]
    private void Login()
    {
        if (Station is null) return;
        WebSource = Url(LoginUrl + Uri.EscapeDataString(Station.EmbedUrl));
    }

    [RelayCommand]
    private void Reload()
    {
        if (Station is null) return;
        WebSource = Url(Station.EmbedUrl);
    }

    [RelayCommand]
    private async Task OpenInSpotifyAsync()
    {
        if (Station is null) return;
        try
        {
            if (!await Launcher.Default.TryOpenAsync(new Uri($"spotify:{Station.Kind}:{Station.SpotifyId}")))
                await Launcher.Default.OpenAsync(new Uri(Station.OpenUrl));
        }
        catch
        {
            await AlertAsync("Spotify", "No se pudo abrir Spotify.");
        }
    }

    /// <summary>Al salir de la pantalla vaciamos el reproductor para que deje de sonar.</summary>
    public void Leave() => WebSource = Url("about:blank");

    private static UrlWebViewSource Url(string url) => new() { Url = url };
}
