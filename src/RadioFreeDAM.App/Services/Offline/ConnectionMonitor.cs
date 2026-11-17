namespace RadioFreeDAM.App.Services.Offline;

/// <summary>
/// Vigila la conexión con la API. Mientras no responde, prueba cada 15 s (y busca el servidor en
/// la red local de vez en cuando). En cuanto vuelve, marca "en línea" y envía los cambios pendientes.
/// </summary>
public class ConnectionMonitor(ServerStatus status, ServerLocator locator, SyncService sync)
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(15);
    private CancellationTokenSource? _probeCts;
    private bool _started;

    public void Start()
    {
        if (_started) return;
        _started = true;

        status.Changed += (_, online) =>
        {
            if (online)
            {
                StopProbing();
                _ = sync.SyncAsync();
            }
            else
            {
                StartProbing();
            }
        };

        Connectivity.Current.ConnectivityChanged += (_, e) =>
        {
            if (e.NetworkAccess != NetworkAccess.None && status.IsOffline) _ = CheckNowAsync();
        };
    }

    /// <summary>Comprobación inmediata (al abrir la app o al pulsar "Reintentar").</summary>
    public async Task<bool> CheckNowAsync(bool searchNetwork = true)
    {
        try
        {
            var url = searchNetwork ? await locator.FindAsync() : null;
            if (url is not null)
            {
                status.MarkOnline();
                return true;
            }
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("ConnectionMonitor.Check", ex);
        }
        status.MarkOffline();
        return false;
    }

    /// <summary>Envía los cambios pendientes si los hay (p. ej. al iniciar sesión).</summary>
    public Task SyncPendingAsync() => sync.SyncAsync();

    private void StartProbing()
    {
        if (_probeCts is not null) return;
        var cts = _probeCts = new CancellationTokenSource();
        _ = ProbeLoopAsync(cts.Token);
    }

    private void StopProbing()
    {
        _probeCts?.Cancel();
        _probeCts = null;
    }

    private async Task ProbeLoopAsync(CancellationToken ct)
    {
        var attempt = 0;
        try
        {
            while (!ct.IsCancellationRequested && status.IsOffline)
            {
                await Task.Delay(ProbeInterval, ct);
                attempt++;
                // Cada 4 intentos (~1 min) se busca también el servidor en la red local, por si ha cambiado de IP.
                var url = attempt % 4 == 0
                    ? await locator.FindAsync(ct)
                    : await PingCurrentAsync(ct);
                if (url is not null) status.MarkOnline();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Helpers.CrashLog.Write("ConnectionMonitor.Probe", ex); }
    }

    private async Task<string?> PingCurrentAsync(CancellationToken ct)
    {
        var url = locator.CurrentUrl;
        return await locator.PingAsync(url, ct) ? url : null;
    }
}
