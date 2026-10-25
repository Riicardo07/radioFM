using RadioFreeDAM.App.Services.Audio;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace RadioFreeDAM.App.Platforms.WinUI;

/// <summary>
/// Reproductor de streaming para Windows basado en Windows.Media.Playback.
/// Se integra con los controles multimedia del sistema: la emisora y la canción aparecen
/// en el panel de volumen de Windows y funcionan las teclas de reproducir/pausar.
/// </summary>
public class WindowsAudioPlayer : IAudioPlayer
{
    private MediaPlayer? _player;
    private MediaPlaybackItem? _item;
    private double _volume = 1;
    private string _title = "RadioFreeDAM";
    private string? _artist;
    private string? _imageUrl;

    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<string>? ErrorOccurred;

    public void Play(string url)
    {
        Stop();

        var player = new MediaPlayer { Volume = _volume };
        _player = player;

        player.MediaOpened += (_, _) =>
        {
            if (ReferenceEquals(_player, player)) StateChanged?.Invoke(this, AudioPlayerState.Playing);
        };
        player.MediaFailed += (_, _) =>
        {
            if (!ReferenceEquals(_player, player)) return;
            Release();
            ErrorOccurred?.Invoke(this, "No se puede reproducir esta emisora (el stream no responde o el formato no es compatible).");
        };
        player.PlaybackSession.BufferingStarted += (_, _) =>
        {
            if (ReferenceEquals(_player, player)) StateChanged?.Invoke(this, AudioPlayerState.Buffering);
        };
        player.PlaybackSession.BufferingEnded += (_, _) =>
        {
            if (ReferenceEquals(_player, player)) StateChanged?.Invoke(this, AudioPlayerState.Playing);
        };
        // Pausa / reanudar desde las teclas multimedia o el panel de Windows.
        player.PlaybackSession.PlaybackStateChanged += (session, _) =>
        {
            if (!ReferenceEquals(_player, player)) return;
            if (session.PlaybackState == MediaPlaybackState.Paused) StateChanged?.Invoke(this, AudioPlayerState.Stopped);
            else if (session.PlaybackState == MediaPlaybackState.Playing) StateChanged?.Invoke(this, AudioPlayerState.Playing);
        };

        try
        {
            StateChanged?.Invoke(this, AudioPlayerState.Loading);
            _item = new MediaPlaybackItem(MediaSource.CreateFromUri(new Uri(url)));
            ApplyDisplayProperties();
            player.Source = _item;
            player.Play();
        }
        catch (Exception)
        {
            Release();
            ErrorOccurred?.Invoke(this, "La dirección de la emisora no es válida.");
        }
    }

    public void Stop()
    {
        if (_player is null) return;
        Release();
        StateChanged?.Invoke(this, AudioPlayerState.Stopped);
    }

    public void SetVolume(double volume)
    {
        _volume = Math.Clamp(volume, 0, 1);
        if (_player is not null) _player.Volume = _volume;
    }

    public void SetMetadata(string title, string? artist, string? imageUrl)
    {
        _title = string.IsNullOrWhiteSpace(title) ? "RadioFreeDAM" : title;
        _artist = artist;
        _imageUrl = imageUrl;
        ApplyDisplayProperties();
    }

    private void ApplyDisplayProperties()
    {
        if (_item is null) return;
        try
        {
            var props = _item.GetDisplayProperties();
            props.Type = MediaPlaybackType.Music;
            props.MusicProperties.Title = _title;
            props.MusicProperties.Artist = _artist ?? "RadioFreeDAM";
            if (Uri.TryCreate(_imageUrl, UriKind.Absolute, out var img) && (img.Scheme == "http" || img.Scheme == "https"))
                props.Thumbnail = RandomAccessStreamReference.CreateFromUri(img);
            _item.ApplyDisplayProperties(props);
        }
        catch
        {
            // Los metadatos son decorativos: nunca deben cortar la reproducción.
        }
    }

    private void Release()
    {
        var p = _player;
        _player = null;
        _item = null;
        if (p is null) return;
        p.Pause();
        p.Source = null;
        p.Dispose();
    }
}
