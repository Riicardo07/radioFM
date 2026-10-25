namespace RadioFreeDAM.App.Services;

/// <summary>
/// Dirección de nuestra API. Se puede cambiar desde la pantalla Ajustes
/// (por ejemplo http://192.168.1.40:5080 para probar con un móvil real en la misma red).
/// </summary>
public class SettingsService
{
    private const string ApiUrlKey = "api_base_url";

    public static string DefaultApiUrl =>
        DeviceInfo.Platform == DevicePlatform.Android && DeviceInfo.DeviceType == DeviceType.Virtual
            ? "http://10.0.2.2:5080"      // el emulador de Android ve el PC en 10.0.2.2
            : DeviceInfo.Platform == DevicePlatform.WinUI
                ? "http://localhost:5080"
                : "http://192.168.1.100:5080"; // móvil real: cámbialo en Ajustes por la IP de tu PC

    public string ApiBaseUrl
    {
        get => Preferences.Default.Get(ApiUrlKey, DefaultApiUrl);
        set => Preferences.Default.Set(ApiUrlKey, Normalize(value));
    }

    public static string Normalize(string url)
    {
        url = (url ?? string.Empty).Trim().TrimEnd('/');
        if (url.Length > 0 && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                           && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            url = "http://" + url;
        return url;
    }

    public static bool IsValid(string url) =>
        Uri.TryCreate(Normalize(url), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https");
}
