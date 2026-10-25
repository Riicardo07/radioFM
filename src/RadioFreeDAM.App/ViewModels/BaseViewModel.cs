using CommunityToolkit.Mvvm.ComponentModel;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Estado común de las pantallas: cargando y mensaje de error.</summary>
public abstract partial class BaseViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? errorMessage;

    [ObservableProperty]
    private string title = string.Empty;

    public bool IsNotBusy => !IsBusy;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    protected static Task AlertAsync(string title, string message) =>
        Shell.Current?.DisplayAlertAsync(title, message, "Aceptar") ?? Task.CompletedTask;

    protected static Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        Shell.Current?.DisplayAlertAsync(title, message, accept, cancel) ?? Task.FromResult(false);
}
