namespace RadioFreeDAM.Api.Dtos;

// ---- Usuarios ----
public record RegisterRequest(string? Email, string? Password, string? DisplayName);
public record LoginRequest(string? Email, string? Password);
public record UserDto(int Id, string Email, string DisplayName);
public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public record DeleteAccountRequest(string? Password);
public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);

// ---- Emisoras ----
/// <summary>Emisora ya adaptada por nuestra API (la app nunca ve el formato de Radio Browser).</summary>
public record StationDto(
    string Id,
    string Name,
    string StreamUrl,
    string? FaviconUrl,
    string? Tags,
    string? Country,
    string? Codec,
    int Bitrate,
    string? Homepage,
    int ClickCount = 0,
    int ClickTrend = 0,
    int Votes = 0,
    string? State = null,
    double? DistanceKm = null);

/// <summary>Lo más escuchado cerca del usuario.</summary>
public record NearbyResultDto(
    string Title,
    string? City,
    string? Region,
    string? Country,
    string? CountryCode,
    string Source,
    bool IsLocal,
    List<StationDto> Stations);

/// <summary>Canción que suena ahora en una emisora (metadatos ICY del stream).</summary>
public record NowPlayingDto(bool Available, string? Title, string? Artist, string? Song);

public record GenreDto(string Id, string Name, string Emoji);

// ---- Favoritas ----
public record AddFavoriteRequest(
    string? StationId,
    string? Name,
    string? StreamUrl,
    string? FaviconUrl,
    string? Tags,
    string? Country);

public record FavoriteDto(
    string StationId,
    string Name,
    string StreamUrl,
    string? FaviconUrl,
    string? Tags,
    string? Country,
    DateTime AddedAt);

// ---- Emisoras Spotify ----
public record AddSpotifyStationRequest(string? Url);

public record SpotifyStationDto(
    int Id,
    string Kind,
    string SpotifyId,
    string Name,
    string? ImageUrl,
    string EmbedUrl,
    string OpenUrl,
    DateTime CreatedAt);

// ---- YouTube ----
public record AddYouTubeStationRequest(string? Url);

public record YouTubeStationDto(
    int Id,
    string Kind,
    string YouTubeId,
    string Name,
    string? ImageUrl,
    string PlayUrl,
    string OpenUrl,
    DateTime CreatedAt);

// ---- Historial ----
public record RecordPlayRequest(
    string? Kind,
    string? ItemId,
    string? Name,
    string? Subtitle,
    string? ImageUrl,
    string? PlayUrl);

public record HistoryEntryDto(
    int Id,
    string Kind,
    string ItemId,
    string Name,
    string? Subtitle,
    string? ImageUrl,
    string PlayUrl,
    int PlayCount,
    DateTime FirstPlayedAt,
    DateTime LastPlayedAt);

// ---- Errores ----
public record ErrorResponse(string Message);

/// <summary>Una entrada de la actividad de seguridad de la cuenta.</summary>
public record SecurityEventDto(string Type, string Description, bool IsWarning, DateTime CreatedAt, string? Device, string? Ip);
