using CommunityToolkit.Mvvm.Messaging;
using RadioFreeDAM.App.Helpers;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Views;

public partial class PlayerPage : ContentPage
{
    public PlayerPage(PlayerViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;

        // El reproductor de Spotify/YouTube solo puede navegar por sus propios dominios.
        WebNavigationGuard.Attach(Embed);

        // Al cerrar sesión se borran las cookies del navegador interno: el siguiente usuario
        // de este dispositivo no hereda la cuenta de Spotify/YouTube del anterior.
        WeakReferenceMessenger.Default.Register<PlayerPage, LoggedOutMessage>(this, (page, _) => page.ClearWebData());
    }

    private void ClearWebData()
    {
        try
        {
#if WINDOWS
            if (Embed.Handler?.PlatformView is global::Microsoft.UI.Xaml.Controls.WebView2 web2)
                web2.CoreWebView2?.CookieManager.DeleteAllCookies();
#elif ANDROID
            global::Android.Webkit.CookieManager.Instance?.RemoveAllCookies(null);
            global::Android.Webkit.CookieManager.Instance?.Flush();
            global::Android.Webkit.WebStorage.Instance?.DeleteAllData();
#endif
        }
        catch (Exception ex)
        {
            CrashLog.Write("PlayerPage.ClearWebData", ex);
        }
    }
}
