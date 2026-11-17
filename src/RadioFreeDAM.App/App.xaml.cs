using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App;

public partial class App : Application
{
    private readonly AppShell _shell;

    public App(AppShell shell, ApiClient api, SessionService session, SignOutService signOut, ConnectionMonitor monitor)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
        _shell = shell;

        // Vigila la conexión con la API: si cae, la app sigue con los datos guardados y al volver sincroniza.
        monitor.Start();

        // Si la API rechaza el token (caducado, revocado o usuario borrado) volvemos al login.
        api.SessionExpired += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!session.IsLoggedIn) return;
            await signOut.SignOutAsync("Sesión caducada", "Vuelve a iniciar sesión.");
        });
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_shell) { Title = "RadioFreeDAM", MinimumWidth = 380, MinimumHeight = 600 };
}
