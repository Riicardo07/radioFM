namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>Emisora creada por el usuario a partir de un link de YouTube (playlist o vídeo).</summary>
public class YouTubeStation
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }

    /// <summary>"playlist" o "video".</summary>
    public string Kind { get; set; } = "playlist";
    public string YouTubeId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
