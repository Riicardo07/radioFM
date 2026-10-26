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
    Spotify,
    YouTube
}

/// <summary>
/// Reproductor ÚNICO de la app (singleton). Controla tres fuentes:
/// - Radio: audio nativo (IAudioPlayer).
/// - Spotify y YouTube: su reproductor oficial dentro del WebView de la pestaña Reproductor.
/// Regla clave: solo suena una fuente a la vez; al empezar una se para la otra.
/// Además: canción que suena en la radio, temporizador de apagado y compartir.
/// </summary>
public partial class PlayerViewModel : ObservableObject
{
    private const string BlankPage = "about:blank";
    private static readonly TimeSpan NowPlayingInterval = TimeSpan.FromSeconds(20);

    private readonly IAudioPlayer _audio;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;
    private readonly HistoryService _history;
    private readonly StationService _stations;

    private CancellationTokenSource? _nowPlayingCts;
    private CancellationTokenSource? _sleepCts;

    public PlayerViewModel(IAudioPlayer audio, FavoritesService favorites, SpotifyService spotify,
        HistoryService history, StationService stations)
    {
        _audio = audio;
        _favorites = favorites;
        _spotify = spotify;
        _history = history;
        _stations = stations;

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

    // ================================================================== estado

    [ObservableProperty] private PlaybackSource source = PlaybackSource.None;
    [ObservableProperty] private Station? currentStation;
    [ObservableProperty] private SpotifyStationDto? currentSpotify;
    [ObservableProperty] private YouTubeStationDto? currentYouTube;
    [ObservableProperty] private AudioPlayerState state = AudioPlayerState.Stopped;
    [ObservableProperty] private string? errorMessage;
    [ObservableProperty] private double volume = 1;

    /// <summary>Página que carga el WebView del Reproductor (reproductor de Spotify o YouTube).</summary>
    [ObservableProperty] private WebViewSource? embedSource = new UrlWebViewSource { Url = BlankPage };

    /// <summary>true mientras el reproductor web (Spotify/YouTube) está cargado.</summary>
    [ObservableProperty] private bool embedLoaded;

    /// <summary>true cuando el usuario ya ha iniciado sesión en Spotify en esta sesión de la app.</summary>
    [ObservableProperty] private bool spotifyLoggedIn;

    /// <summary>Canción que suena ahora en la radio (si la emisora la envía).</summary>
    [ObservableProperty] private NowPlayingInfo? nowPlaying;

    /// <summary>Hora a la que se apagará la música (temporizador), o null.</summary>
    [ObservableProperty] private DateTime? sleepAt;

    partial void OnSourceChanged(PlaybackSource value) => RaiseDerived();
    partial void OnCurrentStationChanged(Station? value) => RaiseDerived();
    partial void OnCurrentSpotifyChanged(SpotifyStationDto? value) => RaiseDerived();
    partial void OnCurrentYouTubeChanged(YouTubeStationDto? value) => RaiseDerived();
    partial void OnStateChanged(AudioPlayerState value)
    {
        RaiseDerived();
        // La canción se consulta solo mientras la radio suena.
        if (value == AudioPlayerState.Playing && IsRadio) StartNowPlaying();
        else if (value == AudioPlayerState.Stopped) StopNowPlaying(clear: false);
    }
    partial void OnErrorMessageChanged(string? value) => RaiseDerived();
    partial void OnEmbedLoadedChanged(bool value) => RaiseDerived();
    partial void OnNowPlayingChanged(NowPlayingInfo? value) => RaiseDerived();
    partial void OnSleepAtChanged(DateTime? value) => RaiseDerived();
    partial void OnVolumeChanged(double value) => _audio.SetVolume(value);

    public bool HasMedia => Source != PlaybackSource.None;
    public bool IsRadio => Source == PlaybackSource.Radio;
    public bool IsSpotify => Source == PlaybackSource.Spotify;
    public bool IsYouTube => Source == PlaybackSource.YouTube;
    /// <summary>Spotify o YouTube: se reproduce en el WebView.</summary>
    public bool IsEmbed => IsSpotify || IsYouTube;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>Sonando o intentando sonar.</summary>
    public bool IsActive => IsEmbed ? EmbedLoaded : IsRadio && State != AudioPlayerState.Stopped;
    public bool IsLoading => IsRadio && State is AudioPlayerState.Loading or AudioPlayerState.Buffering;
    public bool IsLive => IsRadio && State == AudioPlayerState.Playing;
    public bool ShowPlayGlyph => !IsLoading;

    public string NowTitle => Source switch
    {
        PlaybackSource.Spotify => CurrentSpotify?.Name ?? "",
        PlaybackSource.YouTube => CurrentYouTube?.Name ?? "",
        _ => CurrentStation?.Name ?? ""
    };

    public string NowSubtitle => Source switch
    {
        PlaybackSource.Spotify => CurrentSpotify?.KindLabel ?? "",
        PlaybackSource.YouTube => CurrentYouTube?.KindLabel ?? "",
        _ => CurrentStation?.Subtitle ?? ""
    };

    public string NowImage => Source switch
    {
        PlaybackSource.Spotify => CurrentSpotify?.Image ?? "radio_placeholder.png",
        PlaybackSource.YouTube => CurrentYouTube?.Image ?? "radio_placeholder.png",
        _ => CurrentStation?.Logo ?? "radio_placeholder.png"
    };

    public string? NowQuality => IsRadio ? CurrentStation?.Quality : null;
    public bool HasQuality => !string.IsNullOrWhiteSpace(NowQuality);

    public string SourceBadge => Source switch
    {
        PlaybackSource.Spotify => "SPOTIFY",
        PlaybackSource.YouTube => "YOUTUBE",
        _ => "RADIO EN DIRECTO"
    };

    public string PlayGlyph => IsActive ? Icons.Pause : Icons.Play;

    public bool HasNowPlaying => IsRadio && NowPlaying is { Available: true };
    public string NowPlayingSong => NowPlaying?.Song ?? NowPlaying?.Title ?? "";
    public string NowPlayingArtist => NowPlaying?.Artist ?? "";
    public bool HasNowPlayingArtist => !string.IsNullOrWhiteSpace(NowPlaying?.Artist);

    public bool HasSleepTimer => SleepAt is not null;
    public string SleepText => SleepAt is null ? "" : $"Se apagará a las {SleepAt:HH:mm}";

    public string StatusText => Source switch
    {
        PlaybackSource.Spotify => EmbedLoaded ? "Pulsa ▶ en el reproductor de Spotify" : "Detenido",
        PlaybackSource.YouTube => EmbedLoaded ? "Elige un vídeo y pulsa ▶ en YouTube" : "Detenido",
        PlaybackSource.Radio => State switch
        {
            AudioPlayerState.Loading => "Conectando…",
            AudioPlayerState.Buffering => "Cargando…",
            AudioPlayerState.Playing => "En directo",
            _ => HasError ? "Error de reproducción" : "Detenido"
        },
        _ => ""
    };

    /// <summary>Texto corto para el mini reproductor: la canción si la hay.</summary>
    public string MiniStatusText => Source switch
    {
        PlaybackSource.Spotify => EmbedLoaded ? "Spotify" : "Spotify · detenido",
        PlaybackSource.YouTube => EmbedLoaded ? "YouTube" : "YouTube · detenido",
        PlaybackSource.Radio when HasNowPlaying && IsLive => NowPlaying!.Title ?? StatusText,
        PlaybackSource.Radio => StatusText,
        _ => ""
    };

    private void RaiseDerived()
    {
        foreach (var name in new[]
                 {
                     nameof(HasMedia), nameof(IsRadio), nameof(IsSpotify), nameof(IsYouTube), nameof(IsEmbed),
                     nameof(HasError), nameof(IsActive), nameof(IsLoading), nameof(IsLive), nameof(ShowPlayGlyph),
                     nameof(NowTitle), nameof(NowSubtitle), nameof(NowImage), nameof(NowQuality), nameof(HasQuality),
                     nameof(SourceBadge), nameof(PlayGlyph), nameof(StatusText), nameof(MiniStatusText),
                     nameof(HasNowPlaying), nameof(NowPlayingSong), nameof(NowPlayingArtist), nameof(HasNowPlayingArtist),
                     nameof(HasSleepTimer), nameof(SleepText)
                 })
            OnPropertyChanged(name);
    }

    // ================================================================== radio

    /// <summary>Selecciona una emisora de radio y empieza a sonar (para Spotify/YouTube si sonaban).</summary>
    [RelayCommand]
    public void Play(Station? station)
    {
        if (station is null) return;
        if (IsRadio && CurrentStation?.Id == station.Id && IsActive) return; // ya está sonando

        UnloadEmbed();
        StopNowPlaying(clear: true);

        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        station.IsCurrent = true;
        station.IsFavorite = _favorites.IsFavorite(station.Id);
        CurrentStation = station;
        CurrentSpotify = null;
        CurrentYouTube = null;
        Source = PlaybackSource.Radio;
        ErrorMessage = null;

        _audio.SetMetadata(station.Name, station.Subtitle, station.FaviconUrl);
        _audio.Play(station.StreamUrl);

        _ = _history.RecordAsync(new RecordPlayRequest(
            "radio", station.Id, station.Name, station.Subtitle, station.FaviconUrl, station.StreamUrl));
    }

    // ================================================================== Spotify / YouTube

    /// <summary>Reproduce una emisora Spotify en la pestaña Reproductor (y para la radio).</summary>
    [RelayCommand]
    public async Task PlaySpotifyAsync(SpotifyStationDto? station)
    {
        if (station is null) return;
        PrepareEmbed();
        CurrentSpotify = station;
        Source = PlaybackSource.Spotify;
        LoadEmbed(station.EmbedUrl);

        _ = _history.RecordAsync(new RecordPlayRequest(
            "spotify", $"{station.Kind}/{station.SpotifyId}", station.Name, station.KindLabel, station.ImageUrl, station.EmbedUrl));

        await GoToPlayerAsync();
    }

    /// <summary>Reproduce una emisora YouTube en la pestaña Reproductor (y para la radio).</summary>
    [RelayCommand]
    public async Task PlayYouTubeAsync(YouTubeStationDto? station)
    {
        if (station is null) return;
        PrepareEmbed();
        CurrentYouTube = station;
        Source = PlaybackSource.YouTube;
        LoadEmbed(station.PlayUrl);

        _ = _history.RecordAsync(new RecordPlayRequest(
            "youtube", $"{station.Kind}/{station.YouTubeId}", station.Name, station.KindLabel, station.ImageUrl, station.PlayUrl));

        await GoToPlayerAsync();
    }

    private void PrepareEmbed()
    {
        _audio.Stop();
        StopNowPlaying(clear: true);
        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        CurrentStation = null;
        CurrentSpotify = null;
        CurrentYouTube = null;
        ErrorMessage = null;
    }

    /// <summary>Abre la pantalla de inicio de sesión de Spotify.</summary>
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
        if (reload && IsSpotify && CurrentSpotify is not null) LoadEmbed(CurrentSpotify.EmbedUrl);
    }

