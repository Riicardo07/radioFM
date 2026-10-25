using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Pantalla Perfil: datos del usuario, pequeñas estadísticas, ajustes y cerrar sesión.</summary>
public partial class ProfileViewModel(
    SessionService session,
    AuthService auth,
    FavoritesService favorites,
    SettingsService settings,
    PlayerViewModel player) : BaseViewModel
{
    [ObservableProperty] private string displayName = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string initial = "?";
    [ObservableProperty] private int favoritesCount;
    [ObservableProperty] private string serverUrl = string.Empty;

    [RelayCommand]
    private void Appearing()
    {
        DisplayName = session.User?.DisplayName ?? "";
        Email = session.User?.Email ?? "";
        Initial = string.IsNullOrEmpty(DisplayName) ? "?" : DisplayName[..1].ToUpperInvariant();
        FavoritesCount = favorites.Count;
        ServerUrl = settings.ApiBaseUrl;
    }

    [RelayCommand]
    private Task GoToSettingsAsync() => Shell.Current.GoToAsync("settings");

    [RelayCommand]
    private async Task LogoutAsync()
    {
        if (!await ConfirmAsync("Cerrar sesión", "¿Seguro que quieres salir?", "Salir", "Cancelar")) return;

        player.Reset();
        favorites.Clear();
        auth.Logout();
        await Shell.Current.GoToAsync("//login");
    }
}
