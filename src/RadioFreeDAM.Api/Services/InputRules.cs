namespace RadioFreeDAM.Api.Services;

/// <summary>Reglas comunes para los datos que envía la app (nunca se confía en el cliente).</summary>
public static class InputRules
{
    public const int MaxUrlLength = 1000; // igual que el tamaño de las columnas en la BD

    /// <summary>true si es una dirección web http/https absoluta y de longitud razonable.</summary>
    public static bool IsWebUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url.Length <= MaxUrlLength
        && Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.IsNullOrEmpty(uri.UserInfo);

    /// <summary>La URL si es web (para logos e imágenes); si no (file:, javascript:, data:...), null.</summary>
    public static string? WebUrlOrNull(string? url)
    {
        url = url?.Trim();
        return IsWebUrl(url) ? url : null;
    }
}
