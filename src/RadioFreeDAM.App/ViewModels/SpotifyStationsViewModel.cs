using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Pestaña Spotify: crear emisoras pegando el link de una playlist o álbum.</summary>
public partial class SpotifyStationsViewModel(SpotifyStationsService service) : BaseViewModel
{
    public ObservableCollection<SpotifyStationDto> Stations { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string linkText = string.Empty;

    [ObservableProperty] private bool isAdding;
    [ObservableProperty] private string? addMessage;
    [ObservableProperty] private bool addOk;
    [ObservableProperty] private bool isRefreshing;
    [ObservableProperty] private bool isEmpty;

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

    private bool CanAdd() => !string.IsNullOrWhiteSpace(LinkText);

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
            AddMessage = $"✓ «{created.Name}» añadida como emisora.";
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

    [RelayCommand]
    private Task PlayAsync(SpotifyStationDto station) =>
        Shell.Current.GoToAsync("spotifyplayer", new Dictionary<string, object> { ["station"] = station });

    [RelayCommand]
    private async Task RemoveAsync(SpotifyStationDto station)
    {
        if (!await ConfirmAsync("Quitar emisora", $"¿Quitar «{station.Name}»?", "Quitar", "Cancelar")) return;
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
    }
}
