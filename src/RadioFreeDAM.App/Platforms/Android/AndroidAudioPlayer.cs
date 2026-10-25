using Android.Media;
using Android.OS;
using RadioFreeDAM.App.Services.Audio;
using AndroidMediaPlayer = Android.Media.MediaPlayer;

namespace RadioFreeDAM.App.Platforms.Droid;

/// <summary>
/// Reproductor de streaming para Android basado en MediaPlayer nativo.
/// No necesita estar en ninguna pantalla, así que la música sigue al cambiar de pestaña.
/// </summary>
public class AndroidAudioPlayer : IAudioPlayer
{
    private AndroidMediaPlayer? _player;
    private float _volume = 1f;

    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<string>? ErrorOccurred;

    public void Play(string url)
    {
        Stop();

        var player = new AndroidMediaPlayer();
        _player = player;

        player.SetAudioAttributes(new AudioAttributes.Builder()
            .SetUsage(AudioUsageKind.Media)!
            .SetContentType(AudioContentType.Music)!
            .Build()!);
        player.SetWakeMode(global::Android.App.Application.Context, WakeLockFlags.Partial);

        player.Prepared += (_, _) =>
        {
            if (!ReferenceEquals(_player, player)) return; // ya se eligió otra emisora
            player.SetVolume(_volume, _volume);
            player.Start();
            StateChanged?.Invoke(this, AudioPlayerState.Playing);
        };

        player.Info += (_, e) =>
        {
            if (!ReferenceEquals(_player, player)) return;
            if (e.What == MediaInfo.BufferingStart) StateChanged?.Invoke(this, AudioPlayerState.Buffering);
            else if (e.What == MediaInfo.BufferingEnd) StateChanged?.Invoke(this, AudioPlayerState.Playing);
        };

        player.Error += (_, e) =>
        {
            e.Handled = true;
            if (!ReferenceEquals(_player, player)) return;
            Release();
            ErrorOccurred?.Invoke(this, "No se puede reproducir esta emisora (el stream no responde o el formato no es compatible).");
        };

        player.Completion += (_, _) =>
        {
            if (!ReferenceEquals(_player, player)) return;
            Release();
            ErrorOccurred?.Invoke(this, "La emisora ha cortado la emisión.");
        };

        try
        {
            StateChanged?.Invoke(this, AudioPlayerState.Loading);
            player.SetDataSource(url);
            player.PrepareAsync();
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
        _volume = (float)Math.Clamp(volume, 0, 1);
        try { _player?.SetVolume(_volume, _volume); } catch (Java.Lang.IllegalStateException) { }
    }

    private void Release()
    {
        var p = _player;
        _player = null;
        if (p is null) return;
        try
        {
            if (p.IsPlaying) p.Stop();
        }
        catch (Java.Lang.IllegalStateException) { /* aún no estaba preparado */ }
        p.Reset();
        p.Release();
        p.Dispose();
    }
}
