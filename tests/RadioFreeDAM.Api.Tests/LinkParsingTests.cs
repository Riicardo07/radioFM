using System.Net;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Reconocimiento de links de Spotify y YouTube para crear emisoras.</summary>
public class LinkParsingTests
{
    [Theory]
    [InlineData("https://open.spotify.com/playlist/37i9dQZF1DX0XUsuxWHRQd?si=abc123", "playlist", "37i9dQZF1DX0XUsuxWHRQd")]
    [InlineData("https://open.spotify.com/intl-es/album/4aawyAB9vmqN3uQ7FjRGTy", "album", "4aawyAB9vmqN3uQ7FjRGTy")]
    [InlineData("spotify:playlist:37i9dQZF1DX0XUsuxWHRQd", "playlist", "37i9dQZF1DX0XUsuxWHRQd")]
    [InlineData("https://open.spotify.com/embed/playlist/37i9dQZF1DX0XUsuxWHRQd", "playlist", "37i9dQZF1DX0XUsuxWHRQd")]
    public void Links_de_Spotify_validos(string url, string kind, string id)
    {
        var r = SpotifyClient.Parse(url);

        Assert.NotNull(r);
        Assert.Equal(kind, r!.Kind);
        Assert.Equal(id, r.Id);
    }

    [Theory]
    [InlineData("https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC")] // una canción suelta no es una emisora
    [InlineData("https://example.com/playlist/37i9dQZF1DX0XUsuxWHRQd")]
    [InlineData("")]
    [InlineData(null)]
    public void Links_que_no_son_playlists_de_Spotify(string? url)
    {
        Assert.Null(SpotifyClient.Parse(url));
    }

    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG", "playlist", "PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG", "playlist", "PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "video", "dQw4w9WgXcQ")]
    [InlineData("https://m.youtube.com/watch?v=dQw4w9WgXcQ", "video", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "video", "dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/playlist?list=PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG", "playlist", "PLx0sYbCqOb8TBPRdmBHs5Iftvv9TPboYG")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=RDdQw4w9WgXcQ", "video", "dQw4w9WgXcQ")] // mix automático → el vídeo
    public void Links_de_YouTube_validos(string url, string kind, string id)
    {
        var r = YouTubeClient.Parse(url);

        Assert.NotNull(r);
        Assert.Equal(kind, r!.Kind);
        Assert.Equal(id, r.Id);
    }

    [Theory]
    [InlineData("https://vimeo.com/123456")]
    [InlineData("https://www.youtube.com/")]
    [InlineData("no es un link")]
    public void Links_que_no_son_de_YouTube(string url)
    {
        Assert.Null(YouTubeClient.Parse(url));
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("192.168.1.40", true)]
    [InlineData("172.20.0.5", true)]
    [InlineData("::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("185.199.108.153", false)]
    public void Detecta_direcciones_de_red_interna(string ip, bool isPrivate)
    {
        // La API no se conecta a direcciones internas al leer la canción que suena (protección SSRF).
        Assert.Equal(isPrivate, GeoClient.IsPrivate(IPAddress.Parse(ip)));
    }
}
