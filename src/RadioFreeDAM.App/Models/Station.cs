using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioFreeDAM.App.Models;

/// <summary>
/// Emisora tal y como la usa la app (viene de nuestra API, nunca directamente de Radio Browser).
/// Es observable para que el corazón de favorita y el indicador "sonando" se actualicen solos.
/// </summary>
public partial class Station : ObservableObject
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string StreamUrl { get; set; } = string.Empty;
    public string? FaviconUrl { get; set; }
    public string? Tags { get; set; }
    public string? Country { get; set; }
    public string? Codec { get; set; }
    public int Bitrate { get; set; }
    public string? Homepage { get; set; }

    [ObservableProperty]
    private bool isFavorite;

    [ObservableProperty]
    private bool isCurrent;

    /// <summary>Logo de la emisora o imagen por defecto.</summary>
    public string Logo => string.IsNullOrWhiteSpace(FaviconUrl) ? "radio_placeholder.png" : FaviconUrl!;

    /// <summary>Texto secundario: país · 3 primeras etiquetas.</summary>
    public string Subtitle
    {
        get
        {
            var tags = string.IsNullOrWhiteSpace(Tags)
                ? string.Empty
                : string.Join(", ", Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(3));
            var parts = new[] { Country, tags }.Where(p => !string.IsNullOrWhiteSpace(p));
            var text = string.Join(" · ", parts);
            return string.IsNullOrEmpty(text) ? "Radio online" : text;
        }
    }

    public string Quality => Bitrate > 0
        ? $"{Codec?.ToUpperInvariant()} {Bitrate} kbps".Trim()
        : (Codec?.ToUpperInvariant() ?? string.Empty);
}
