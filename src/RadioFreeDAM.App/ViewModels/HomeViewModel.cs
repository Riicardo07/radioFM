using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Inicio: saludo, escuchado recientemente, búsqueda, géneros (incluye Rap) y catálogo.</summary>
public partial class HomeViewModel : BaseViewModel
{
    private readonly StationService _stations;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;
    private readonly HistoryService _history;
    private readonly SessionService _session;
    private readonly LocationService _location;
    private readonly ServerStatus _status;
    private readonly ConnectionMonitor _monitor;
    private bool _nearbyAsked;
    private CancellationTokenSource? _searchCts;
    private bool _loadedOnce;
    private bool _suppressGenreReload;

    public HomeViewModel(
        StationService stations,
        FavoritesService favorites,
        SpotifyService spotify,
        HistoryService history,
        SessionService session,
        LocationService location,
        PlayerViewModel player,
        ServerStatus status,
        ConnectionMonitor monitor)
    {
        _status = status;
        _monitor = monitor;
        _stations = stations;
        _favorites = favorites;
        _spotify = spotify;
        _history = history;
        _session = session;
        _location = location;
        Player = player;
        Title = "Inicio";

        _favorites.FavoritesChanged += (_, _) => SyncFlags();
        _history.HistoryChanged += (_, _) => MainThread.BeginInvokeOnMainThread(RebuildRecent);
        Player.PropertyChanged += OnPlayerChanged;
        _status.Changed += (_, online) =>
        {
            OnPropertyChanged(nameof(OfflineNotice));
            OnPropertyChanged(nameof(HasOfflineNotice));
            // Al volver la conexión se recarga el catálogo en directo.
            if (online && _catalogSource != CatalogSource.Live && _loadedOnce) _ = LoadAsync();
        };
    }

    // ---- Aviso de "sin conexión"
    private CatalogSource _catalogSource = CatalogSource.Live;

    public string? OfflineNotice => _catalogSource switch
    {
        CatalogSource.Saved => "Sin conexión con el servidor · emisoras guardadas en tu dispositivo.",
        CatalogSource.Direct => "Servidor no disponible · catálogo directo de Radio Browser.",
        CatalogSource.Backup => "Sin conexión · emisoras de reserva incluidas en la app.",
        _ => _status.IsOffline ? "Sin conexión con el servidor · los cambios se enviarán al volver." : null
    };

    public bool HasOfflineNotice => OfflineNotice is not null;

    [ObservableProperty] private bool isRetrying;

    [RelayCommand]
    private async Task RetryConnectionAsync()
    {
        if (IsRetrying) return;
        IsRetrying = true;
        try
        {
            if (await _monitor.CheckNowAsync()) await LoadAsync();
            else await AlertAsync("Sin conexión", "El servidor sigue sin responder. Mientras tanto puedes seguir escuchando la radio.");
        }
        finally
        {
            IsRetrying = false;
        }
    }

    public PlayerViewModel Player { get; }

    public ObservableCollection<Station> Stations { get; } = new();
    public ObservableCollection<GenreChip> Genres { get; } = new();
    public ObservableCollection<HistoryEntryDto> Recent { get; } = new();
    public ObservableCollection<RankedStation> Nearby { get; } = new();

