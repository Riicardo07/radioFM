using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RadioFreeDAM.Api.Services;
using static RadioFreeDAM.Api.Tests.StationFactory;

namespace RadioFreeDAM.Api.Tests;

/// <summary>La API adapta el catálogo de Radio Browser y calcula lo más escuchado cerca.</summary>
public class StationAndNearbyTests : IDisposable
{
    private readonly string _cacheDir = Path.Combine(Path.GetTempPath(), "rfd-catalog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_cacheDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private CatalogSnapshotStore Snapshots() => new(
        Options.Create(new CatalogOptions { CacheDirectory = _cacheDir }), new TestHostEnvironment(),
        NullLogger<CatalogSnapshotStore>.Instance);

    private StationService Stations(IRadioBrowserClient rb, IMemoryCache? cache = null) =>
        new(rb, cache ?? new MemoryCache(new MemoryCacheOptions()), Options.Create(new RadioBrowserOptions()),
            Snapshots(), NullLogger<StationService>.Instance);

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
    public async Task Si_Radio_Browser_falla_y_no_hay_copia_se_usan_las_emisoras_de_reserva()
    {
        var result = await Stations(new FakeRadioBrowser(new(), fail: true)).SearchAsync(null, null, null, 10);

        Assert.True(result.Success);
        Assert.NotEmpty(result.Value!);
        Assert.All(result.Value!, s => Assert.StartsWith("reserva-", s.Id));
    }

    [Fact]
    public async Task Las_emisoras_de_reserva_respetan_el_genero()
    {
        var result = await Stations(new FakeRadioBrowser(new(), fail: true)).SearchAsync(null, "rap", null, 50);

        Assert.True(result.Success);
        Assert.NotEmpty(result.Value!);
        Assert.All(result.Value!, s => Assert.Contains("hip hop", s.Tags!, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Las_emisoras_de_reserva_estan_incluidas_y_son_validas()
    {
        Assert.True(SeedCatalog.Stations.Count >= 20);
        Assert.All(SeedCatalog.Stations, s => Assert.True(InputRules.IsWebUrl(s.StreamUrl), s.Name));
        Assert.Equal(SeedCatalog.Stations.Count, SeedCatalog.Stations.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public async Task Si_Radio_Browser_se_cae_se_sirve_la_ultima_copia_buena()
    {
        var live = new SwitchableRadioBrowser(new() { Create("x", "Radio X", 10, url: "https://x.example.com/live") });
        await Stations(live).SearchAsync(null, null, null, 10);   // guarda la copia

        live.Down = true;
        var result = await Stations(live).SearchAsync(null, null, null, 10); // otra instancia, sin caché en memoria

        Assert.True(result.Success);
        Assert.Equal("x", Assert.Single(result.Value!).Id);
    }

    [Fact]
    public void El_cortacircuitos_se_abre_tras_3_fallos_y_se_cierra_con_un_acierto()
    {
        var health = new RadioBrowserHealth();
        Assert.Equal("ok", health.Status);

        health.ReportFailure();
        health.ReportFailure();
        Assert.False(health.IsOpen);
        Assert.Equal("degradado", health.Status);

        health.ReportFailure();
        Assert.True(health.IsOpen);
        Assert.Equal("caido", health.Status);

        health.ReportSuccess(2);
        Assert.False(health.IsOpen);
        Assert.Equal(2, health.PreferredServer);
    }

    private sealed class SwitchableRadioBrowser(List<RadioBrowserStation> stations) : IRadioBrowserClient
    {
        public bool Down { get; set; }

        public Task<List<RadioBrowserStation>> SearchAsync(string? name, string? tag, string? countryCode, int limit, CancellationToken ct = default) =>
            Down ? throw new RadioBrowserException("caído") : Task.FromResult(stations.ToList());

        public Task<List<RadioBrowserStation>> SearchAsync(IDictionary<string, string> parameters, CancellationToken ct = default) =>
            SearchAsync(null, null, null, 10, ct);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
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
