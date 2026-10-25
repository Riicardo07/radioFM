using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Models;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Historial: últimas emisoras escuchadas, cuándo fue la última vez y cuántas veces.</summary>
public partial class HistoryViewModel : BaseViewModel
{
    private readonly HistoryService _history;

    public HistoryViewModel(HistoryService history, PlayerViewModel player)
    {
        _history = history;
        Player = player;
        Title = "Historial";
        _history.HistoryChanged += (_, _) => MainThread.BeginInvokeOnMainThread(Rebuild);
    }

    public PlayerViewModel Player { get; }
    public ObservableCollection<HistoryEntryDto> Entries { get; } = new();

    [ObservableProperty] private bool isRefreshing;
    [ObservableProperty] private bool isEmpty;
    [ObservableProperty] private string summary = string.Empty;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = Entries.Count == 0 && !IsRefreshing;
        ErrorMessage = null;
        try
        {
            await _history.LoadAsync(); // dispara HistoryChanged → Rebuild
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
    private Task PlayAsync(HistoryEntryDto entry) => Player.PlayHistoryAsync(entry);

    [RelayCommand]
    private async Task RemoveAsync(HistoryEntryDto entry)
    {
        try { await _history.RemoveAsync(entry.Id); }
        catch (ApiException ex) { await AlertAsync("Historial", ex.Message); }
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        if (Entries.Count == 0) return;
        if (!await ConfirmAsync("Borrar historial", "Se borrarán todas las emisoras de tu historial. ¿Continuar?", "Borrar", "Cancelar"))
            return;
        try { await _history.ClearAsync(); }
        catch (ApiException ex) { await AlertAsync("Historial", ex.Message); }
    }

    private void Rebuild()
    {
        Entries.Clear();
        foreach (var e in _history.Items) Entries.Add(e);
        IsEmpty = Entries.Count == 0 && !HasError;
        var plays = _history.TotalPlays;
        Summary = Entries.Count == 0
            ? "Aún no has escuchado nada"
            : $"{Entries.Count} emisoras · {plays} {(plays == 1 ? "escucha" : "escuchas")}";
    }
}
