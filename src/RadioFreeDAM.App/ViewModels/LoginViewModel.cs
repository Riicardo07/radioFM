using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.ViewModels;

public partial class LoginViewModel(
    AuthService auth,
    FavoritesService favorites,
    SessionService session,
    ConnectionMonitor monitor) : BaseViewModel
{
    private bool _restoreTried;

    [ObservableProperty]
    private string email = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    [ObservableProperty]
    private bool rememberMe = true;

    [ObservableProperty]
    private bool isRestoring;

    /// <summary>Mejora "recordar sesión": al abrir la app entra directamente si había sesión guardada.</summary>
    [RelayCommand]
    private async Task AppearingAsync()
    {
        if (_restoreTried) return;
        _restoreTried = true;

        IsRestoring = true;
        try
        {
            // Primero se localiza el servidor (en un móvil real lo busca solo en la red local).
            await monitor.CheckNowAsync();

            if (await auth.TryRestoreSessionAsync())
            {
                _ = monitor.SyncPendingAsync();
                await EnterAppAsync(favorites);
            }
        }
        finally
        {
            IsRestoring = false;
        }
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrEmpty(Password))
        {
            ErrorMessage = "Introduce tu correo y tu contraseña.";
            return;
        }

        IsBusy = true;
        try
        {
            await auth.LoginAsync(Email, Password, RememberMe);
            Password = string.Empty;
            _ = monitor.SyncPendingAsync();
            await EnterAppAsync(favorites);
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.IsUnavailable
                ? ex.Message + "\nMientras tanto puedes pulsar «Escuchar sin cuenta»."
                : ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Modo invitado: escuchar la radio sin cuenta (o con el servidor caído). Las favoritas y el
    /// historial se guardan solo en este dispositivo.
    /// </summary>
    [RelayCommand]
    private async Task ContinueAsGuestAsync()
    {
        ErrorMessage = null;
        session.StartGuest();
        await EnterAppAsync(favorites);
    }

    [RelayCommand]
    private Task GoToRegisterAsync() => Shell.Current.GoToAsync("register");

    [RelayCommand]
    private Task GoToSettingsAsync() => Shell.Current.GoToAsync("settings");

    /// <summary>Carga las favoritas (para pintar los corazones) y entra en las pestañas principales.</summary>
    public static async Task EnterAppAsync(FavoritesService favorites)
    {
        try { await favorites.LoadAsync(); }
        catch (ApiException) { /* se reintentará en la pestaña Favoritos */ }
        catch (Exception ex) { Helpers.CrashLog.Write("EnterApp.Favorites", ex); }
        await Shell.Current.GoToAsync("//main/home");
    }
}
