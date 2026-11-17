using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RadioFreeDAM.Api.Services;

public class DiscoveryOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>Puerto UDP en el que la API escucha las preguntas de la app.</summary>
    public int Port { get; set; } = DiscoveryProtocol.DefaultPort;

    /// <summary>Puerto HTTP de la API que se anuncia (el de launchSettings: 5080).</summary>
    public int HttpPort { get; set; } = 5080;
}

/// <summary>
/// Mensajes del descubrimiento automático. La app manda <see cref="Request"/> por broadcast a la red
/// local y la API contesta con un JSON corto. La app tiene una copia de estas mismas constantes.
/// </summary>
public static class DiscoveryProtocol
{
    public const int DefaultPort = 5081;
    public const string Request = "RADIOFREEDAM_DISCOVER_V1";
    public const int MaxRequestBytes = 64;

    public static bool IsValidRequest(ReadOnlySpan<byte> data) =>
        data.Length <= MaxRequestBytes && Encoding.ASCII.GetString(data).Trim() == Request;

    public static byte[] BuildResponse(int httpPort) =>
        JsonSerializer.SerializeToUtf8Bytes(new { service = "RadioFreeDAM.Api", version = 1, scheme = "http", port = httpPort });
}

/// <summary>
/// Descubrimiento en la red local: así un móvil real encuentra el PC con la API sin escribir la IP.
/// Seguridad:
/// - Solo contesta a direcciones privadas (misma casa/clase), nunca a internet.
/// - Ignora mensajes que no sean exactamente la pregunta esperada (máx. 64 bytes).
/// - Límite de 5 respuestas cada 10 s por IP (no sirve para amplificar ataques).
/// - Solo anuncia el puerto HTTP: ningún otro dato del servidor.
/// </summary>
public sealed class LanDiscoveryService(
    IOptions<DiscoveryOptions> options,
    ILogger<LanDiscoveryService> logger) : BackgroundService
{
    private const int MaxPerWindow = 5;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<IPAddress, (DateTime Start, int Count)> _recent = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opt = options.Value;
        if (!opt.Enabled) return;

        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, opt.Port));
        }
        catch (SocketException ex)
        {
            logger.LogWarning("Descubrimiento automático desactivado: el puerto UDP {Port} no está libre ({Message})", opt.Port, ex.Message);
            return;
        }

        logger.LogInformation("Descubrimiento automático escuchando en UDP {Port}", opt.Port);
        var response = DiscoveryProtocol.BuildResponse(opt.HttpPort);

        using (udp)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var received = await udp.ReceiveAsync(stoppingToken);
                    if (!ShouldAnswer(received.RemoteEndPoint.Address, received.Buffer)) continue;
                    await udp.SendAsync(response, received.RemoteEndPoint, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    logger.LogDebug("Descubrimiento: {Message}", ex.Message);
                }
            }
        }
    }

    public bool ShouldAnswer(IPAddress from, ReadOnlySpan<byte> data)
    {
        if (!DiscoveryProtocol.IsValidRequest(data)) return false;
        if (from.IsIPv4MappedToIPv6) from = from.MapToIPv4();
        if (!GeoClient.IsPrivate(from)) return false;

        var now = DateTime.UtcNow;
        var entry = _recent.AddOrUpdate(from,
            _ => (now, 1),
            (_, old) => now - old.Start > Window ? (now, 1) : (old.Start, old.Count + 1));

        if (_recent.Count > 1000) // limpieza ocasional
            foreach (var kv in _recent.Where(kv => now - kv.Value.Start > Window).ToList())
                _recent.TryRemove(kv.Key, out _);

        return entry.Count <= MaxPerWindow;
    }
}
