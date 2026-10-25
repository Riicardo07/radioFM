namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>
/// Emisora favorita de un usuario. Guardamos una "foto" de la emisora (nombre, stream, logo)
/// para poder mostrarla y reproducirla sin volver a consultar Radio Browser.
/// La pareja (UserId, StationId) es única: un usuario no puede repetir favorita.
/// </summary>
public class Favorite
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>stationuuid de Radio Browser.</summary>
    public string StationId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string StreamUrl { get; set; } = string.Empty;
    public string? FaviconUrl { get; set; }
    public string? Tags { get; set; }
    public string? Country { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}
