using System.Net;
using System.Net.Sockets;

namespace RadioFreeDAM.Api.Services;

/// <summary>
/// Conexiones HTTP salientes a direcciones que vienen del usuario o de datos públicos (streams de radio,
/// links cortos de Spotify). Protección contra SSRF: la IP se comprueba EN EL MOMENTO DE CONECTAR,
/// así que tampoco sirven los trucos de redirigir a 127.0.0.1 o de un DNS que cambia de IP (DNS rebinding).
/// </summary>
public static class SafeHttp
{
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        AutomaticDecompression = DecompressionMethods.None,
        ConnectCallback = ConnectToPublicAddressAsync
    };

    private static async ValueTask<Stream> ConnectToPublicAddressAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal)
            ? new[] { literal }
            : await Dns.GetHostAddressesAsync(host, ct);

        var allowed = addresses.Where(a => !GeoClient.IsPrivate(a)).ToArray();
        if (allowed.Length == 0)
            throw new HttpRequestException($"Destino no permitido: {host}");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
