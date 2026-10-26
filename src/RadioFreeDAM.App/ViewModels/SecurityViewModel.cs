using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Helpers;
using RadioFreeDAM.App.Services;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>
/// Cuenta y seguridad: cambiar la contraseña, cerrar sesión en todos los dispositivos y
/// borrar la cuenta con todos sus datos (requisito de Google Play para apps con registro).
/// </summary>
public partial class SecurityViewModel(AuthService auth, SignOutService signOut) : BaseViewModel
{
    [ObservableProperty] private string currentPassword = string.Empty;
    [ObservableProperty] private string newPassword = string.Empty;
    [ObservableProperty] private string confirmPassword = string.Empty;
    [ObservableProperty] private string deletePassword = string.Empty;
    [ObservableProperty] private string? successMessage;

    public string PasswordHint =>
        $"Mínimo {PasswordRules.MinLength} caracteres, con letras y números. Al cambiarla se cerrará la sesión en tus otros dispositivos.";

    [RelayCommand]
    private void Appearing()
    {
        ClearFields();
        ErrorMessage = null;
        SuccessMessage = null;
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        SuccessMessage = null;
        ErrorMessage = CurrentPassword.Length == 0 ? "Escribe tu contraseña actual."
            : PasswordRules.Validate(NewPassword)
              ?? (NewPassword != ConfirmPassword ? "Las contraseñas nuevas no coinciden." : null)
              ?? (NewPassword == CurrentPassword ? "La nueva contraseña debe ser distinta de la actual." : null);
        if (ErrorMessage is not null) return;

        IsBusy = true;
        try
        {
            await auth.ChangePasswordAsync(CurrentPassword, NewPassword);
            ClearFields();
            SuccessMessage = "✓ Contraseña cambiada. Las demás sesiones se han cerrado.";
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
    private async Task LogoutEverywhereAsync()
    {
        if (!await ConfirmAsync("Cerrar sesión en todos los dispositivos",
                "Se cerrará la sesión en todos los móviles y ordenadores donde hayas entrado, incluido este.",
                "Cerrar todas", "Cancelar")) return;

        IsBusy = true;
        try
        {
            await auth.LogoutEverywhereAsync();
            await signOut.SignOutAsync("Sesiones cerradas", "Has salido de tu cuenta en todos los dispositivos.");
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
    private async Task DeleteAccountAsync()
    {
        SuccessMessage = null;
        if (DeletePassword.Length == 0)
        {
            ErrorMessage = "Escribe tu contraseña para confirmar el borrado.";
            return;
        }

        if (!await ConfirmAsync("Borrar cuenta",
                "Se borrarán tu cuenta, tus favoritas, tus playlists y tu historial. Esta acción no se puede deshacer.",
                "Borrar definitivamente", "Cancelar")) return;

        IsBusy = true;
        try
        {
            await auth.DeleteAccountAsync(DeletePassword);
            ClearFields();
            await signOut.SignOutAsync("Cuenta borrada", "Tu cuenta y todos tus datos se han eliminado.");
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

    private void ClearFields() =>
        CurrentPassword = NewPassword = ConfirmPassword = DeletePassword = string.Empty;
}
