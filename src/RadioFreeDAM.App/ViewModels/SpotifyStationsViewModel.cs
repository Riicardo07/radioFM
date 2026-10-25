using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Pestaña Spotify: crear emisoras pegando el link de una playlist o álbum.</summary>
public partial class SpotifyStationsViewModel(SpotifyStationsService service, PlayerViewModel player) : BaseViewModel
{
    public PlayerViewModel Player { get; } = player;
    public ObservableCollection<SpotifyStationDto> Stations { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string linkText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private bool isAdding;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAddMessage))]
    private string? addMessage;

    public bool HasAddMessage => !string.IsNullOrEmpty(AddMessage);
    [ObservableProperty] private bool addOk;
    [ObservableProperty] private bool isRefreshing;
    [ObservableProperty] private bool isEmpty;

    public string CountText => Stations.Count == 1 ? "1 emisora" : $"{Stations.Count} emisoras";

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = Stations.Count == 0 && !IsRefreshing;
        ErrorMessage = null;
        try
        {
            var list = await service.GetAsync();
            Stations.Clear();
            foreach (var s in list) Stations.Add(s);
            IsEmpty = Stations.Count == 0;
            OnPropertyChanged(nameof(CountText));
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

    private bool CanAdd() => !string.IsNullOrWhiteSpace(LinkText) && !IsAdding;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        IsAdding = true;
        AddMessage = null;
        try
        {
            var created = await service.AddAsync(LinkText);
            Stations.Insert(0, created);
            IsEmpty = false;
            LinkText = string.Empty;
            AddOk = true;
            AddMessage = $"«{created.Name}» añadida a tus emisoras.";
            OnPropertyChanged(nameof(CountText));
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

    /// <summary>Inicia sesión en Spotify (canciones completas y tus playlists en el reproductor).</summary>
    [RelayCommand]
    private async Task LoginAsync()
    {
        try
        {
            await Shell.Current.GoToAsync("spotifylogin");
        }
        catch (Exception ex)
        {
            Helpers.CrashLog.Write("SpotifyStationsViewModel.Login", ex);
            await AlertAsync("Spotify", "No se pudo abrir el inicio de sesión de Spotify.");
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
    private Task PlayAsync(SpotifyStationDto station) => Player.PlaySpotifyAsync(station);

    [RelayCommand]
    private async Task RemoveAsync(SpotifyStationDto station)
    {
        if (!await ConfirmAsync("Quitar emisora", $"¿Quitar «{station.Name}» de tus emisoras?", "Quitar", "Cancelar")) return;
        try
        {
            await service.RemoveAsync(station.Id);
        }
        catch (ApiException ex) when (!ex.IsNotFound)
        {
            await AlertAsync("Spotify", ex.Message);
            return;
        }
        Stations.Remove(station);
        IsEmpty = Stations.Count == 0;
        OnPropertyChanged(nameof(CountText));
    }
}
