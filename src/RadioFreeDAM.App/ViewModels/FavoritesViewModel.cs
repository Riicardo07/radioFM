using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Pantalla Favoritos: consultar, reproducir y quitar favoritas del usuario.</summary>
public partial class FavoritesViewModel : BaseViewModel
{
    private readonly FavoritesService _favorites;

    public FavoritesViewModel(FavoritesService favorites, PlayerViewModel player)
    {
        _favorites = favorites;
        Player = player;
        Title = "Favoritos";

        _favorites.FavoritesChanged += (_, _) => MainThread.BeginInvokeOnMainThread(Rebuild);
        Player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlayerViewModel.CurrentStation)) SyncCurrent();
        };
    }

    public PlayerViewModel Player { get; }
    public ObservableCollection<Station> Favorites { get; } = new();

    [ObservableProperty]
    private bool isRefreshing;

    [ObservableProperty]
    private bool isEmpty;

    public string CountText => Favorites.Count == 1 ? "1 emisora guardada" : $"{Favorites.Count} emisoras guardadas";

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = Favorites.Count == 0 && !IsRefreshing;
        ErrorMessage = null;
        try
        {
            await _favorites.LoadAsync(); // dispara FavoritesChanged → Rebuild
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
    private void Play(Station station) => Player.Play(station);

    [RelayCommand]
    private async Task RemoveAsync(Station station)
    {
        if (!await ConfirmAsync("Quitar favorita", $"¿Quitar «{station.Name}» de tus favoritas?", "Quitar", "Cancelar"))
            return;
        try
        {
            await _favorites.RemoveAsync(station.Id);
        }
        catch (ApiException ex)
        {
            await AlertAsync("Favoritas", ex.Message);
        }
    }

    [RelayCommand]
    private Task GoToHomeAsync() => Shell.Current.GoToAsync("//main/home");

    private void Rebuild()
    {
        Favorites.Clear();
        foreach (var s in _favorites.Items) Favorites.Add(s);
        SyncCurrent();
        IsEmpty = Favorites.Count == 0 && !HasError;
        OnPropertyChanged(nameof(CountText));
    }

    private void SyncCurrent()
    {
        var id = Player.CurrentStation?.Id;
        foreach (var s in Favorites) s.IsCurrent = s.Id == id;
    }
}
