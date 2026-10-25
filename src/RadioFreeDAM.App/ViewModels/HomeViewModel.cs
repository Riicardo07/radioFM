using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Inicio: saludo, escuchado recientemente, búsqueda, géneros (incluye Rap) y catálogo.</summary>
public partial class HomeViewModel : BaseViewModel
{
    private readonly StationService _stations;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;
    private readonly HistoryService _history;
    private readonly SessionService _session;
    private CancellationTokenSource? _searchCts;
    private bool _loadedOnce;
    private bool _suppressGenreReload;

    public HomeViewModel(
        StationService stations,
        FavoritesService favorites,
        SpotifyService spotify,
        HistoryService history,
        SessionService session,
        PlayerViewModel player)
    {
        _stations = stations;
        _favorites = favorites;
        _spotify = spotify;
        _history = history;
        _session = session;
        Player = player;
        Title = "Inicio";

        _favorites.FavoritesChanged += (_, _) => SyncFlags();
        _history.HistoryChanged += (_, _) => MainThread.BeginInvokeOnMainThread(RebuildRecent);
        Player.PropertyChanged += OnPlayerChanged;
    }

    public PlayerViewModel Player { get; }

    public ObservableCollection<Station> Stations { get; } = new();
    public ObservableCollection<GenreChip> Genres { get; } = new();
    public ObservableCollection<HistoryEntryDto> Recent { get; } = new();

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
    }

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
            var list = await _stations.GetStationsAsync(SearchText, SelectedGenre?.Id, cts.Token);
            if (cts.IsCancellationRequested) return;

            Stations.Clear();
            foreach (var s in list) Stations.Add(s);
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
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PlayerViewModel.CurrentStation) or nameof(PlayerViewModel.Source)) SyncFlags();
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