    // ---- Continuar escuchando
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContinue))]
    private HistoryEntryDto? continueEntry;

    public bool ShowContinue => ContinueEntry is not null && !Player.HasMedia;

    // ---- Lo más escuchado cerca
    [ObservableProperty] private string nearbyTitle = "Lo más escuchado cerca de ti";
    [ObservableProperty] private string nearbySubtitle = "Según las escuchas de las últimas 24 horas";
    [ObservableProperty] private bool isNearbyLoading;
    [ObservableProperty] private bool hasNearby;
    [ObservableProperty] private string? nearbyError;
    [ObservableProperty] private bool showNearbyPrompt;

    [ObservableProperty] private string searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRapGenre), nameof(SectionTitle))]
    private Genre? selectedGenre;

    [ObservableProperty] private bool isRefreshing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    private bool isEmpty;

    [ObservableProperty] private bool hasRecent;

    public bool IsRapGenre => SelectedGenre?.Id is "rap" or "trap";

    public string Greeting
    {
        get
        {
            var h = DateTime.Now.Hour;
            var saludo = h < 6 ? "Buenas noches" : h < 14 ? "Buenos días" : h < 21 ? "Buenas tardes" : "Buenas noches";
            var name = _session.User?.DisplayName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrEmpty(name) ? saludo : $"{saludo}, {name}";
        }
    }

    public string Initial
    {
        get
        {
            var n = _session.User?.DisplayName;
            return string.IsNullOrWhiteSpace(n) ? "?" : n.Trim()[..1].ToUpperInvariant();
        }
    }

    public string SectionTitle => string.IsNullOrWhiteSpace(SearchText)
        ? (SelectedGenre is null || SelectedGenre.Id == "all" ? "Más escuchadas" : SelectedGenre.Name)
        : "Resultados";

    public string EmptyText => string.IsNullOrWhiteSpace(SearchText)
        ? "No hay emisoras en este género ahora mismo."
        : $"No hay resultados para «{SearchText.Trim()}».";

    /// <summary>Al aparecer: la primera vez carga géneros, emisoras e historial.</summary>
    [RelayCommand]
    private async Task AppearingAsync()
    {
        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(Initial));
        RebuildRecent();          // refresca los "Hace X min" al momento
        _ = LoadHistoryAsync();   // y trae el historial actualizado de la API

        if (_loadedOnce)
        {
            SyncFlags();
            return;
        }
        _loadedOnce = true;

        var genres = await _stations.GetGenresAsync();
        Genres.Clear();
        foreach (var g in genres) Genres.Add(new GenreChip(g));

        _suppressGenreReload = true;
        SelectedGenre = Genres.FirstOrDefault()?.Genre;
        _suppressGenreReload = false;

        await LoadAsync();
        await InitNearbyAsync();
    }

    // =========================================================== lo más escuchado cerca

    /// <summary>
    /// La primera vez pregunta si puede usar la ubicación; después recuerda la respuesta.
    /// </summary>
    private async Task InitNearbyAsync()
    {
        switch (_location.Mode)
        {
            case LocationMode.Precise:
            case LocationMode.Approximate:
                await LoadNearbyAsync();
                break;

            case LocationMode.Off:
                ShowNearbyPrompt = true;
                break;

            default:
                if (_nearbyAsked) return;
                _nearbyAsked = true;
                var allow = await ConfirmAsync(
                    "Lo más escuchado en tu ciudad",
                    "¿Quieres que RadioFreeDAM use tu ubicación para recomendarte las emisoras que más se escuchan ahora cerca de ti?\n\nSolo se usa para esto y puedes cambiarlo cuando quieras.",
                    "Permitir", "Ahora no");
                if (allow)
                {
                    _location.Mode = LocationMode.Precise;
                    await LoadNearbyAsync();
                }
                else
                {
                    _location.Mode = LocationMode.Off;
                    ShowNearbyPrompt = true;
                }
                break;
        }
    }

    [RelayCommand]
    private async Task EnableLocationAsync()
    {
        _location.Mode = LocationMode.Precise;
        await LoadNearbyAsync();
    }

    [RelayCommand]
    private async Task UseApproximateLocationAsync()
    {
        _location.Mode = LocationMode.Approximate;
        await LoadNearbyAsync();
    }

    [RelayCommand]
    private Task RefreshNearbyAsync() => LoadNearbyAsync();

    private async Task LoadNearbyAsync()
    {
        if (IsNearbyLoading) return;
        ShowNearbyPrompt = false;
        NearbyError = null;
        IsNearbyLoading = true;
        try
        {
            double? lat = null, lon = null;
            var precise = false;
            if (_location.Mode == LocationMode.Precise)
            {
                var loc = await _location.TryGetLocationAsync();
                if (loc is not null)
                {
                    lat = loc.Latitude;
                    lon = loc.Longitude;
                    precise = true;
                }
            }

            var result = await _stations.GetNearbyAsync(lat, lon);

            Nearby.Clear();
            var rank = 1;
            foreach (var dto in result.Stations)
            {
                var station = StationService.ToStation(dto);
                station.IsFavorite = _favorites.IsFavorite(station.Id);
                Nearby.Add(new RankedStation(rank++, station));
            }

            NearbyTitle = result.Title;
            var where = precise ? "tu ubicación" : "tu conexión (ubicación aproximada)";
            NearbySubtitle = result.IsLocal
                ? $"Ahora mismo · según {where}"
                : $"Hay pocas emisoras cerca: lo más escuchado del país · según {where}";
            HasNearby = Nearby.Count > 0;
            if (!HasNearby) NearbyError = "No hemos encontrado emisoras cerca de ti.";
        }
        catch (ApiException ex)
        {
            NearbyError = ex.Message;
            HasNearby = Nearby.Count > 0;
        }
        finally
        {
            IsNearbyLoading = false;
        }
    }

    [RelayCommand]
    private void PlayNearby(RankedStation item) => Player.Play(item.Station);

    [RelayCommand]
    private Task ContinueListeningAsync() =>
        ContinueEntry is null ? Task.CompletedTask : Player.PlayHistoryAsync(ContinueEntry);

    private async Task LoadHistoryAsync()
    {
        try { await _history.LoadAsync(); }
        catch (ApiException) { /* la sección de recientes simplemente no aparece */ }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();

        IsBusy = Stations.Count == 0;
        ErrorMessage = null;
        try
        {
            var result = await _stations.GetStationsAsync(SearchText, SelectedGenre?.Id, cts.Token);
            if (cts.IsCancellationRequested) return;

            _catalogSource = result.Source;
            OnPropertyChanged(nameof(OfflineNotice));
            OnPropertyChanged(nameof(HasOfflineNotice));

            Stations.Clear();
            foreach (var s in result.Stations) Stations.Add(s);
            SyncFlags();
            IsEmpty = Stations.Count == 0;
        }
        catch (OperationCanceledException) { /* llegó una búsqueda más nueva */ }
        catch (ApiException ex)
        {
            if (cts.IsCancellationRequested) return;
            Stations.Clear();
            IsEmpty = false;
            ErrorMessage = ex.Message;
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                IsBusy = false;
                IsRefreshing = false;
            }
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsRefreshing = true;
        _ = LoadHistoryAsync();
        await LoadAsync();
    }

    /// <summary>Búsqueda mientras se escribe, con una pequeña espera para no saturar la API.</summary>
    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(SectionTitle));
        _ = DebouncedSearchAsync();
    }

    private async Task DebouncedSearchAsync()
    {
        var text = SearchText;
        await Task.Delay(450);
        if (text == SearchText) await LoadAsync();
    }

    partial void OnSelectedGenreChanged(Genre? value)
    {
        foreach (var chip in Genres) chip.IsSelected = chip.Genre.Id == value?.Id;
        if (value is not null && !_suppressGenreReload) _ = LoadAsync();
    }

    [RelayCommand]
    private void SelectGenre(GenreChip chip)
    {
        if (SelectedGenre?.Id != chip.Genre.Id) SelectedGenre = chip.Genre;
    }

    [RelayCommand]
    private void Play(Station station) => Player.Play(station);

    [RelayCommand]
    private Task PlayRecentAsync(HistoryEntryDto entry) => Player.PlayHistoryAsync(entry);

    [RelayCommand]
    private Task GoToHistoryAsync() => Shell.Current.GoToAsync("history");

    [RelayCommand]
    private Task GoToProfileAsync() => Shell.Current.GoToAsync("//main/profile");

    [RelayCommand]
    private async Task ToggleFavoriteAsync(Station station)
    {
        try
        {
            await _favorites.ToggleAsync(station);
        }
        catch (ApiException ex)
        {
            await AlertAsync("Favoritas", ex.Message);
        }
    }

    [RelayCommand]
    private async Task OpenSpotifyRapAsync()
    {
        if (!await _spotify.OpenSearchAsync(SpotifyService.RapSearch))
            await AlertAsync("Spotify", "No se pudo abrir Spotify.");
    }

    private void RebuildRecent()
    {
        Recent.Clear();
        foreach (var h in _history.Items.Take(12)) Recent.Add(h);
        HasRecent = Recent.Count > 0;
        ContinueEntry = Recent.FirstOrDefault();
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.CurrentStation) or nameof(PlayerViewModel.Source)) SyncFlags();
        if (e.PropertyName == nameof(PlayerViewModel.HasMedia)) OnPropertyChanged(nameof(ShowContinue));
    }

    /// <summary>Corazones y emisora "sonando" coherentes con el resto de la app.</summary>
    private void SyncFlags()
    {
        var currentId = Player.IsRadio ? Player.CurrentStation?.Id : null;
        foreach (var s in Stations)
        {
            s.IsFavorite = _favorites.IsFavorite(s.Id);
            s.IsCurrent = s.Id == currentId;
        }
    }
}
