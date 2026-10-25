using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Controls;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Audio;

namespace RadioFreeDAM.App.ViewModels;

public enum PlaybackSource
{
    None,
    Radio,
    Spotify
}

/// <summary>
/// Reproductor ÚNICO de la app (singleton). Controla tanto la radio (audio nativo) como las
/// emisoras Spotify (reproductor oficial incrustado en la pestaña Reproductor).
/// Regla clave: solo suena una fuente a la vez; al empezar una se para la otra.
/// Lo comparten la pestaña Reproductor y el mini reproductor de Inicio, Favoritos y Spotify.
/// </summary>
public partial class PlayerViewModel : ObservableObject
{
    private const string BlankPage = "about:blank";

    private readonly IAudioPlayer _audio;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;
    private readonly HistoryService _history;

    public PlayerViewModel(IAudioPlayer audio, FavoritesService favorites, SpotifyService spotify, HistoryService history)
    {
        _audio = audio;
        _favorites = favorites;
        _spotify = spotify;
        _history = history;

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

    // ------------------------------------------------------------------ estado

    [ObservableProperty] private PlaybackSource source = PlaybackSource.None;
    [ObservableProperty] private Station? currentStation;
    [ObservableProperty] private SpotifyStationDto? currentSpotify;
    [ObservableProperty] private AudioPlayerState state = AudioPlayerState.Stopped;
    [ObservableProperty] private string? errorMessage;
    [ObservableProperty] private double volume = 1;

    /// <summary>Página que carga el WebView de la pestaña Reproductor (reproductor de Spotify).</summary>
    [ObservableProperty] private WebViewSource? spotifySource = new UrlWebViewSource { Url = BlankPage };

    /// <summary>true mientras el reproductor de Spotify está cargado (sonando o listo para sonar).</summary>
    [ObservableProperty] private bool spotifyLoaded;

    partial void OnSourceChanged(PlaybackSource value) => RaiseDerived();
    partial void OnCurrentStationChanged(Station? value) => RaiseDerived();
    partial void OnCurrentSpotifyChanged(SpotifyStationDto? value) => RaiseDerived();
    partial void OnStateChanged(AudioPlayerState value) => RaiseDerived();
    partial void OnErrorMessageChanged(string? value) => RaiseDerived();
    partial void OnSpotifyLoadedChanged(bool value) => RaiseDerived();
    partial void OnVolumeChanged(double value) => _audio.SetVolume(value);

    public bool HasMedia => Source != PlaybackSource.None;
    public bool IsRadio => Source == PlaybackSource.Radio;
    public bool IsSpotify => Source == PlaybackSource.Spotify;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Sonando o intentando sonar.</summary>
    public bool IsActive => IsSpotify ? SpotifyLoaded : IsRadio && State != AudioPlayerState.Stopped;
    public bool IsLoading => IsRadio && State is AudioPlayerState.Loading or AudioPlayerState.Buffering;
    public bool IsLive => IsRadio && State == AudioPlayerState.Playing;
    public bool ShowPlayGlyph => !IsLoading;

    public string NowTitle => IsSpotify ? CurrentSpotify?.Name ?? "" : CurrentStation?.Name ?? "";
    public string NowSubtitle => IsSpotify ? CurrentSpotify?.KindLabel ?? "" : CurrentStation?.Subtitle ?? "";
    public string NowImage => IsSpotify ? CurrentSpotify?.Image ?? "radio_placeholder.png" : CurrentStation?.Logo ?? "radio_placeholder.png";
    public string? NowQuality => IsRadio ? CurrentStation?.Quality : null;
    public bool HasQuality => !string.IsNullOrWhiteSpace(NowQuality);

    public string SourceBadge => IsSpotify ? "SPOTIFY" : "RADIO EN DIRECTO";

    public string PlayGlyph => IsActive ? Icons.Pause : Icons.Play;

    public string StatusText => Source switch
    {
        PlaybackSource.Spotify => SpotifyLoaded ? "Pulsa ▶ en el reproductor de Spotify" : "Detenido",
        PlaybackSource.Radio => State switch
        {
            AudioPlayerState.Loading => "Conectando…",
            AudioPlayerState.Buffering => "Cargando…",
            AudioPlayerState.Playing => "En directo",
            _ => HasError ? "Error de reproducción" : "Detenido"
        },
        _ => ""
    };

    /// <summary>Texto corto para el mini reproductor.</summary>
    public string MiniStatusText => Source switch
    {
        PlaybackSource.Spotify => SpotifyLoaded ? "Spotify" : "Spotify · detenido",
        PlaybackSource.Radio => StatusText,
        _ => ""
    };

    private void RaiseDerived()
    {
        foreach (var name in new[]
                 {
                     nameof(HasMedia), nameof(IsRadio), nameof(IsSpotify), nameof(HasError), nameof(IsActive),
                     nameof(IsLoading), nameof(IsLive), nameof(ShowPlayGlyph), nameof(NowTitle), nameof(NowSubtitle),
                     nameof(NowImage), nameof(NowQuality), nameof(HasQuality), nameof(SourceBadge), nameof(PlayGlyph),
                     nameof(StatusText), nameof(MiniStatusText)
                 })
            OnPropertyChanged(name);
    }

    // ------------------------------------------------------------------ radio

    /// <summary>Selecciona una emisora de radio y empieza a sonar (para Spotify si sonaba).</summary>
    [RelayCommand]
    public void Play(Station? station)
    {
        if (station is null) return;
        if (IsRadio && CurrentStation?.Id == station.Id && IsActive) return; // ya está sonando

        UnloadSpotify();

        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        station.IsCurrent = true;
        station.IsFavorite = _favorites.IsFavorite(station.Id);
        CurrentStation = station;
        CurrentSpotify = null;
        Source = PlaybackSource.Radio;
        ErrorMessage = null;
        _audio.Play(station.StreamUrl);

        _ = _history.RecordAsync(new RecordPlayRequest(
            "radio", station.Id, station.Name, station.Subtitle, station.FaviconUrl, station.StreamUrl));
    }

    // ------------------------------------------------------------------ Spotify

    /// <summary>
    /// Reproduce una emisora Spotify: para la radio, carga el reproductor oficial de Spotify
    /// en la pestaña Reproductor y lleva al usuario allí.
    /// </summary>
    [RelayCommand]
    public async Task PlaySpotifyAsync(SpotifyStationDto? station)
    {
        if (station is null) return;

        _audio.Stop();
        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        CurrentStation = null;

        CurrentSpotify = station;
        Source = PlaybackSource.Spotify;
        ErrorMessage = null;
        LoadSpotify(station.EmbedUrl);

        _ = _history.RecordAsync(new RecordPlayRequest(
            "spotify", $"{station.Kind}/{station.SpotifyId}", station.Name, station.KindLabel, station.ImageUrl, station.EmbedUrl));

        await Shell.Current.GoToAsync("//main/player");
    }

    /// <summary>
    /// Abre la pantalla de inicio de sesión de Spotify a pantalla completa.
    /// Al terminar, OnSpotifyLoggedIn recarga el reproductor ya con la sesión iniciada.
    /// </summary>
    [RelayCommand]
    private async Task SpotifyLoginAsync()
    {
        try
        {
            await Shell.Current.GoToAsync("spotifylogin");
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("PlayerViewModel.SpotifyLogin", ex);
            await Shell.Current.DisplayAlertAsync("Spotify", "No se pudo abrir el inicio de sesión de Spotify.", "Aceptar");
        }
    }

    /// <summary>Llamado por SpotifyLoginPage cuando hay sesión de Spotify (nueva o de antes).</summary>
    public void OnSpotifyLoggedIn(bool reload)
    {
        SpotifyLoggedIn = true;
        if (reload && IsSpotify && CurrentSpotify is not null) LoadSpotify(CurrentSpotify.EmbedUrl);
    }

    /// <summary>true cuando el usuario ya ha iniciado sesión en Spotify en esta sesión de la app.</summary>
    [ObservableProperty] private bool spotifyLoggedIn;

    [RelayCommand]
    private void ReloadSpotify()
    {
        if (CurrentSpotify is not null) LoadSpotify(CurrentSpotify.EmbedUrl);
    }

    private void LoadSpotify(string url)
    {
        SpotifySource = new UrlWebViewSource { Url = url };
        SpotifyLoaded = true;
    }

    /// <summary>Vacía el reproductor de Spotify: así deja de sonar seguro.</summary>
    private void UnloadSpotify()
    {
        if (!SpotifyLoaded) return;
        SpotifySource = new UrlWebViewSource { Url = BlankPage };
        SpotifyLoaded = false;
    }

    // ------------------------------------------------------------------ historial

    /// <summary>Vuelve a reproducir algo del historial (radio o Spotify).</summary>
    [RelayCommand]
    public async Task PlayHistoryAsync(HistoryEntryDto? entry)
    {
        if (entry is null) return;

        if (entry.IsSpotify)
        {
            var parts = entry.ItemId.Split('/', 2);
            if (parts.Length != 2) return;
            var dto = new SpotifyStationDto(0, parts[0], parts[1], entry.Name, entry.ImageUrl,
                entry.PlayUrl, $"https://open.spotify.com/{parts[0]}/{parts[1]}", entry.FirstPlayedAt);
            await PlaySpotifyAsync(dto);
        }
        else
        {
            Play(new Station
            {
                Id = entry.ItemId,
                Name = entry.Name,
                StreamUrl = entry.PlayUrl,
                FaviconUrl = entry.ImageUrl,
                Tags = entry.Subtitle
            });
        }
    }

    // ------------------------------------------------------------------ controles comunes

    [RelayCommand]
    private void TogglePlay()
    {
        switch (Source)
        {
            case PlaybackSource.Radio when CurrentStation is not null:
                if (IsActive) _audio.Stop();
                else
                {
                    ErrorMessage = null;
                    _audio.Play(CurrentStation.StreamUrl);
                }
                break;

            case PlaybackSource.Spotify when CurrentSpotify is not null:
                if (SpotifyLoaded) UnloadSpotify();
                else LoadSpotify(CurrentSpotify.EmbedUrl);
                break;
        }
    }

    /// <summary>Para todo lo que esté sonando.</summary>
    [RelayCommand]
    public void Stop()
    {
        _audio.Stop();
        UnloadSpotify();
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (CurrentStation is null || !IsRadio) return;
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
        bool ok;
        if (IsSpotify && CurrentSpotify is not null)
        {
            ok = await _spotify.OpenAsync(CurrentSpotify.Kind, CurrentSpotify.SpotifyId, CurrentSpotify.OpenUrl);
        }
        else
        {
            ok = await _spotify.OpenSearchAsync(CurrentStation?.Name ?? SpotifyService.RapSearch);
        }

        if (!ok) await Shell.Current.DisplayAlertAsync("Spotify", "No se pudo abrir Spotify.", "Aceptar");
    }

    [RelayCommand]
    private Task GoToPlayerAsync() => Shell.Current.GoToAsync("//main/player");

    /// <summary>Al cerrar sesión se para todo y se olvida lo que sonaba.</summary>
    public void Reset()
    {
        Stop();
        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        CurrentStation = null;
        CurrentSpotify = null;
        Source = PlaybackSource.None;
        ErrorMessage = null;
    }
}
