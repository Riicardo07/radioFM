using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App;

public partial class App : Application
{
    private readonly AppShell _shell;

    public App(AppShell shell, ApiClient api, SessionService session, FavoritesService favorites, HistoryService history, PlayerViewModel player)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
        _shell = shell;

        // Si la API rechaza el token (caducado o usuario inexistente) volvemos al login.
        api.SessionExpired += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!session.IsLoggedIn) return;
            player.Reset();
            favorites.Clear();
            history.Reset();
            session.End();
            await Shell.Current.GoToAsync("//login");
            await Shell.Current.DisplayAlertAsync("Sesión caducada", "Vuelve a iniciar sesión.", "Aceptar");
        });
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_shell) { Title = "RadioFreeDAM", MinimumWidth = 380, MinimumHeight = 600 };
}
