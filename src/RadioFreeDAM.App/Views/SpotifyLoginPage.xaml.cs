using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

/// <summary>
/// Pantalla de login de Spotify. Cuando Spotify redirige a open.spotify.com significa que el
/// usuario ya ha iniciado sesión: cerramos la pantalla y recargamos el reproductor.
/// </summary>
public partial class SpotifyLoginPage : ContentPage
{
    private const string AfterLoginUrl = "https://open.spotify.com/";
    private const string LoginUrl = "https://accounts.spotify.com/login?continue=";

    private readonly PlayerViewModel _player;
    private bool _finished;

    public SpotifyLoginPage(PlayerViewModel player)
    {
        InitializeComponent();
        _player = player;

        CloseButton.Command = new Command(async () => await CloseAsync(loggedIn: false));
        Web.Navigating += OnNavigating;
        Web.Navigated += OnNavigated;
        Web.Source = new UrlWebViewSource { Url = LoginUrl + Uri.EscapeDataString(AfterLoginUrl) };
    }

    private void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        Progress.IsVisible = true;
        Progress.Progress = 0.2;
        _ = Progress.ProgressTo(0.85, 1500, Easing.CubicOut);
        StatusLabel.Text = "Cargando…";
    }

    private async void OnNavigated(object? sender, WebNavigatedEventArgs e)
    {
        Progress.IsVisible = false;

        if (e.Result != WebNavigationResult.Success)
        {
            StatusLabel.Text = "No se pudo cargar la página. Comprueba tu conexión.";
            return;
        }

        // Spotify nos devuelve a open.spotify.com en cuanto la sesión está iniciada.
        if (Uri.TryCreate(e.Url, UriKind.Absolute, out var uri) &&
            uri.Host.Equals("open.spotify.com", StringComparison.OrdinalIgnoreCase))
        {
            await CloseAsync(loggedIn: true);
            return;
        }

        StatusLabel.Text = "Introduce tu cuenta de Spotify";
    }

    private async Task CloseAsync(bool loggedIn)
    {
        if (_finished) return;
        _finished = true;

        Web.Navigating -= OnNavigating;
        Web.Navigated -= OnNavigated;

        await Shell.Current.GoToAsync("..");

        if (loggedIn)
        {
            _player.OnSpotifyLoggedIn();
        }
    }
}
