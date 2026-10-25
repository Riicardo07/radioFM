namespace RadioFreeDAM.App.Models;

// Objetos que viajan en JSON entre la app y nuestra API.

public record UserInfo(int Id, string Email, string DisplayName);
public record AuthResult(string Token, DateTime ExpiresAt, UserInfo User);
public record RegisterRequest(string Email, string Password, string DisplayName);
public record LoginRequest(string Email, string Password);

public record StationDto(
    string Id, string Name, string StreamUrl, string? FaviconUrl,
    string? Tags, string? Country, string? Codec, int Bitrate, string? Homepage);

public record Genre(string Id, string Name, string Emoji)
{
    public string Label => $"{Emoji} {Name}";
}

public record FavoriteDto(
    string StationId, string Name, string StreamUrl, string? FaviconUrl,
    string? Tags, string? Country, DateTime AddedAt);

public record AddFavoriteRequest(
    string StationId, string Name, string StreamUrl, string? FaviconUrl, string? Tags, string? Country);

public record ErrorResponse(string? Message);

/// <summary>Emisora creada por el usuario a partir de un link de playlist/álbum de Spotify.</summary>
public record SpotifyStationDto(
    int Id, string Kind, string SpotifyId, string Name, string? ImageUrl,
    string EmbedUrl, string OpenUrl, DateTime CreatedAt)
{
    public string Image => string.IsNullOrWhiteSpace(ImageUrl) ? "radio_placeholder.png" : ImageUrl!;
    public string KindLabel => Kind == "album" ? "Álbum de Spotify" : "Playlist de Spotify";
}

public record AddSpotifyStationRequest(string Url);
