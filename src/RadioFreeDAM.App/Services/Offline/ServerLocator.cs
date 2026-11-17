using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>
/// Busca el servidor (nuestra API) automáticamente, para que la app funcione en cualquier
/// dispositivo sin escribir la IP a mano:
/// 1) la dirección guardada en Ajustes;
/// 2) la habitual de cada plataforma (localhost en el PC, 10.0.2.2 en el emulador de Android...);
/// 3) en un móvil real, pregunta a la red local por broadcast UDP (puerto 5081) y la API contesta.
/// Seguridad: solo se aceptan respuestas de direcciones privadas de la red local.
/// </summary>
public class ServerLocator(SettingsService settings, ApiClient api)
{
    public const int DiscoveryPort = 5081;
    private const string Request = "RADIOFREEDAM_DISCOVER_V1";
    private static readonly TimeSpan ListenTime = TimeSpan.FromMilliseconds(1500);

    public string CurrentUrl => settings.ApiBaseUrl;

    public Task<bool> PingAsync(string url, CancellationToken ct = default) => api.PingAsync(url, ct);

    /// <summary>Devuelve la URL del servidor que responde (y la guarda en Ajustes), o null.</summary>
    public async Task<string?> FindAsync(CancellationToken ct = default)
    {
        var current = settings.ApiBaseUrl;
        if (await api.PingAsync(current, ct)) return current;

        var candidates = DefaultCandidates().Where(c => c != current).ToList();
        candidates.AddRange(await DiscoverAsync(ct));

        foreach (var url in candidates.Distinct())
        {
            if (ct.IsCancellationRequested) break;
            if (!SettingsService.IsValid(url) || !await api.PingAsync(url, ct)) continue;

            // Solo cambiamos solos la dirección si la guardada era local (no tocamos un servidor en internet).
            if (IsLocalUrl(current) || current == SettingsService.DefaultApiUrl)
                settings.ApiBaseUrl = url;
            return url;
        }
        return null;
    }

    /// <summary>Direcciones habituales según dónde se ejecuta la app.</summary>
    public static IEnumerable<string> DefaultCandidates()
    {
        var isEmulator = DeviceInfo.DeviceType == DeviceType.Virtual;
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            if (isEmulator)
            {
                yield return "http://10.0.2.2:5080";   // emulador de Android Studio / Visual Studio
                yield return "http://10.0.3.2:5080";   // Genymotion
            }
        }
        else
        {
            // Windows, Mac y el simulador de iOS comparten red con el PC.
            yield return "http://localhost:5080";
            yield return "http://127.0.0.1:5080";
        }
    }

    /// <summary>Pregunta por broadcast a la red local quién es el servidor de RadioFreeDAM.</summary>
    public static async Task<List<string>> DiscoverAsync(CancellationToken ct = default)
    {
        var found = new List<string>();
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));

            var message = Encoding.ASCII.GetBytes(Request);
            foreach (var target in BroadcastAddresses())
            {
                try { await udp.SendAsync(message, new IPEndPoint(target, DiscoveryPort), ct); }
                catch (SocketException) { /* esa red no admite broadcast */ }
            }

            using var listen = CancellationTokenSource.CreateLinkedTokenSource(ct);
            listen.CancelAfter(ListenTime);
            while (!listen.IsCancellationRequested)
            {
                UdpReceiveResult reply;
                try { reply = await udp.ReceiveAsync(listen.Token); }
                catch (OperationCanceledException) { break; }

                if (reply.Buffer.Length > 512 || !SettingsService.IsLocalHost(reply.RemoteEndPoint.Address.ToString())) continue;
                if (TryParsePort(reply.Buffer) is not int port) continue;

                var url = $"http://{reply.RemoteEndPoint.Address}:{port}";
                if (!found.Contains(url)) found.Add(url);
            }
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException or NotSupportedException)
        {
            // iOS sin permiso de red local, redes que bloquean broadcast...: se sigue con Ajustes.
            Helpers.CrashLog.Write("ServerLocator.Discover", ex);
        }
        return found;
    }

    public static int? TryParsePort(byte[] data)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (root.GetProperty("service").GetString() != "RadioFreeDAM.Api") return null;
            var port = root.GetProperty("port").GetInt32();
            return port is > 0 and < 65536 ? port : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>255.255.255.255 y el broadcast de cada red Wi-Fi/Ethernet del dispositivo (p. ej. 192.168.1.255).</summary>
    private static IEnumerable<IPAddress> BroadcastAddresses()
    {
        var list = new List<IPAddress> { IPAddress.Broadcast };
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var info in nic.GetIPProperties().UnicastAddresses)
                {
                    if (info.Address.AddressFamily != AddressFamily.InterNetwork || info.IPv4Mask is null) continue;
                    var ip = info.Address.GetAddressBytes();
                    var mask = info.IPv4Mask.GetAddressBytes();
                    var broadcast = new byte[4];
                    for (var i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);
                    list.Add(new IPAddress(broadcast));
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or NotImplementedException)
        {
            Helpers.CrashLog.Write("ServerLocator.Interfaces", ex);
        }
        return list.Distinct();
    }

    private static bool IsLocalUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && SettingsService.IsLocalHost(u.Host);
}
