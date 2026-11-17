using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>
/// ¿Responde nuestra API? Lo marca ApiClient con cada petición y lo vigila ConnectionMonitor.
/// Las pantallas lo usan para el aviso "Sin conexión con el servidor".
/// </summary>
public partial class ServerStatus : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOffline), nameof(OfflineText))]
    private bool isOnline = true;

    public bool IsOffline => !IsOnline;

    public DateTime? OfflineSince { get; private set; }

    public string OfflineText =>
        "Sin conexión con el servidor · la radio sigue funcionando con las emisoras guardadas. " +
        "Los cambios se enviarán solos al volver.";

    public event EventHandler<bool>? Changed;

    public void MarkOffline()
    {
        if (!IsOnline) return;
        OfflineSince = DateTime.UtcNow;
        SetOnMainThread(false);
    }

    public void MarkOnline()
    {
        if (IsOnline) return;
        OfflineSince = null;
        SetOnMainThread(true);
    }

    private void SetOnMainThread(bool online)
    {
        void Apply()
        {
            IsOnline = online;
            Changed?.Invoke(this, online);
        }

        if (MainThread.IsMainThread) Apply();
        else MainThread.BeginInvokeOnMainThread(Apply);
    }
}
