using RadioFreeDAM.App.Helpers;

namespace RadioFreeDAM.App.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        InitializeComponent();

        UnhandledException += (_, e) =>
        {
            CrashLog.Write("WinUI.UnhandledException: " + e.Message, e.Exception);

            // Fallo conocido de .NET MAUI en Windows: si se cierra una pantalla con WebView mientras
            // termina de cargar una página, el aviso "Navigated" llega cuando el WebView ya no existe
            // y lanza "PlatformView cannot be null here". Es inofensivo: lo ignoramos en vez de cerrar la app.
            if (IsOrphanWebViewNavigation(e.Exception))
                e.Handled = true;
        };
    }

    private static bool IsOrphanWebViewNavigation(Exception? ex) =>
        ex is InvalidOperationException &&
        ex.Message.Contains("PlatformView cannot be null", StringComparison.OrdinalIgnoreCase) &&
        (ex.StackTrace?.Contains("WebViewHandler", StringComparison.Ordinal) ?? false);

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
