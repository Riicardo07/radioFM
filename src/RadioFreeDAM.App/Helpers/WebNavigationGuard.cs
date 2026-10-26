namespace RadioFreeDAM.App.Helpers;

/// <summary>
/// Controla a dónde puede navegar el navegador interno (WebView).
/// Solo se cargan dentro de la app los dominios de Spotify y YouTube (y los de sus inicios de sesión);
/// cualquier otro enlace web se abre en el navegador del sistema y el resto de esquemas
/// (file:, intent:, javascript:, data:...) se bloquea. Así una página no puede llevar al usuario
/// a un sitio falso dentro de la app ni abrir archivos locales.
/// </summary>
public static class WebNavigationGuard
{
    private static readonly string[] AllowedDomains =
    [
        // Spotify
        "spotify.com", "scdn.co", "spotifycdn.com", "spotifycdn.net", "pscdn.co",
        // YouTube y el inicio de sesión de Google
        "youtube.com", "youtu.be", "youtube-nocookie.com", "ytimg.com", "ggpht.com",
        "google.com", "gstatic.com", "googleusercontent.com", "googlevideo.com",
        // Iniciar sesión en Spotify con Facebook o Apple
        "facebook.com", "fbcdn.net", "apple.com",
        // Comprobaciones anti-bots de los formularios de login
        "recaptcha.net", "hcaptcha.com"
    ];

    /// <summary>true si la URL es http/https (lo único que se permite abrir fuera de la app).</summary>
    public static bool IsWebUrl(string? url, out Uri uri)
    {
        if (Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp))
        {
            uri = parsed;
            return true;
        }
        uri = null!;
        return false;
    }

    /// <summary>true si la página puede cargarse dentro del WebView.</summary>
    public static bool IsAllowedInApp(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Equals("about:blank", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IsWebUrl(url, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;

        var host = uri.Host.ToLowerInvariant();
        return AllowedDomains.Any(d => host == d || host.EndsWith("." + d, StringComparison.Ordinal));
    }

    /// <summary>Engancha la protección a un WebView.</summary>
    public static void Attach(WebView web) => web.Navigating += OnNavigating;

    public static void Detach(WebView web) => web.Navigating -= OnNavigating;

    private static void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (IsAllowedInApp(e.Url)) return;

        e.Cancel = true;
        // Enlaces web normales (p. ej. "Política de privacidad"): al navegador del sistema.
        if (IsWebUrl(e.Url, out var external))
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try { await Launcher.Default.OpenAsync(external); }
                catch (Exception ex) { CrashLog.Write("WebNavigationGuard", ex); }
            });
        }
    }
}