    [RelayCommand]
    private void ReloadEmbed()
    {
        if (IsSpotify && CurrentSpotify is not null) LoadEmbed(CurrentSpotify.EmbedUrl);
        else if (IsYouTube && CurrentYouTube is not null) LoadEmbed(CurrentYouTube.PlayUrl);
    }

    private void LoadEmbed(string url)
    {
        EmbedSource = new UrlWebViewSource { Url = url };
        EmbedLoaded = true;
    }

    /// <summary>Vacía el reproductor web: así deja de sonar seguro.</summary>
    private void UnloadEmbed()
    {
        if (!EmbedLoaded) return;
        EmbedSource = new UrlWebViewSource { Url = BlankPage };
        EmbedLoaded = false;
    }

    // ================================================================== historial

    /// <summary>Vuelve a reproducir algo del historial (radio, Spotify o YouTube).</summary>
    [RelayCommand]
    public async Task PlayHistoryAsync(HistoryEntryDto? entry)
    {
        if (entry is null) return;
        var parts = entry.ItemId.Split('/', 2);

        if (entry.IsSpotify && parts.Length == 2)
        {
            await PlaySpotifyAsync(new SpotifyStationDto(0, parts[0], parts[1], entry.Name, entry.ImageUrl,
                entry.PlayUrl, $"https://open.spotify.com/{parts[0]}/{parts[1]}", entry.FirstPlayedAt));
        }
        else if (entry.IsYouTube && parts.Length == 2)
        {
            var open = parts[0] == "playlist"
                ? $"https://www.youtube.com/playlist?list={parts[1]}"
                : $"https://www.youtube.com/watch?v={parts[1]}";
            await PlayYouTubeAsync(new YouTubeStationDto(0, parts[0], parts[1], entry.Name, entry.ImageUrl,
                entry.PlayUrl, open, entry.FirstPlayedAt));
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

    // ================================================================== canción sonando

    private void StartNowPlaying()
    {
        if (_nowPlayingCts is not null || CurrentStation is null) return;
        var cts = _nowPlayingCts = new CancellationTokenSource();
        _ = PollNowPlayingAsync(CurrentStation, cts.Token);
    }

    private void StopNowPlaying(bool clear)
    {
        _nowPlayingCts?.Cancel();
        _nowPlayingCts = null;
        if (clear) NowPlaying = null;
    }

    private async Task PollNowPlayingAsync(Station station, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var info = await _stations.GetNowPlayingAsync(station.StreamUrl, ct);
                    if (ct.IsCancellationRequested || !ReferenceEquals(CurrentStation, station)) return;

                    var changed = info.Title != NowPlaying?.Title;
                    NowPlaying = info;
                    if (changed)
                    {
                        if (info.Available)
                            _audio.SetMetadata(info.Song ?? info.Title ?? station.Name, info.Artist ?? station.Name, station.FaviconUrl);
                        else
                            _audio.SetMetadata(station.Name, station.Subtitle, station.FaviconUrl);
                    }
                }
                catch (ApiException) { /* sin datos de canción: no pasa nada */ }

                await Task.Delay(NowPlayingInterval, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Helpers.CrashLog.Write("PlayerViewModel.NowPlaying", ex); }
    }

    [RelayCommand]
    private Task SearchSongOnSpotifyAsync() =>
        _spotify.OpenSearchAsync(NowPlaying?.Title ?? NowTitle);

    [RelayCommand]
    private async Task SearchSongOnYouTubeAsync()
    {
        var q = Uri.EscapeDataString(NowPlaying?.Title ?? NowTitle);
        try { await Launcher.Default.OpenAsync(new Uri($"https://www.youtube.com/results?search_query={q}")); }
        catch { await Shell.Current.DisplayAlertAsync("YouTube", "No se pudo abrir YouTube.", "Aceptar"); }
    }

    // ================================================================== temporizador de apagado

    [RelayCommand]
    private async Task SleepTimerAsync()
    {
        var options = new[] { "15 minutos", "30 minutos", "45 minutos", "1 hora", "2 horas" };
        var off = HasSleepTimer ? "Desactivar temporizador" : null;
        var choice = await Shell.Current.DisplayActionSheetAsync(
            HasSleepTimer ? SleepText : "Apagar la música dentro de…", "Cerrar", off, options);

        if (choice is null || choice == "Cerrar") return;
        if (choice == off)
        {
            CancelSleepTimer();
            return;
        }

        var minutes = choice switch
        {
            "15 minutos" => 15,
            "30 minutos" => 30,
            "45 minutos" => 45,
            "1 hora" => 60,
            _ => 120
        };
        StartSleepTimer(TimeSpan.FromMinutes(minutes));
    }

    private void StartSleepTimer(TimeSpan after)
    {
        CancelSleepTimer();
        var cts = _sleepCts = new CancellationTokenSource();
        SleepAt = DateTime.Now.Add(after);
        _ = RunSleepTimerAsync(after, cts.Token);
    }

    private async Task RunSleepTimerAsync(TimeSpan after, CancellationToken ct)
    {
        try
        {
            await Task.Delay(after, ct);
            MainThread.BeginInvokeOnMainThread(() =>
            {
                Stop();
                SleepAt = null;
                _sleepCts = null;
            });
        }
        catch (OperationCanceledException) { }
    }

    [RelayCommand]
    private void CancelSleepTimer()
    {
        _sleepCts?.Cancel();
        _sleepCts = null;
        SleepAt = null;
    }

    // ================================================================== controles comunes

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

            case PlaybackSource.Spotify or PlaybackSource.YouTube:
                if (EmbedLoaded) UnloadEmbed();
                else ReloadEmbed();
                break;
        }
    }

    /// <summary>Para todo lo que esté sonando.</summary>
    [RelayCommand]
    public void Stop()
    {
        _audio.Stop();
        UnloadEmbed();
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

    /// <summary>Abre lo que suena en su app: Spotify, YouTube o la web de la emisora.</summary>
    [RelayCommand]
    private async Task OpenExternalAsync()
    {
        bool ok;
        try
        {
            switch (Source)
            {
                case PlaybackSource.Spotify when CurrentSpotify is not null:
                    ok = await _spotify.OpenAsync(CurrentSpotify.Kind, CurrentSpotify.SpotifyId, CurrentSpotify.OpenUrl);
                    break;
                case PlaybackSource.YouTube when CurrentYouTube is not null:
                    ok = await Launcher.Default.OpenAsync(new Uri(CurrentYouTube.OpenUrl));
                    break;
                default:
                    // Solo enlaces web: nunca esquemas como file:, intent: o javascript: que vengan del catálogo.
                    if (Helpers.WebNavigationGuard.IsWebUrl(CurrentStation?.Homepage, out var home))
                        ok = await Launcher.Default.OpenAsync(home);
                    else
                        ok = await _spotify.OpenSearchAsync(CurrentStation?.Name ?? SpotifyService.RapSearch);
                    break;
            }
        }
        catch
        {
            ok = false;
        }

        if (!ok) await Shell.Current.DisplayAlertAsync("RadioFreeDAM", "No se pudo abrir el enlace.", "Aceptar");
    }

    [RelayCommand]
    private Task OpenInSpotifyAsync() => _spotify.OpenSearchAsync(CurrentStation?.Name ?? SpotifyService.RapSearch);

    /// <summary>Comparte lo que estás escuchando.</summary>
    [RelayCommand]
    private async Task ShareAsync()
    {
        if (!HasMedia) return;

        var text = HasNowPlaying
            ? $"Estoy escuchando «{NowPlaying!.Title}» en {NowTitle} con RadioFreeDAM"
            : $"Estoy escuchando {NowTitle} en RadioFreeDAM";

        var link = Source switch
        {
            PlaybackSource.Spotify => CurrentSpotify?.OpenUrl,
            PlaybackSource.YouTube => CurrentYouTube?.OpenUrl,
            _ => CurrentStation?.Homepage ?? CurrentStation?.StreamUrl
        };

        try
        {
            await Share.Default.RequestAsync(new ShareTextRequest
            {
                Title = "Compartir emisora",
                Text = text,
                Uri = link
            });
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("PlayerViewModel.Share", ex);
        }
    }

    [RelayCommand]
    private async Task GoToPlayerAsync()
    {
        try { await Shell.Current.GoToAsync("//main/player"); }
        catch (Exception ex) { Helpers.CrashLog.Write("PlayerViewModel.GoToPlayer", ex); }
    }

    /// <summary>Al cerrar sesión se para todo y se olvida lo que sonaba.</summary>
    public void Reset()
    {
        Stop();
        CancelSleepTimer();
        StopNowPlaying(clear: true);
        if (CurrentStation is not null) CurrentStation.IsCurrent = false;
        CurrentStation = null;
        CurrentSpotify = null;
        CurrentYouTube = null;
        Source = PlaybackSource.None;
        ErrorMessage = null;
    }
}
