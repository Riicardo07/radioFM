#if IOS || MACCATALYST
using AVFoundation;
using Foundation;
using MediaPlayer;
using RadioFreeDAM.App.Services.Audio;

namespace RadioFreeDAM.App.Platforms.Apple;

/// <summary>
/// Reproductor de streaming para iPhone, iPad y Mac (AVPlayer de Apple).
/// Sigue sonando con la pantalla bloqueada (UIBackgroundModes=audio) y muestra la emisora
/// en el centro de control del sistema.
/// </summary>
public sealed class AppleAudioPlayer : IAudioPlayer
{
    private AVPlayer? _player;
    private IDisposable? _statusObserver;
    private IDisposable? _itemObserver;
    private float _volume = 1f;

    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<string>? ErrorOccurred;

    public void Play(string url)
    {
        Stop();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        {
            ErrorOccurred?.Invoke(this, "La dirección de la emisora no es válida.");
            return;
        }

        try
        {
            var session = AVAudioSession.SharedInstance();
            session.SetCategory(AVAudioSessionCategory.Playback);
            session.SetActive(true);

            StateChanged?.Invoke(this, AudioPlayerState.Loading);
            var item = new AVPlayerItem(new NSUrl(uri.AbsoluteUri));
            _player = new AVPlayer(item) { Volume = _volume, AutomaticallyWaitsToMinimizeStalling = true };

            _statusObserver = _player.AddObserver("timeControlStatus", NSKeyValueObservingOptions.New, _ => OnStatus());
            _itemObserver = item.AddObserver("status", NSKeyValueObservingOptions.New, _ =>
            {
                if (item.Status == AVPlayerItemStatus.Failed)
                    ErrorOccurred?.Invoke(this, "No se puede reproducir esta emisora ahora mismo.");
            });

            _player.Play();
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("AppleAudioPlayer.Play", ex);
            ErrorOccurred?.Invoke(this, "No se pudo iniciar la reproducción.");
        }
    }

    private void OnStatus()
    {
        var state = _player?.TimeControlStatus switch
        {
            AVPlayerTimeControlStatus.Playing => AudioPlayerState.Playing,
            AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate => AudioPlayerState.Buffering,
            _ => AudioPlayerState.Stopped
        };
        // Un stream en pausa por buffer no debe aparecer como "parado".
        if (state != AudioPlayerState.Stopped || _player is null) StateChanged?.Invoke(this, state);
    }

    public void Stop()
    {
        _statusObserver?.Dispose();
        _itemObserver?.Dispose();
        _statusObserver = _itemObserver = null;
        if (_player is not null)
        {
            _player.Pause();
            _player.ReplaceCurrentItemWithPlayerItem(null);
            _player.Dispose();
            _player = null;
        }
        StateChanged?.Invoke(this, AudioPlayerState.Stopped);
    }

    public void SetVolume(double volume)
    {
        _volume = (float)Math.Clamp(volume, 0, 1);
        if (_player is not null) _player.Volume = _volume;
    }

    public void SetMetadata(string title, string? artist, string? imageUrl)
    {
        try
        {
            MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = new MPNowPlayingInfo
            {
                Title = title,
                Artist = artist ?? "RadioFreeDAM",
                IsLiveStream = true
            };
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("AppleAudioPlayer.Metadata", ex);
        }
    }
}
#endif
