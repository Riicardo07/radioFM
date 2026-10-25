namespace RadioFreeDAM.App.Models;

/// <summary>Elemento de la pestaña Playlists: una emisora de Spotify o de YouTube.</summary>
public class PlaylistItem
{
    private PlaylistItem() { }

    public SpotifyStationDto? Spotify { get; private init; }
    public YouTubeStationDto? YouTube { get; private init; }

    public bool IsSpotify => Spotify is not null;
    public bool IsYouTube => YouTube is not null;

    public string Provider => IsSpotify ? "spotify" : "youtube";
    public string ProviderLabel => IsSpotify ? "Spotify" : "YouTube";
    public string Name => Spotify?.Name ?? YouTube?.Name ?? "";
    public string Image => Spotify?.Image ?? YouTube?.Image ?? "radio_placeholder.png";
    public string KindLabel => Spotify?.KindLabel ?? YouTube?.KindLabel ?? "";
    public DateTime CreatedAt => Spotify?.CreatedAt ?? YouTube?.CreatedAt ?? DateTime.MinValue;

    public static PlaylistItem From(SpotifyStationDto s) => new() { Spotify = s };
    public static PlaylistItem From(YouTubeStationDto y) => new() { YouTube = y };
}
