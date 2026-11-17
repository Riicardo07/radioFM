namespace RadioFreeDAM.App.Models;

// Objetos que viajan en JSON entre la app y nuestra API.

public record UserInfo(int Id, string Email, string DisplayName);
public record AuthResult(string Token, DateTime ExpiresAt, UserInfo User);
public record RegisterRequest(string Email, string Password, string DisplayName);
public record LoginRequest(string Email, string Password);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record DeleteAccountRequest(string Password);

public record StationDto(
    string Id, string Name, string StreamUrl, string? FaviconUrl,
    string? Tags, string? Country, string? Codec, int Bitrate, string? Homepage,
    int ClickCount = 0, int ClickTrend = 0, int Votes = 0, string? State = null, double? DistanceKm = null);

/// <summary>Lo más escuchado cerca del usuario (respuesta de /api/stations/nearby).</summary>
public record NearbyResult(
    string Title, string? City, string? Region, string? Country, string? CountryCode,
    string Source, bool IsLocal, List<StationDto> Stations);

/// <summary>Canción que suena ahora en una emisora.</summary>
public record NowPlayingInfo(bool Available, string? Title, string? Artist, string? Song);

/// <summary>Emisora creada a partir de un link de YouTube.</summary>
public record YouTubeStationDto(
    int Id, string Kind, string YouTubeId, string Name, string? ImageUrl,
    string PlayUrl, string OpenUrl, DateTime CreatedAt)
{
    public string Image => string.IsNullOrWhiteSpace(ImageUrl) ? "radio_placeholder.png" : ImageUrl!;
    public string KindLabel => Kind == "video" ? "Vídeo de YouTube" : "Playlist de YouTube";
}

public record AddYouTubeStationRequest(string Url);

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

public record RecordPlayRequest(
    string Kind, string ItemId, string Name, string? Subtitle, string? ImageUrl, string PlayUrl);

/// <summary>Entrada del historial de escucha tal y como llega de la API.</summary>
public record HistoryEntryDto(
    int Id, string Kind, string ItemId, string Name, string? Subtitle, string? ImageUrl,
    string PlayUrl, int PlayCount, DateTime FirstPlayedAt, DateTime LastPlayedAt)
{
    public bool IsSpotify => Kind == "spotify";
    public bool IsYouTube => Kind == "youtube";
    public string Image => string.IsNullOrWhiteSpace(ImageUrl) ? "radio_placeholder.png" : ImageUrl!;
    public string SourceLabel => Kind switch { "spotify" => "Spotify", "youtube" => "YouTube", _ => "Radio" };

    /// <summary>"Hace 5 min", "Ayer, 21:40"...</summary>
    public string LastPlayedText => Helpers.TimeText.Relative(LastPlayedAt);

    public string PlayCountText => PlayCount == 1 ? "1 escucha" : $"{PlayCount} escuchas";

    /// <summary>Línea secundaria del historial: "Radio · Hace 5 min · 3 escuchas".</summary>
    public string DetailText => $"{SourceLabel} · {LastPlayedText} · {PlayCountText}";
}

/// <summary>Actividad de seguridad de la cuenta (inicios de sesión, intentos fallidos...).</summary>
public record SecurityEventDto(string Type, string Description, bool IsWarning, DateTime CreatedAt, string? Device, string? Ip)
{
    public string WhenText => Helpers.TimeText.Relative(CreatedAt);

    /// <summary>"Android 14 · 192.168.1.x" a partir del User-Agent que envía la app.</summary>
    public string DetailText
    {
        get
        {
            var device = Device;
            if (device is not null && device.StartsWith("RadioFreeDAM/", StringComparison.Ordinal))
            {
                var open = device.IndexOf('(');
                var close = device.IndexOf(')');
                if (open > 0 && close > open) device = device[(open + 1)..close].Split(';')[0].Trim();
            }
            var parts = new[] { device, Ip }.Where(p => !string.IsNullOrWhiteSpace(p));
            return string.Join(" · ", parts);
        }
    }
}
