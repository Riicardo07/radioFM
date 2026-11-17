using CommunityToolkit.Mvvm.Messaging;
using RadioFreeDAM.App.ViewModels;

namespace RadioFreeDAM.App.Services;

/// <summary>Aviso para las pantallas: se ha cerrado la sesión (p. ej. para borrar las cookies del WebView).</summary>
public sealed record LoggedOutMessage;

/// <summary>
/// Cierra la sesión de forma completa y siempre igual: para la reproducción, borra los datos en
/// memoria, el token guardado y las cookies del navegador interno, y vuelve al login.
/// </summary>
public class SignOutService(
    SessionService session,
    FavoritesService favorites,
    HistoryService history,
    PlayerViewModel player,
    Offline.LocalStore store)
{
    public async Task SignOutAsync(string? alertTitle = null, string? alertMessage = null)
    {
        player.Reset();
        favorites.Clear();
        history.Reset();
        // Privacidad: se borra la copia cifrada de sus datos que había en el dispositivo.
        store.DeleteScope(session.StorageScope);
        session.End();
        WeakReferenceMessenger.Default.Send(new LoggedOutMessage());

        await Shell.Current.GoToAsync("//login");
        if (alertTitle is not null)
            await Shell.Current.DisplayAlertAsync(alertTitle, alertMessage ?? string.Empty, "Aceptar");
    }
}
