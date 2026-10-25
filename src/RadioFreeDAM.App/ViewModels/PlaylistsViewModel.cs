using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>
/// Pestaña Playlists: emisoras creadas a partir de links de Spotify o YouTube.
/// Se pega cualquier link y la app detecta automáticamente de dónde es.
/// </summary>
public partial class PlaylistsViewModel(
    SpotifyStationsService spotify,
    YouTubeStationsService youTube,
    PlayerViewModel player) : BaseViewModel
{
    private readonly List<PlaylistItem> _all = new();

    public PlayerViewModel Player { get; } = player;
    public ObservableCollection<PlaylistItem> Items { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    [NotifyPropertyChangedFor(nameof(DetectedProvider))]
    private string linkText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private bool isAdding;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAddMessage))]
    private string? addMessage;

    [ObservableProperty] private bool addOk;
    [ObservableProperty] private bool isRefreshing;
    [ObservableProperty] private bool isEmpty;

    /// <summary>"all", "spotify" o "youtube".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll), nameof(IsFilterSpotify), nameof(IsFilterYouTube))]
    private string filter = "all";

    public bool HasAddMessage => !string.IsNullOrEmpty(AddMessage);
    public bool IsFilterAll => Filter == "all";
    public bool IsFilterSpotify => Filter == "spotify";
    public bool IsFilterYouTube => Filter == "youtube";

    public string CountText => _all.Count == 1 ? "1 emisora" : $"{_all.Count} emisoras";

    /// <summary>Qué servicio se ha detectado en el link pegado.</summary>
    public string DetectedProvider => string.IsNullOrWhiteSpace(LinkText)
        ? "Spotify o YouTube"
        : YouTubeStationsService.IsYouTubeLink(LinkText) ? "YouTube" : "Spotify";

    partial void OnFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = _all.Count == 0 && !IsRefreshing;
        ErrorMessage = null;
        try
        {
            var spotifyTask = spotify.GetAsync();
            var youTubeTask = youTube.GetAsync();
            await Task.WhenAll(spotifyTask, youTubeTask);

            _all.Clear();
            _all.AddRange(spotifyTask.Result.Select(s => PlaylistItem.From(s)));
            _all.AddRange(youTubeTask.Result.Select(y => PlaylistItem.From(y)));
            _all.Sort((a, b) => b.CreatedAt.CompareTo(a.CreatedAt));
            ApplyFilter();
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private void SetFilter(string value) => Filter = value;

    private void ApplyFilter()
    {
        Items.Clear();
        foreach (var item in _all.Where(i => Filter == "all" || i.Provider == Filter)) Items.Add(item);
        IsEmpty = Items.Count == 0 && !HasError;
        OnPropertyChanged(nameof(CountText));
    }

    private bool CanAdd() => !string.IsNullOrWhiteSpace(LinkText) && !IsAdding;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        IsAdding = true;
        AddMessage = null;
        try
        {
            PlaylistItem created = YouTubeStationsService.IsYouTubeLink(LinkText)
                ? PlaylistItem.From(await youTube.AddAsync(LinkText))
                : PlaylistItem.From(await spotify.AddAsync(LinkText));

            _all.Insert(0, created);
            if (Filter != "all" && Filter != created.Provider) Filter = "all";
            else ApplyFilter();

            LinkText = string.Empty;
            AddOk = true;
            AddMessage = $"«{created.Name}» añadida a tus emisoras de {created.ProviderLabel}.";
        }
        catch (ApiException ex)
        {
            AddOk = false;
            AddMessage = ex.Message;
        }
        finally
        {
            IsAdding = false;
        }
    }

    [RelayCommand]
    private async Task PasteAsync()
    {
        try
        {
            if (Clipboard.Default.HasText)
                LinkText = (await Clipboard.Default.GetTextAsync())?.Trim() ?? string.Empty;
        }
        catch { /* portapapeles no disponible */ }
    }

    /// <summary>Se reproduce en la pestaña Reproductor (y la radio se para).</summary>
    [RelayCommand]
    private Task PlayAsync(PlaylistItem item) => item.IsSpotify
        ? Player.PlaySpotifyAsync(item.Spotify)
        : Player.PlayYouTubeAsync(item.YouTube);

    [RelayCommand]
    private async Task RemoveAsync(PlaylistItem item)
    {
        if (!await ConfirmAsync("Quitar emisora", $"¿Quitar «{item.Name}» de tus emisoras?", "Quitar", "Cancelar")) return;
        try
        {
            if (item.IsSpotify) await spotify.RemoveAsync(item.Spotify!.Id);
            else await youTube.RemoveAsync(item.YouTube!.Id);
        }
        catch (ApiException ex) when (!ex.IsNotFound)
        {
            await AlertAsync("Playlists", ex.Message);
            return;
        }
        _all.Remove(item);
        ApplyFilter();
    }

    /// <summary>Inicia sesión en Spotify (canciones completas y tus playlists en el reproductor).</summary>
    [RelayCommand]
    private async Task SpotifyLoginAsync()
    {
        try
        {
            await Shell.Current.GoToAsync("spotifylogin");
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("PlaylistsViewModel.SpotifyLogin", ex);
            await AlertAsync("Spotify", "No se pudo abrir el inicio de sesión de Spotify.");
        }
    }
}
