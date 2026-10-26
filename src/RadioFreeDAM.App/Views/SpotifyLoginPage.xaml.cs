using RadioFreeDAM.App.Helpers;
using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

/// <summary>
/// Pantalla de login de Spotify.
/// - Si el usuario inicia sesión, Spotify redirige a open.spotify.com: volvemos al reproductor y lo recargamos.
/// - Si ya había una sesión, Spotify redirige al instante: en vez de cerrar la pantalla mientras aún se
///   está abriendo (eso cerraba la app en Windows), mostramos "Ya tienes la sesión iniciada" con la opción
///   de cambiar de cuenta.
/// </summary>
public partial class SpotifyLoginPage : ContentPage
{
    private const string AfterLoginUrl = "https://open.spotify.com/";
    private const string LoginUrl = "https://accounts.spotify.com/login?continue=";
    private const string LogoutUrl = "https://accounts.spotify.com/logout";

    private readonly PlayerViewModel _player;

    /// <summary>true cuando el usuario ha visto el formulario de login (no ha sido una redirección instantánea).</summary>
    private bool _sawLoginForm;
    private bool _switchingAccount;
    private bool _leaving;

    public SpotifyLoginPage(PlayerViewModel player)
    {
        InitializeComponent();
        _player = player;

        WebNavigationGuard.Attach(Web); // solo dominios de Spotify y de sus inicios de sesión
        Web.Navigating += OnNavigating;
        Web.Navigated += OnNavigated;
        ContinueButton.Clicked += async (_, _) => await LeaveAsync(loggedIn: true);
        SwitchButton.Clicked += (_, _) => SwitchAccount();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (Web.Source is null) Load(LoginUrl + Uri.EscapeDataString(AfterLoginUrl));
    }

    private void Load(string url) => Web.Source = new UrlWebViewSource { Url = url };

    private void SwitchAccount()
    {
        _switchingAccount = true;
        _sawLoginForm = false;
        AlreadyPanel.IsVisible = false;
        StatusLabel.Text = "Cerrando la sesión anterior…";
        Load(LogoutUrl);
    }

    private void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (e.Cancel) return; // bloqueada por WebNavigationGuard
        Progress.IsVisible = true;
        StatusLabel.Text = "Cargando…";
    }

    private async void OnNavigated(object? sender, WebNavigatedEventArgs e)
    {
        try
        {
            Progress.IsVisible = false;
            if (_leaving) return;

            if (e.Result != WebNavigationResult.Success)
            {
                StatusLabel.Text = "No se pudo cargar la página. Comprueba tu conexión.";
                return;
            }

            if (!Uri.TryCreate(e.Url, UriKind.Absolute, out var uri)) return;
            var host = uri.Host.ToLowerInvariant();

            // Tras cerrar la sesión anterior, mostramos el formulario de login otra vez.
            if (_switchingAccount && host == "accounts.spotify.com" && !uri.AbsolutePath.Contains("login"))
            {
                _switchingAccount = false;
                Load(LoginUrl + Uri.EscapeDataString(AfterLoginUrl));
                return;
            }

            if (host == "accounts.spotify.com")
            {
                _sawLoginForm = true;
                StatusLabel.Text = "Introduce tu cuenta de Spotify";
                return;
            }

            if (host == "open.spotify.com")
            {
                if (_sawLoginForm)
                {
                    // Acaba de iniciar sesión: volvemos al reproductor.
                    StatusLabel.Text = "¡Sesión iniciada!";
                    await LeaveAsync(loggedIn: true);
                }
                else
                {
                    // Ya estaba iniciada de antes.
                    StatusLabel.Text = "Sesión ya iniciada";
                    AlreadyPanel.IsVisible = true;
                    _player.OnSpotifyLoggedIn(reload: false);
                }
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write("SpotifyLoginPage.OnNavigated", ex);
        }
    }

    private async Task LeaveAsync(bool loggedIn)
    {
        if (_leaving) return;
        _leaving = true;

        try
        {
            // Pequeña pausa para no salir mientras la navegación aún está en curso.
            await Task.Delay(250);
            if (Shell.Current?.Navigation.NavigationStack.LastOrDefault() == this)
                await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            CrashLog.Write("SpotifyLoginPage.LeaveAsync", ex);
        }

        if (loggedIn) _player.OnSpotifyLoggedIn(reload: true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _leaving = true;
        WebNavigationGuard.Detach(Web);
        Web.Navigating -= OnNavigating;
        Web.Navigated -= OnNavigated;
    }
}
