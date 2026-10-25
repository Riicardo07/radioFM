using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RadioFreeDAM.Api.Services;
using static RadioFreeDAM.Api.Tests.StationFactory;

namespace RadioFreeDAM.Api.Tests;

/// <summary>La API adapta el catálogo de Radio Browser y calcula lo más escuchado cerca.</summary>
public class StationAndNearbyTests
{
    private static StationService Stations(FakeRadioBrowser rb) =>
        new(rb, new MemoryCache(new MemoryCacheOptions()), Options.Create(new RadioBrowserOptions()));

    private static NearbyService Nearby(FakeRadioBrowser rb) =>
        new(new FakeGeo(), rb, new MemoryCache(new MemoryCacheOptions()), NullLogger<NearbyService>.Instance);

    [Fact]
    public async Task El_catalogo_quita_duplicados_y_emisoras_sin_audio_valido()
    {
        var rb = new FakeRadioBrowser(new()
        {
            Create("a", "Radio A", 50, url: "https://a.example.com/live"),
            Create("a", "Radio A", 50, url: "https://a.example.com/live"),   // misma emisora repetida
            Create("b", "Radio B", 40, url: "ftp://b.example.com/live"),     // stream no válido
            Create("c", "Radio C", 90, url: "https://c.example.com/live")
        });

        var result = await Stations(rb).SearchAsync(null, null, null, 50);

        Assert.True(result.Success);
        Assert.Equal(new[] { "c", "a" }, result.Value!.Select(s => s.Id)); // ordenadas por escuchas
    }

    [Fact]
    public async Task Un_genero_desconocido_es_un_error_de_validacion()
    {
        var result = await Stations(new FakeRadioBrowser(new())).SearchAsync(null, "polka-metal", null, 10);

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Si_Radio_Browser_falla_la_API_responde_con_error_externo()
    {
        var result = await Stations(new FakeRadioBrowser(new(), fail: true)).SearchAsync(null, null, null, 10);

        Assert.Equal(ServiceError.External, result.Error);
    }

    [Fact]
    public async Task Cerca_de_ti_prioriza_las_emisoras_cercanas_y_las_mas_escuchadas()
    {
        var madrid = Enumerable.Range(1, 6)
            .Select(i => Create($"m{i}", $"Madrid {i}", clicks: i * 10, lat: 40.42 + i * 0.01, lon: -3.70))
            .ToList();
        var barcelona = Create("bcn", "Radio Barcelona", clicks: 9999, lat: 41.3874, lon: 2.1686);
        var rb = new FakeRadioBrowser(madrid.Append(barcelona).ToList());

        var result = await Nearby(rb).GetAsync(40.4168, -3.7038, null);

        Assert.True(result.Success);
        var dto = result.Value!;
        Assert.True(dto.IsLocal);
        Assert.Equal("Lo más escuchado en Madrid", dto.Title);
        // Las 6 de Madrid van primero (de más a menos escuchada) aunque Barcelona tenga más escuchas.
        Assert.Equal(new[] { "m6", "m5", "m4", "m3", "m2", "m1" }, dto.Stations.Take(6).Select(s => s.Id));
        Assert.All(dto.Stations.Take(6), s => Assert.True(s.DistanceKm < 20));
        // Barcelona aparece después, para completar con lo más escuchado del país.
        Assert.Equal("bcn", dto.Stations[6].Id);
    }

    [Fact]
    public async Task Si_hay_pocas_cerca_el_titulo_indica_el_pais()
    {
        var rb = new FakeRadioBrowser(new() { Create("bcn", "Radio Barcelona", 500, 41.3874, 2.1686) });

        var result = await Nearby(rb).GetAsync(40.4168, -3.7038, null);

        Assert.False(result.Value!.IsLocal);
        Assert.Equal("Lo más escuchado en España", result.Value.Title);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    public async Task Coordenadas_imposibles_se_rechazan(double lat, double lon)
    {
        var result = await Nearby(new FakeRadioBrowser(new())).GetAsync(lat, lon, null);

        Assert.Equal(ServiceError.Validation, result.Error);
    }
}
