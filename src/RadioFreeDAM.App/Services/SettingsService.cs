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

    /// <summary>
    /// Dirección válida: https siempre; http solo dentro de la red local (PC, emulador o Wi-Fi de casa).
    /// Así la contraseña y el token nunca viajan sin cifrar por internet.
    /// </summary>
    public static bool IsValid(string url)
    {
        if (!Uri.TryCreate(Normalize(url), UriKind.Absolute, out var u) || !string.IsNullOrEmpty(u.UserInfo)) return false;
        if (u.Scheme == Uri.UriSchemeHttps) return true;
        return u.Scheme == Uri.UriSchemeHttp && IsLocalHost(u.Host);
    }

    public static bool IsLocalHost(string host)
    {
        host = host.ToLowerInvariant();
        if (host == "localhost" || host.EndsWith(".local", StringComparison.Ordinal)) return true;
        if (!System.Net.IPAddress.TryParse(host.Trim('[', ']'), out var ip)) return false;
        if (System.Net.IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6SiteLocal;

        var b = ip.GetAddressBytes();
        return b[0] == 10
               || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
               || (b[0] == 192 && b[1] == 168);
    }
}
