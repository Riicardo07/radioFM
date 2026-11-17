using Microsoft.Extensions.Logging;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Audio;
using RadioFreeDAM.App.Services.Offline;
using RadioFreeDAM.App.ViewModels;
using RadioFreeDAM.App.Views;

namespace RadioFreeDAM.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        Helpers.CrashLog.Install();

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // ---------- Services (una sola instancia para toda la app) ----------
        builder.Services.AddSingleton<SettingsService>();
        builder.Services.AddSingleton<SessionService>();

        // ---------- Funcionamiento sin conexión ----------
        builder.Services.AddSingleton<LocalStore>();          // copia local cifrada
        builder.Services.AddSingleton<ServerStatus>();        // ¿responde la API?
        builder.Services.AddSingleton<ServerLocator>();       // busca el servidor en la red local
        builder.Services.AddSingleton<OfflineQueue>();        // cambios pendientes de enviar
        builder.Services.AddSingleton<SyncService>();
        builder.Services.AddSingleton<ConnectionMonitor>();
        builder.Services.AddSingleton<RadioBrowserDirect>();  // plan B: Radio Browser sin pasar por la API
        builder.Services.AddSingleton<BundledCatalog>();      // plan C: emisoras de reserva incluidas

        builder.Services.AddSingleton<ApiClient>();
        builder.Services.AddSingleton<AuthService>();
        builder.Services.AddSingleton<StationService>();
        builder.Services.AddSingleton<FavoritesService>();
        builder.Services.AddSingleton<SpotifyService>();
        builder.Services.AddSingleton<SpotifyStationsService>();
        builder.Services.AddSingleton<HistoryService>();
        builder.Services.AddSingleton<YouTubeStationsService>();
        builder.Services.AddSingleton<LocationService>();
        builder.Services.AddSingleton<SignOutService>();

        // Reproductores de Spotify/YouTube (WebView) más fluidos.
        ConfigureWebViewPerformance();

        // Reproductor de audio según la plataforma.
#if ANDROID
        builder.Services.AddSingleton<IAudioPlayer, RadioFreeDAM.App.Platforms.Droid.AndroidAudioPlayer>();
#elif WINDOWS
        builder.Services.AddSingleton<IAudioPlayer, RadioFreeDAM.App.Platforms.WinUI.WindowsAudioPlayer>();
#elif IOS || MACCATALYST
        builder.Services.AddSingleton<IAudioPlayer, RadioFreeDAM.App.Platforms.Apple.AppleAudioPlayer>();
#else
        builder.Services.AddSingleton<IAudioPlayer, NullAudioPlayer>();
#endif

        // ---------- ViewModels ----------
        builder.Services.AddSingleton<PlayerViewModel>();    // estado de reproducción compartido
        builder.Services.AddSingleton<HomeViewModel>();
        builder.Services.AddSingleton<FavoritesViewModel>();
        builder.Services.AddSingleton<ProfileViewModel>();
        builder.Services.AddSingleton<PlaylistsViewModel>();
        builder.Services.AddTransient<HistoryViewModel>();
        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<RegisterViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<SecurityViewModel>();

        // ---------- Views ----------
        builder.Services.AddSingleton<AppShell>();
        builder.Services.AddSingleton<HomePage>();
        builder.Services.AddSingleton<PlayerPage>();
        builder.Services.AddSingleton<FavoritesPage>();
        builder.Services.AddSingleton<ProfilePage>();
        builder.Services.AddSingleton<PlaylistsPage>();
        builder.Services.AddTransient<HistoryPage>();
        builder.Services.AddTransient<SpotifyLoginPage>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<RegisterPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<SecurityPage>();

        return builder.Build();
    }

    /// <summary>
    /// Ajustes del navegador interno para que el vídeo y la música no vayan a tirones:
    /// aceleración por GPU, reproducción sin esperar a un toque extra y caché normal del navegador.
    /// </summary>
    private static void ConfigureWebViewPerformance()
    {
#if ANDROID
        global::Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("RadioFreeDAMPerformance", (handler, view) =>
        {
            var web = handler.PlatformView;
            web.SetLayerType(global::Android.Views.LayerType.Hardware, null);
            web.Settings.MediaPlaybackRequiresUserGesture = false;
            web.Settings.DomStorageEnabled = true;
            web.Settings.CacheMode = global::Android.Webkit.CacheModes.Default;
            web.Settings.SetSupportMultipleWindows(false);       // nada de ventanas emergentes
            web.Settings.AllowFileAccess = false;                // seguridad: sin acceso a archivos del móvil
            web.Settings.AllowContentAccess = false;
            web.Settings.SetGeolocationEnabled(false);
        });
#elif WINDOWS
        global::Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("RadioFreeDAMPerformance", async (handler, view) =>
        {
            try
            {
                var web = handler.PlatformView;
                await web.EnsureCoreWebView2Async();
                var settings = web.CoreWebView2.Settings;
                settings.IsStatusBarEnabled = false;
                settings.AreDevToolsEnabled = false;          // seguridad: sin herramientas de desarrollo
                settings.IsGeneralAutofillEnabled = false;
                settings.IsPasswordAutosaveEnabled = false;
                // Ventanas emergentes: las de Spotify/YouTube (p. ej. iniciar sesión) se abren en el mismo
                // reproductor; cualquier otra web, en el navegador del sistema.
                web.CoreWebView2.NewWindowRequested += (sender, e) =>
                {
                    e.Handled = true;
                    if (Helpers.WebNavigationGuard.IsAllowedInApp(e.Uri)) web.CoreWebView2.Navigate(e.Uri);
                    else if (Helpers.WebNavigationGuard.IsWebUrl(e.Uri, out var external))
                        _ = Launcher.Default.OpenAsync(external);
                };
            }
            catch (Exception ex)
            {
                Helpers.CrashLog.Write("WebView2.Settings", ex);
            }
        });
#endif
    }
}
