using RadioFreeDAM.App.Helpers;

namespace RadioFreeDAM.App.WinUI;

public partial class App : MauiWinUIApplication
{
    public App()
    {
        InitializeComponent();

        // Errores de la interfaz de Windows (WinUI): se guardan en crash.log antes de cerrar.
        UnhandledException += (_, e) => CrashLog.Write("WinUI.UnhandledException: " + e.Message, e.Exception);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
