using RadioFreeDAM.App.Views;

namespace RadioFreeDAM.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Pantallas que se apilan encima (no son pestañas).
        Routing.RegisterRoute("register", typeof(RegisterPage));
        Routing.RegisterRoute("settings", typeof(SettingsPage));
        Routing.RegisterRoute("history", typeof(HistoryPage));
        Routing.RegisterRoute("spotifylogin", typeof(SpotifyLoginPage));
        Routing.RegisterRoute("security", typeof(SecurityPage));
    }
}
