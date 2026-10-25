using System.Net;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Radio Browser simulado: devuelve emisoras fijas sin salir a internet.</summary>
public class FakeRadioBrowser(List<RadioBrowserStation> stations, bool fail = false) : IRadioBrowserClient
{
    public Task<List<RadioBrowserStation>> SearchAsync(string? name, string? tag, string? countryCode, int limit, CancellationToken ct = default) =>
        fail ? throw new RadioBrowserException("caído") : Task.FromResult(stations.ToList());

    public Task<List<RadioBrowserStation>> SearchAsync(IDictionary<string, string> parameters, CancellationToken ct = default)
    {
        if (fail) throw new RadioBrowserException("caído");
        // Las búsquedas por región/ciudad no devuelven nada: así solo cuenta la distancia.
        return Task.FromResult(parameters.ContainsKey("state") ? new List<RadioBrowserStation>() : stations.ToList());
    }
}

/// <summary>Geolocalización simulada (Madrid).</summary>
public class FakeGeo : IGeoClient
{
    public static readonly GeoPlace Madrid = new("Madrid", "Comunidad de Madrid", "España", "ES", 40.4168, -3.7038, "gps");

    public Task<GeoPlace?> ReverseAsync(double lat, double lon, CancellationToken ct = default) =>
        Task.FromResult<GeoPlace?>(Madrid with { Lat = lat, Lon = lon });

    public Task<GeoPlace?> FromIpAsync(IPAddress? clientIp, CancellationToken ct = default) =>
        Task.FromResult<GeoPlace?>(Madrid with { Source = "ip" });
}

public static class StationFactory
{
    public static RadioBrowserStation Create(string id, string name, int clicks = 10, double? lat = null, double? lon = null,
        string url = "https://stream.example.com/live.mp3") => new()
    {
        StationUuid = id,
        Name = name,
        Url = url,
        UrlResolved = url,
        ClickCount = clicks,
        GeoLat = lat,
        GeoLong = lon,
        CountryCode = "ES"
    };
}
