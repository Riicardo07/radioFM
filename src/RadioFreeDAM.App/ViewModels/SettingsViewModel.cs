using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadioFreeDAM.App.Services;
using RadioFreeDAM.App.Services.Offline;

namespace RadioFreeDAM.App.ViewModels;

/// <summary>Ajustes: dirección de la API (necesaria para probar con un móvil real en la red local).</summary>
public partial class SettingsViewModel(SettingsService settings, ApiClient api, ServerLocator locator, ServerStatus status)
    : BaseViewModel
{
    [ObservableProperty] private string apiUrl = string.Empty;
    [ObservableProperty] private string? statusMessage;
    [ObservableProperty] private bool statusOk;

    public string HelpText =>
        "Lo normal es pulsar «Buscar automáticamente»: la app prueba el PC, el emulador y tu red Wi-Fi.\n\n" +
        "Si prefieres escribirla:\n" +
        "• Emulador Android: http://10.0.2.2:5080\n" +
        "• Windows: http://localhost:5080\n" +
        "• Móvil real: http://<IP de tu PC>:5080 (misma Wi-Fi). La IP se ve con «ipconfig».\n" +
        "• Servidor en internet: siempre https:// (por seguridad, http solo se admite en la red local).";

    [RelayCommand]
    private void Appearing()
    {
        ApiUrl = settings.ApiBaseUrl;
        StatusMessage = null;
    }

    [RelayCommand]
    private async Task TestAsync()
    {
        if (!SettingsService.IsValid(ApiUrl))
        {
            SetStatus(false, "Dirección no válida. Usa https://, o http:// solo con servidores de tu red local.");
            return;
        }

        IsBusy = true;
        StatusMessage = "Probando…";
        var ok = await api.PingAsync(ApiUrl);
        SetStatus(ok, ok ? "✓ El servidor responde correctamente." : "✗ No hay respuesta. ¿Está la API arrancada y en la misma red?");
        IsBusy = false;
    }

    /// <summary>Busca la API sola: dirección guardada, PC/emulador y, en un móvil real, la red Wi-Fi.</summary>
    [RelayCommand]
    private async Task DiscoverAsync()
    {
        IsBusy = true;
        StatusMessage = "Buscando el servidor en este equipo y en tu red Wi-Fi…";
        try
        {
            var previous = settings.ApiBaseUrl;
            settings.ApiBaseUrl = ApiUrl; // se empieza por lo que hay escrito
            var found = await locator.FindAsync();
            if (found is null)
            {
                settings.ApiBaseUrl = previous;
                SetStatus(false, "✗ No se ha encontrado. Comprueba que la API está arrancada y que el móvil está en la misma Wi-Fi que el PC.");
                return;
            }
            settings.ApiBaseUrl = found;
            ApiUrl = found;
            status.MarkOnline();
            SetStatus(true, $"✓ Servidor encontrado: {found}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!SettingsService.IsValid(ApiUrl))
        {
            SetStatus(false, "Dirección no válida. Usa https://, o http:// solo con servidores de tu red local.");
            return;
        }
        settings.ApiBaseUrl = ApiUrl;
        ApiUrl = settings.ApiBaseUrl;
        await Shell.Current.GoToAsync("..");
    }

    [RelayCommand]
    private void RestoreDefault() => ApiUrl = SettingsService.DefaultApiUrl;

    private void SetStatus(bool ok, string message)
    {
        StatusOk = ok;
        StatusMessage = message;
    }
}
