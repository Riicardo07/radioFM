namespace RadioFreeDAM.App.Services;

/// <summary>
/// Conexión con Spotify mediante enlaces: abre la app de Spotify (o la web si no está instalada)
/// con una búsqueda o una playlist. No necesita claves ni cuenta de desarrollador.
/// </summary>
public class SpotifyService
{
    /// <summary>Búsqueda de rap en español lista para abrir.</summary>
    public const string RapSearch = "rap español";

    public async Task<bool> OpenSearchAsync(string query)
    {
        var q = Uri.EscapeDataString(string.IsNullOrWhiteSpace(query) ? RapSearch : query.Trim());

        try
        {
            // 1) App de Spotify instalada → se abre directamente.
            if (await Launcher.Default.TryOpenAsync(new Uri($"spotify:search:{q}")))
                return true;
        }
        catch { /* sin app de Spotify */ }

        try
        {
            // 2) Si no, la versión web (open.spotify.com).
            return await Launcher.Default.OpenAsync(new Uri($"https://open.spotify.com/search/{q}"));
        }
        catch
        {
            return false;
        }
    }
}
