using Microsoft.Extensions.Logging;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Audio;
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

        // Reproductor de audio según la plataforma.
#if ANDROID
        builder.Services.AddSingleton<IAudioPlayer, RadioFreeDAM.App.Platforms.Droid.AndroidAudioPlayer>();
#elif WINDOWS
        builder.Services.AddSingleton<IAudioPlayer, RadioFreeDAM.App.Platforms.WinUI.WindowsAudioPlayer>();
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
}
