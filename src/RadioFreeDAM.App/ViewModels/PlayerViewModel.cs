using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Audio;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>
/// Estado ÚNICO del reproductor (singleton). Lo comparten la pantalla Reproductor y el
/// mini reproductor de Inicio y Favoritos, así que todas muestran siempre lo mismo.
/// </summary>
public partial class PlayerViewModel : ObservableObject
{
    private readonly IAudioPlayer _audio;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;

    public PlayerViewModel(IAudioPlayer audio, FavoritesService favorites, SpotifyService spotify)
    {
        _audio = audio;
        _favorites = favorites;
        _spotify = spotify;

        // El audio avisa desde otros hilos: pasamos al hilo de la interfaz.
        _audio.StateChanged += (_, s) => MainThread.BeginInvokeOnMainThread(() =>
        {
            State = s;
            if (s is AudioPlayerState.Playing) ErrorMessage = null;
        });
        _audio.ErrorOccurred += (_, msg) => MainThread.BeginInvokeOnMainThread(() =>
        {
            State = AudioPlayerState.Stopped;
            ErrorMessage = msg;
        });
        _favorites.FavoritesChanged += (_, _) =>
        {
            if (CurrentStation is not null) CurrentStation.IsFavorite = _favorites.IsFavorite(CurrentStation.Id);
        };
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStation))]
    private Station? currentStation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActive), nameof(IsLoading), nameof(IsLive), nameof(StatusText), nameof(PlayButtonText))]
    private AudioPlayerState state = AudioPlayerState.Stopped;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(StatusText))]
    private string? errorMessage;

    [ObservableProperty]
    private double volume = 1;

    public bool HasStation => CurrentStation is not null;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    /// <summary>Sonando o intentando sonar.</summary>
    public bool IsActive => State != AudioPlayerState.Stopped;
    public bool IsLoading => State is AudioPlayerState.Loading or AudioPlayerState.Buffering;
    public bool IsLive => State == AudioPlayerState.Playing;
    public string PlayButtonText => IsActive ? "■" : "▶";

    public string StatusText => State switch
    {
        AudioPlayerState.Loading => "Conectando…",
        AudioPlayerState.Buffering => "Cargando…",
        AudioPlayerState.Playing => "● EN DIRECTO",
        _ => HasError ? "Error de reproducción" : "Detenido"
    };

    /// <summary>Selecciona una emisora y empieza a sonar.</summary>
    [RelayCommand]
    public void Play(Station? station)
    {
        if (station is null) return;

        // Tocar la emisora que ya suena no la reinicia.
        if (CurrentStation?.Id == station.Id && IsActive) return;

        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        station.IsCurrent = true;
        station.IsFavorite = _favorites.IsFavorite(station.Id);
        CurrentStation = station;
        ErrorMessage = null;
        _audio.Play(station.StreamUrl);
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (CurrentStation is null) return;
        if (IsActive) Stop();
        else
        {
            ErrorMessage = null;
            _audio.Play(CurrentStation.StreamUrl);
        }
    }

    [RelayCommand]
    public void Stop() => _audio.Stop();

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (CurrentStation is null) return;
        try
        {
            await _favorites.ToggleAsync(CurrentStation);
        }
        catch (ApiException ex)
        {
            await Shell.Current.DisplayAlertAsync("Favoritas", ex.Message, "Aceptar");
        }
    }

    [RelayCommand]
    private async Task OpenInSpotifyAsync()
    {
        var query = CurrentStation?.Name ?? SpotifyService.RapSearch;
        if (!await _spotify.OpenSearchAsync(query))
            await Shell.Current.DisplayAlertAsync("Spotify", "No se pudo abrir Spotify.", "Aceptar");
    }

    [RelayCommand]
    private Task GoToPlayerAsync() => Shell.Current.GoToAsync("//main/player");

    partial void OnVolumeChanged(double value) => _audio.SetVolume(value);

    /// <summary>Al cerrar sesión se para la música y se olvida la emisora.</summary>
    public void Reset()
    {
        Stop();
        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        CurrentStation = null;
        ErrorMessage = null;
    }
}
