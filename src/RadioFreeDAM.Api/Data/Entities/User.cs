namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>Usuario registrado. El correo es único (índice en AppDbContext).</summary>
public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<Favorite> Favorites { get; set; } = new();
    public List<SpotifyStation> SpotifyStations { get; set; } = new();
    public List<PlayHistoryEntry> History { get; set; } = new();
    public List<YouTubeStation> YouTubeStations { get; set; } = new();
}
