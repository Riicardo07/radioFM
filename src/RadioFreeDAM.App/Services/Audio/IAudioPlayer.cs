namespace RadioFreeDAM.App.Services.Audio;

public enum AudioPlayerState
{
    Stopped,
    Loading,
    Buffering,
    Playing
}

/// <summary>
/// Reproductor de audio en streaming. Cada plataforma tiene su implementación
/// (Platforms/Android/AndroidAudioPlayer.cs y Platforms/Windows/WindowsAudioPlayer.cs).
/// Los eventos pueden llegar desde hilos secundarios.
/// </summary>
public interface IAudioPlayer
{
    event EventHandler<AudioPlayerState>? StateChanged;
    event EventHandler<string>? ErrorOccurred;

    void Play(string url);
    void Stop();
    void SetVolume(double volume);

    /// <summary>
    /// Título, artista y carátula para los controles multimedia del sistema
    /// (en Windows: panel de volumen y teclas multimedia). Por defecto no hace nada.
    /// </summary>
    void SetMetadata(string title, string? artist, string? imageUrl) { }
}

/// <summary>Implementación vacía para plataformas sin reproductor (evita que la app falle).</summary>
public class NullAudioPlayer : IAudioPlayer
{
    public event EventHandler<AudioPlayerState>? StateChanged;
    public event EventHandler<string>? ErrorOccurred;

    public void Play(string url) => ErrorOccurred?.Invoke(this, "La reproducción no está disponible en esta plataforma.");
    public void Stop() => StateChanged?.Invoke(this, AudioPlayerState.Stopped);
    public void SetVolume(double volume) { }
}
