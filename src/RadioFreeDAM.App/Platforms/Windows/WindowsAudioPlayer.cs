using RadioFreeDAM.App.Services.Audio;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace RadioFreeDAM.App.Platforms.WinUI;

/// <summary>Reproductor de streaming para Windows basado en Windows.Media.Playback.</summary>
public class WindowsAudioPlayer : IAudioPlayer
{
    private MediaPlayer? _player;
    private double _volume = 1;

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

        try
        {
            StateChanged?.Invoke(this, AudioPlayerState.Loading);
            player.Source = MediaSource.CreateFromUri(new Uri(url));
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

    private void Release()
    {
        var p = _player;
        _player = null;
        if (p is null) return;
        p.Pause();
        p.Source = null;
        p.Dispose();
    }
}
