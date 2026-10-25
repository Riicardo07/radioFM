using Android.App;
using Android.Runtime;

namespace RadioFreeDAM.App;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp()
    {
        AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
            Helpers.CrashLog.Write("AndroidEnvironment.UnhandledException", e.Exception);
        return MauiProgram.CreateMauiApp();
    }
}
