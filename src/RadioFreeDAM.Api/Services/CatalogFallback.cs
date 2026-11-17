using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadioFreeDAM.Api.Dtos;

namespace RadioFreeDAM.Api.Services;

public class CatalogOptions
{
    /// <summary>Carpeta donde se guarda la última copia buena del catálogo (vacío = cache/catalogo).</summary>
    public string? CacheDirectory { get; set; }

    /// <summary>Antigüedad máxima de la copia guardada que se sirve si Radio Browser está caído.</summary>
    public int MaxStaleDays { get; set; } = 7;
}

/// <summary>
/// Última respuesta buena de cada búsqueda guardada en disco. Si Radio Browser se cae (o la API
/// se reinicia mientras está caído), se sirve esta copia en vez de un error.
/// </summary>
public class CatalogSnapshotStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string _directory;
    private readonly TimeSpan _maxAge;
    private readonly ILogger<CatalogSnapshotStore> _logger;

    public CatalogSnapshotStore(Microsoft.Extensions.Options.IOptions<CatalogOptions> options, IHostEnvironment env,
        ILogger<CatalogSnapshotStore> logger)
    {
        _directory = string.IsNullOrWhiteSpace(options.Value.CacheDirectory)
            ? Path.Combine(env.ContentRootPath, "cache", "catalogo")
            : options.Value.CacheDirectory!;
        _maxAge = TimeSpan.FromDays(Math.Clamp(options.Value.MaxStaleDays, 1, 90));
        _logger = logger;
    }

    public void Save(string key, List<StationDto> stations)
    {
        if (stations.Count == 0) return;
        try
        {
            Directory.CreateDirectory(_directory);
            var path = PathFor(key);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(stations, Json));
            File.Move(temp, path, overwrite: true); // escritura atómica: nunca queda un archivo a medias
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("No se pudo guardar la copia del catálogo: {Message}", ex.Message);
        }
    }

    public List<StationDto>? Load(string key)
    {
        try
        {
            var path = PathFor(key);
            if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > _maxAge) return null;
            return JsonSerializer.Deserialize<List<StationDto>>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning("No se pudo leer la copia del catálogo: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>El nombre del archivo es un hash: la búsqueda del usuario nunca forma parte de una ruta.</summary>
    private string PathFor(string key) =>
        Path.Combine(_directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32] + ".json");
}

/// <summary>
/// Emisoras de reserva incluidas dentro de la propia API (Data/Seed/stations.json).
/// Último recurso: se usan si Radio Browser no responde y no hay ninguna copia guardada.
/// </summary>
public static class SeedCatalog
{
    private static readonly Lazy<IReadOnlyList<StationDto>> All = new(Load);

    public static IReadOnlyList<StationDto> Stations => All.Value;

    /// <summary>Filtra por nombre y por las etiquetas del género (sin etiquetas = todas).</summary>
    public static List<StationDto> Search(string? search, IReadOnlyCollection<string> genreTags, int take)
    {
        IEnumerable<StationDto> q = Stations;
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(s => s.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                             || (s.Tags?.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) ?? false));
        if (genreTags.Count > 0)
            q = q.Where(s => s.Tags is { } tags && genreTags.Any(t => tags.Contains(t, StringComparison.OrdinalIgnoreCase)));
        return q.Take(take).ToList();
    }

    private static IReadOnlyList<StationDto> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("Seed.stations.json", StringComparison.Ordinal));
        if (name is null) return Array.Empty<StationDto>();

        using var stream = assembly.GetManifestResourceStream(name)!;
        using var doc = JsonDocument.Parse(stream);
        var list = new List<StationDto>();
        foreach (var s in doc.RootElement.GetProperty("stations").EnumerateArray())
        {
            var stream_ = s.GetProperty("streamUrl").GetString() ?? "";
            if (!InputRules.IsWebUrl(stream_)) continue;
            list.Add(new StationDto(
                s.GetProperty("id").GetString()!,
                s.GetProperty("name").GetString()!,
                stream_,
                InputRules.WebUrlOrNull(Str(s, "faviconUrl")),
                Str(s, "tags"),
                Str(s, "country"),
                Str(s, "codec"),
                s.TryGetProperty("bitrate", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt32() : 0,
                InputRules.WebUrlOrNull(Str(s, "homepage")),
                0, 0, 0, null, null));
        }
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
