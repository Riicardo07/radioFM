using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Perfil: datos del usuario, estadísticas, historial, ajustes y cerrar sesión.</summary>
public partial class ProfileViewModel(
    SessionService session,
    AuthService auth,
    FavoritesService favorites,
    HistoryService history,
    SpotifyStationsService spotifyStations,
    YouTubeStationsService youTubeStations,
    SettingsService settings,
    PlayerViewModel player) : BaseViewModel
{
    [ObservableProperty] private string displayName = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string initial = "?";
    [ObservableProperty] private int favoritesCount;
    [ObservableProperty] private int spotifyCount;
    [ObservableProperty] private int totalPlays;
    [ObservableProperty] private string serverUrl = string.Empty;
    [ObservableProperty] private string lastListened = "—";

    [RelayCommand]
    private async Task AppearingAsync()
    {
        DisplayName = session.User?.DisplayName ?? "";
        Email = session.User?.Email ?? "";
        Initial = string.IsNullOrEmpty(DisplayName) ? "?" : DisplayName.Trim()[..1].ToUpperInvariant();
        FavoritesCount = favorites.Count;
        ServerUrl = settings.ApiBaseUrl;
        UpdateHistoryStats();

        try
        {
            var spotifyTask = spotifyStations.GetAsync();
            var youTubeTask = youTubeStations.GetAsync();
            await Task.WhenAll(spotifyTask, youTubeTask);
            SpotifyCount = spotifyTask.Result.Count + youTubeTask.Result.Count;
            await history.LoadAsync();
            UpdateHistoryStats();
        }
        catch (ApiException) { /* se muestran los datos que ya tenemos */ }
    }

    private void UpdateHistoryStats()
    {
        TotalPlays = history.TotalPlays;
        var last = history.Items.FirstOrDefault();
        LastListened = last is null ? "Aún no has escuchado nada" : $"{last.Name} · {last.LastPlayedText}";
    }

    [RelayCommand]
    private Task GoToHistoryAsync() => Shell.Current.GoToAsync("history");

    [RelayCommand]
    private Task GoToSettingsAsync() => Shell.Current.GoToAsync("settings");

    [RelayCommand]
    private async Task LogoutAsync()
    {
        if (!await ConfirmAsync("Cerrar sesión", "¿Seguro que quieres salir de tu cuenta?", "Salir", "Cancelar")) return;

        player.Reset();
        favorites.Clear();
        history.Reset();
        auth.Logout();
        await Shell.Current.GoToAsync("//login");
    }
}
