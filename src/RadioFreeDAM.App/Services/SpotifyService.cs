namespace RadioFreeDAM.App.Services;

/// <summary>
/// Abrir contenido en la app oficial de Spotify (o en la web si no está instalada).
/// No necesita claves ni cuenta de desarrollador.
/// </summary>
public class SpotifyService
{
    /// <summary>Búsqueda de rap en español lista para abrir.</summary>
    public const string RapSearch = "rap español";

    public Task<bool> OpenSearchAsync(string query)
    {
        var q = Uri.EscapeDataString(string.IsNullOrWhiteSpace(query) ? RapSearch : query.Trim());
        return OpenAsync($"spotify:search:{q}", $"https://open.spotify.com/search/{q}");
    }

    public Task<bool> OpenAsync(string kind, string id, string webUrl) =>
        OpenAsync($"spotify:{kind}:{id}", webUrl);

    private static async Task<bool> OpenAsync(string appUri, string webUrl)
    {
        try
        {
            // 1) App de Spotify instalada → se abre directamente.
            if (await Launcher.Default.TryOpenAsync(new Uri(appUri)))
                return true;
        }
        catch { /* sin app de Spotify */ }

        try
        {
            // 2) Si no, la versión web.
            return await Launcher.Default.OpenAsync(new Uri(webUrl));
        }
        catch
        {
            return false;
        }
    }
}
