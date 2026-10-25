namespace RadioFreeDAM.App.Services;

/// <summary>Qué ha decidido el usuario sobre su ubicación.</summary>
public enum LocationMode
{
    /// <summary>Todavía no se le ha preguntado.</summary>
    Unknown,
    /// <summary>Permite usar la ubicación del dispositivo.</summary>
    Precise,
    /// <summary>Prefiere la ubicación aproximada (ciudad por la conexión a internet).</summary>
    Approximate,
    /// <summary>No quiere sugerencias por ubicación.</summary>
    Off
}

/// <summary>
/// Ubicación del usuario para "lo más escuchado cerca de ti".
/// Siempre se pregunta antes (y se recuerda la respuesta). Si el sistema no da permiso o no hay GPS,
/// se usa la ubicación aproximada que calcula la API a partir de la conexión.
/// </summary>
public class LocationService
{
    private const string ModeKey = "location_mode";

    public LocationMode Mode
    {
        get => Enum.TryParse<LocationMode>(Preferences.Default.Get(ModeKey, nameof(LocationMode.Unknown)), out var m) ? m : LocationMode.Unknown;
        set => Preferences.Default.Set(ModeKey, value.ToString());
    }

    /// <summary>Coordenadas del dispositivo o null si no hay permiso / no se pueden obtener.</summary>
    public async Task<Location?> TryGetLocationAsync(CancellationToken ct = default)
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted) return null;

            // Una ubicación reciente basta para saber la ciudad y es instantánea.
            var last = await Geolocation.Default.GetLastKnownLocationAsync();
            if (last is not null && DateTimeOffset.UtcNow - last.Timestamp < TimeSpan.FromHours(6))
                return last;

            var request = new GeolocationRequest(GeolocationAccuracy.Low, TimeSpan.FromSeconds(10));
            return await Geolocation.Default.GetLocationAsync(request, ct);
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException
                                       or PermissionException or TaskCanceledException or InvalidOperationException
                                       or UnauthorizedAccessException or NotImplementedException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("LocationService", ex);
            return null;
        }
    }
}
