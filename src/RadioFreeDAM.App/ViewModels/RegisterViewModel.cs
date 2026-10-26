using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

public partial class RegisterViewModel(AuthService auth, FavoritesService favorites) : BaseViewModel
{
    [ObservableProperty] private string displayName = string.Empty;
    [ObservableProperty] private string email = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private string confirmPassword = string.Empty;

    [RelayCommand]
    private async Task RegisterAsync()
    {
        // Validación rápida en la app (la API vuelve a validar: es la que manda).
        ErrorMessage = Validate();
        if (ErrorMessage is not null) return;

        IsBusy = true;
        try
        {
            await auth.RegisterAsync(DisplayName, Email, Password, remember: true);
            Password = ConfirmPassword = string.Empty;
            await LoginViewModel.EnterAppAsync(favorites);
        }
        catch (ApiException ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task BackAsync() => Shell.Current.GoToAsync("..");

    private string? Validate()
    {
        if (DisplayName.Trim().Length < 2) return "El nombre debe tener al menos 2 caracteres.";
        if (!Regex.IsMatch(Email.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return "Introduce un correo electrónico válido.";
        if (Helpers.PasswordRules.Validate(Password) is { } passwordError) return passwordError;
        if (Password != ConfirmPassword) return "Las contraseñas no coinciden.";
        return null;
    }
}
