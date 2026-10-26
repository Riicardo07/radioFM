using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App;

public partial class App : Application
{
    private readonly AppShell _shell;

    public App(AppShell shell, ApiClient api, SessionService session, SignOutService signOut)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
        _shell = shell;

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
