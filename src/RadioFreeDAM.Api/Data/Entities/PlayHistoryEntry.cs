namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>
/// Una emisora (radio o Spotify) que el usuario ha escuchado. Hay una fila por emisora y usuario:
/// al volver a escucharla se actualiza la fecha y se suma una reproducción.
/// </summary>
public class PlayHistoryEntry
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"radio" o "spotify".</summary>
    public string Kind { get; set; } = "radio";
    /// <summary>Radio: stationuuid. Spotify: "playlist/ID" o "album/ID".</summary>
    public string ItemId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string? ImageUrl { get; set; }
    /// <summary>Radio: URL del stream. Spotify: URL del reproductor incrustado.</summary>
    public string PlayUrl { get; set; } = string.Empty;

    public int PlayCount { get; set; } = 1;
    public DateTime FirstPlayedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastPlayedAt { get; set; } = DateTime.UtcNow;
}
