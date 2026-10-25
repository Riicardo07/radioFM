using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Pantalla Inicio: catálogo, búsqueda por nombre y filtro por género (incluye Rap).</summary>
public partial class HomeViewModel : BaseViewModel
{
    private readonly StationService _stations;
    private readonly FavoritesService _favorites;
    private readonly SpotifyService _spotify;
    private CancellationTokenSource? _searchCts;
    private bool _loadedOnce;
    private bool _suppressGenreReload;

    public HomeViewModel(StationService stations, FavoritesService favorites, SpotifyService spotify, PlayerViewModel player)
    {
        _stations = stations;
        _favorites = favorites;
        _spotify = spotify;
        Player = player;
        Title = "Inicio";

        _favorites.FavoritesChanged += (_, _) => SyncFlags();
        Player.PropertyChanged += OnPlayerChanged;
    }

    public PlayerViewModel Player { get; }

    public ObservableCollection<Station> Stations { get; } = new();
    public ObservableCollection<Genre> Genres { get; } = new();

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRapGenre))]
    private Genre? selectedGenre;

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    private bool isEmpty;

    public bool IsRapGenre => SelectedGenre?.Id is "rap" or "trap";

    public string EmptyText => string.IsNullOrWhiteSpace(SearchText)
        ? "No hay emisoras en este género."
        : $"Sin resultados para «{SearchText.Trim()}».";

    /// <summary>Se llama al aparecer la pantalla: la primera vez carga géneros y emisoras.</summary>
    [RelayCommand]
    private async Task AppearingAsync()
    {
        if (_loadedOnce)
        {
            SyncFlags();
            return;
        }
        _loadedOnce = true;

        var genres = await _stations.GetGenresAsync();
        Genres.Clear();
        foreach (var g in genres) Genres.Add(g);
        // Seleccionamos "Top" sin recargar dos veces (cargamos justo después).
        _suppressGenreReload = true;
        SelectedGenre = Genres.FirstOrDefault();
        _suppressGenreReload = false;

        await LoadAsync();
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
        await LoadAsync();
    }

    /// <summary>Búsqueda mientras se escribe, con una pequeña espera para no saturar la API.</summary>
    partial void OnSearchTextChanged(string value) => _ = DebouncedSearchAsync();

    private async Task DebouncedSearchAsync()
    {
        var text = SearchText;
        await Task.Delay(450);
        if (text == SearchText) await LoadAsync();
    }

    partial void OnSelectedGenreChanged(Genre? value)
    {
        if (value is not null && !_suppressGenreReload) _ = LoadAsync();
    }

    [RelayCommand]
    private void Play(Station station) => Player.Play(station);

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

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.CurrentStation)) SyncFlags();
    }

    /// <summary>Corazones y emisora "sonando" coherentes con el resto de la app.</summary>
    private void SyncFlags()
    {
        var currentId = Player.CurrentStation?.Id;
        foreach (var s in Stations)
        {
            s.IsFavorite = _favorites.IsFavorite(s.Id);
            s.IsCurrent = s.Id == currentId;
        }
    }
}
