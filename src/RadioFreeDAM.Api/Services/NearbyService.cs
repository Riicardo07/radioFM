using System.Net;
using Microsoft.Extensions.Caching.Memory;
using RadioFreeDAM.Api.Dtos;

namespace RadioFreeDAM.Api.Services;

public interface INearbyService
{
    Task<ServiceResult<NearbyResultDto>> GetAsync(double? lat, double? lon, IPAddress? clientIp, CancellationToken ct = default);
}

/// <summary>
/// "Lo más escuchado en tu ciudad ahora".
/// 1. Averigua la ciudad: con las coordenadas del GPS (si el usuario las comparte) o por la IP.
/// 2. Pide a Radio Browser las emisoras del país y calcula la distancia de cada una al usuario.
/// 3. Se queda con las cercanas (y las de su región) y las ordena por escuchas de las últimas
///    24 horas (clickcount) y tendencia (clicktrend), que es lo que "más suena ahora".
/// 4. Si en la zona hay pocas, completa con lo más escuchado del país.
/// </summary>
public class NearbyService(
    IGeoClient geo,
    IRadioBrowserClient radioBrowser,
    IMemoryCache cache,
    ILogger<NearbyService> logger) : INearbyService
{
    private const double RadiusKm = 80;
    private const int ResultSize = 20;
    private const int MinLocal = 6;

    public async Task<ServiceResult<NearbyResultDto>> GetAsync(double? lat, double? lon, IPAddress? clientIp, CancellationToken ct = default)
    {
        if (lat is < -90 or > 90 || lon is < -180 or > 180)
            return Fail(ServiceError.Validation, "Coordenadas no válidas.");

        // Privacidad: con 2 decimales (~1 km) basta para saber la ciudad; nunca usamos ni enviamos
        // a terceros la posición exacta del usuario.
        if (lat is not null) lat = Math.Round(lat.Value, 2);
        if (lon is not null) lon = Math.Round(lon.Value, 2);

        var cacheKey = lat is not null && lon is not null
            ? FormattableString.Invariant($"nearby|{Math.Round(lat.Value, 2)}|{Math.Round(lon.Value, 2)}")
            : $"nearby|ip|{clientIp}";
        if (cache.TryGetValue(cacheKey, out NearbyResultDto? cached) && cached is not null)
            return ServiceResult<NearbyResultDto>.Ok(cached);

        // ---- 1. ¿Dónde está el usuario?
        GeoPlace? place = null;
        if (lat is not null && lon is not null)
        {
            place = await geo.ReverseAsync(lat.Value, lon.Value, ct);
            if (place is null || string.IsNullOrEmpty(place.CountryCode))
            {
                // Sin nombre de ciudad: usamos la IP para el país pero mantenemos las coordenadas del GPS.
                var byIp = await geo.FromIpAsync(clientIp, ct);
                if (byIp is not null) place = byIp with { Lat = lat, Lon = lon, Source = "gps" };
            }
        }
        place ??= await geo.FromIpAsync(clientIp, ct);

        if (place is null || string.IsNullOrEmpty(place.CountryCode))
            return Fail(ServiceError.External, "No se pudo averiguar tu ubicación ahora mismo.");

        try
        {
            // ---- 2. Emisoras del país (con coordenadas) y de la región
            var countryTask = CountryStationsAsync(place.CountryCode, ct);

            var regionTask = string.IsNullOrWhiteSpace(place.Region)
                ? Task.FromResult(new List<RadioBrowserStation>())
                : radioBrowser.SearchAsync(new Dictionary<string, string>
                {
                    ["countrycode"] = place.CountryCode,
                    ["state"] = place.Region!,
                    ["order"] = "clickcount",
                    ["reverse"] = "true",
                    ["limit"] = "100"
                }, ct);

            var cityTask = string.IsNullOrWhiteSpace(place.City)
                ? Task.FromResult(new List<RadioBrowserStation>())
                : radioBrowser.SearchAsync(new Dictionary<string, string>
                {
                    ["countrycode"] = place.CountryCode,
                    ["state"] = place.City!,
                    ["order"] = "clickcount",
                    ["reverse"] = "true",
                    ["limit"] = "100"
                }, ct);

            await Task.WhenAll(countryTask, regionTask, cityTask);
            var country = countryTask.Result;

            // ---- 3. Cercanas
            var local = new List<(RadioBrowserStation Station, double? Km)>();
            if (place.Lat is not null && place.Lon is not null)
            {
                foreach (var s in country)
                {
                    if (s.GeoLat is null || s.GeoLong is null || (s.GeoLat == 0 && s.GeoLong == 0)) continue;
                    var km = HaversineKm(place.Lat.Value, place.Lon.Value, s.GeoLat.Value, s.GeoLong.Value);
                    if (km <= RadiusKm) local.Add((s, km));
                }
            }
            local.AddRange(cityTask.Result.Select(s => (s, (double?)null)));
            local.AddRange(regionTask.Result.Select(s => (s, (double?)null)));

            var ranked = Clean(local)
                .OrderByDescending(x => x.Station.ClickCount)
                .ThenByDescending(x => x.Station.ClickTrend)
                .Take(ResultSize)
                .ToList();

            var isLocal = ranked.Count >= MinLocal;

            // ---- 4. Si hay pocas en la zona, completamos con lo más escuchado del país
            if (ranked.Count < ResultSize)
            {
                var used = ranked.Select(x => x.Station.StationUuid).ToHashSet();
                var extra = Clean(country.Select(s => (s, (double?)null)))
                    .Where(x => !used.Contains(x.Station.StationUuid))
                    .OrderByDescending(x => x.Station.ClickCount)
                    .Take(ResultSize - ranked.Count);
                ranked.AddRange(extra);
            }

            var where = isLocal ? place.City ?? place.Region ?? place.Country : place.Country;
            var result = new NearbyResultDto(
                Title: string.IsNullOrWhiteSpace(where) ? "Lo más escuchado cerca de ti" : $"Lo más escuchado en {where}",
                City: place.City,
                Region: place.Region,
                Country: place.Country,
                CountryCode: place.CountryCode,
                Source: place.Source,
                IsLocal: isLocal,
                Stations: ranked.Select(x => StationService.ToDto(x.Station, x.Km)).ToList());

            cache.SetLimited(cacheKey, result, TimeSpan.FromMinutes(10));
            return ServiceResult<NearbyResultDto>.Ok(result);
        }
        catch (RadioBrowserException ex)
        {
            logger.LogWarning("Radio Browser falló en 'cerca de ti': {Message}", ex.Message);
            return Fail(ServiceError.External, ex.Message);
        }
    }

    /// <summary>Emisoras del país con coordenadas (si el servidor no admite el filtro, sin él).</summary>
    private async Task<List<RadioBrowserStation>> CountryStationsAsync(string countryCode, CancellationToken ct)
    {
        var query = new Dictionary<string, string>
        {
            ["countrycode"] = countryCode,
            ["has_geo_info"] = "true",
            ["order"] = "clickcount",
            ["reverse"] = "true",
            ["limit"] = "800"
        };
        try
        {
            return await radioBrowser.SearchAsync(query, ct);
        }
        catch (RadioBrowserException)
        {
            query.Remove("has_geo_info");
            return await radioBrowser.SearchAsync(query, ct);
        }
    }

    /// <summary>Quita emisoras sin audio válido y duplicados (misma emisora o mismo nombre + stream).</summary>
    private static IEnumerable<(RadioBrowserStation Station, double? Km)> Clean(IEnumerable<(RadioBrowserStation Station, double? Km)> items) =>
        items
            .Where(x => !string.IsNullOrWhiteSpace(x.Station.Name) && StationService.IsHttpUrl(StationService.StreamOf(x.Station)))
            .GroupBy(x => x.Station.StationUuid)
            .Select(g => g.OrderBy(x => x.Km ?? double.MaxValue).First())
            .GroupBy(x => x.Station.Name.Trim().ToLowerInvariant())
            .Select(g => g.OrderByDescending(x => x.Station.ClickCount).First());

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        double ToRad(double d) => d * Math.PI / 180;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static ServiceResult<NearbyResultDto> Fail(ServiceError e, string m) => ServiceResult<NearbyResultDto>.Fail(e, m);
}
