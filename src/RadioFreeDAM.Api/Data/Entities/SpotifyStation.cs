namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>
/// "Emisora" creada por el usuario a partir de un link de Spotify (playlist o álbum).
/// Solo guardamos la referencia (tipo + id) y los datos públicos que devuelve Spotify (título, portada).
/// </summary>
public class SpotifyStation
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"playlist" o "album".</summary>
    public string Kind { get; set; } = "playlist";
    /// <summary>Id de 22 caracteres de Spotify.</summary>
    public string SpotifyId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
