using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RadioFreeDAM.Api.Services;

/// <summary>Lugar del usuario: ciudad, región y país, y de dónde se ha sacado ("gps" o "ip").</summary>
public record GeoPlace(
    string? City,
    string? Region,
    string? Country,
    string? CountryCode,
    double? Lat,
    double? Lon,
    string Source);

public interface IGeoClient
{
    /// <summary>Coordenadas del GPS → ciudad (OpenStreetMap Nominatim).</summary>
    Task<GeoPlace?> ReverseAsync(double lat, double lon, CancellationToken ct = default);

    /// <summary>Ubicación aproximada a partir de la IP (ip-api.com). Si la IP es local, usa la IP pública del servidor.</summary>
    Task<GeoPlace?> FromIpAsync(IPAddress? clientIp, CancellationToken ct = default);
}

/// <summary>
/// Geolocalización sin claves de pago:
/// - Nominatim (OpenStreetMap) para convertir coordenadas en ciudad.
/// - ip-api.com para la ubicación aproximada si el usuario no comparte el GPS.
/// </summary>
public class GeoClient(HttpClient http, ILogger<GeoClient> logger) : IGeoClient
{
    public async Task<GeoPlace?> ReverseAsync(double lat, double lon, CancellationToken ct = default)
    {
        var url = FormattableString.Invariant(
            $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat={lat}&lon={lon}&zoom=10&accept-language=es");
        try
        {
            var data = await http.GetFromJsonAsync<NominatimResponse>(url, ct);
            var a = data?.Address;
            if (a is null) return null;
            var city = a.City ?? a.Town ?? a.Village ?? a.Municipality ?? a.County;
            return new GeoPlace(city, a.State ?? a.Province, a.Country, a.CountryCode?.ToUpperInvariant(), lat, lon, "gps");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning("Nominatim no responde: {Message}", ex.Message);
            return null;
        }
    }

    public async Task<GeoPlace?> FromIpAsync(IPAddress? clientIp, CancellationToken ct = default)
    {
        // Si la app y la API están en la misma red, la IP del cliente es privada: preguntamos
        // por la IP pública de esta máquina (que es la del usuario cuando la API corre en su PC).
        var ipPart = clientIp is null || IsPrivate(clientIp) ? "" : clientIp.ToString();
        var url = $"http://ip-api.com/json/{ipPart}?fields=status,country,countryCode,regionName,city,lat,lon&lang=es";
        try
        {
            var data = await http.GetFromJsonAsync<IpApiResponse>(url, ct);
            if (data is null || data.Status != "success") return null;
            return new GeoPlace(data.City, data.RegionName, data.Country, data.CountryCode?.ToUpperInvariant(), data.Lat, data.Lon, "ip");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            logger.LogWarning("ip-api no responde: {Message}", ex.Message);
            return null;
        }
    }

    public static bool IsPrivate(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6Multicast
                   || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None);

        var b = ip.GetAddressBytes();
        return b[0] == 10
               || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
               || (b[0] == 192 && b[1] == 168)
               || (b[0] == 169 && b[1] == 254)
               || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
               || b[0] == 0 || b[0] == 127
               || b[0] >= 224;                         // multicast y reservadas
    }

    private class NominatimResponse
    {
        [JsonPropertyName("address")] public NominatimAddress? Address { get; set; }
    }

    private class NominatimAddress
    {
        [JsonPropertyName("city")] public string? City { get; set; }
        [JsonPropertyName("town")] public string? Town { get; set; }
        [JsonPropertyName("village")] public string? Village { get; set; }
        [JsonPropertyName("municipality")] public string? Municipality { get; set; }
        [JsonPropertyName("county")] public string? County { get; set; }
        [JsonPropertyName("province")] public string? Province { get; set; }
        [JsonPropertyName("state")] public string? State { get; set; }
        [JsonPropertyName("country")] public string? Country { get; set; }
        [JsonPropertyName("country_code")] public string? CountryCode { get; set; }
    }

    private class IpApiResponse
    {
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("country")] public string? Country { get; set; }
        [JsonPropertyName("countryCode")] public string? CountryCode { get; set; }
        [JsonPropertyName("regionName")] public string? RegionName { get; set; }
        [JsonPropertyName("city")] public string? City { get; set; }
        [JsonPropertyName("lat")] public double? Lat { get; set; }
        [JsonPropertyName("lon")] public double? Lon { get; set; }
    }
}
