using System.Text;

namespace RadioFreeDAM.App.Helpers;

/// <summary>
/// Guarda en un archivo cualquier error no controlado (y el motivo de un cierre inesperado).
/// Se escribe en "crash.log" junto al ejecutable y en la carpeta de datos de la app.
/// </summary>
public static class CrashLog
{
    private static readonly object Gate = new();

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write("AppDomain.UnhandledException", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        };
    }

    public static void Write(string source, Exception? ex)
    {
        try
        {
            var sb = new StringBuilder()
                .AppendLine($"===== {DateTime.Now:yyyy-MM-dd HH:mm:ss} · {source}")
                .AppendLine(ex?.ToString() ?? "(sin excepción)");

            var inner = ex?.InnerException;
            while (inner is not null)
            {
                sb.AppendLine("--- Inner: " + inner);
                inner = inner.InnerException;
            }
            sb.AppendLine();

            lock (Gate)
            {
                foreach (var dir in new[] { AppContext.BaseDirectory, FileSystem.Current.AppDataDirectory })
                {
                    try { File.AppendAllText(Path.Combine(dir, "crash.log"), sb.ToString()); }
                    catch { /* carpeta no escribible: probamos la siguiente */ }
                }
            }

            System.Diagnostics.Debug.WriteLine(sb.ToString());
        }
        catch
        {
            // Nunca dejar que el registro de errores provoque otro error.
        }
    }
}
