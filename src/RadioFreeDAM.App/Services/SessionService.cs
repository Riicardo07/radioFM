using System.Text.Json;
using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>
/// Sesión del usuario en memoria mientras la app está abierta.
/// Mejora elegida: si marca "Recordar sesión", el token se guarda cifrado (SecureStorage)
/// y al reabrir la app se valida contra la API.
/// </summary>
public class SessionService
{
    private const string StorageKey = "session";

    public string? Token { get; private set; }
    public UserInfo? User { get; private set; }
    public bool IsLoggedIn => Token is not null && User is not null;

    /// <summary>
    /// Modo invitado: se escucha la radio sin cuenta (o sin servidor). Las favoritas y el historial
    /// se guardan solo en este dispositivo.
    /// </summary>
    public bool IsGuest { get; private set; }

    /// <summary>Carpeta de datos locales de quien usa la app (cada usuario la suya).</summary>
    public string StorageScope => IsGuest ? "guest" : User is { } u ? $"user-{u.Id}" : "anonymous";

    /// <summary>Si el usuario eligió "Recordar sesión" (para guardar también los tokens renovados).</summary>
    public bool Remember { get; private set; }

    public event EventHandler? SessionChanged;

    public async Task StartAsync(AuthResult auth, bool remember)
    {
        Token = auth.Token;
        User = auth.User;
        Remember = remember;
        IsGuest = false;

        if (remember)
        {
            try
            {
                await SecureStorage.Default.SetAsync(StorageKey, JsonSerializer.Serialize(auth));
            }
            catch { /* algunos emuladores no tienen almacenamiento seguro: solo sesión en memoria */ }
        }
        else
        {
            SecureStorage.Default.Remove(StorageKey);
        }

        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Carga la sesión guardada (sin validar). Devuelve false si no hay o ha caducado.</summary>
    public async Task<bool> LoadStoredAsync()
    {
        try
        {
            var json = await SecureStorage.Default.GetAsync(StorageKey);
            if (string.IsNullOrEmpty(json)) return false;

            var auth = JsonSerializer.Deserialize<AuthResult>(json);
            if (auth is null || auth.ExpiresAt <= DateTime.UtcNow)
            {
                SecureStorage.Default.Remove(StorageKey);
                return false;
            }

            Token = auth.Token;
            User = auth.User;
            Remember = true;
            return true;
        }
        catch
        {
            SecureStorage.Default.Remove(StorageKey);
            return false;
        }
    }

    public void StartGuest()
    {
        Token = null;
        User = new UserInfo(0, string.Empty, "Invitado");
        Remember = false;
        IsGuest = true;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateUser(UserInfo user)
    {
        User = user;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void End()
    {
        Token = null;
        User = null;
        Remember = false;
        IsGuest = false;
        SecureStorage.Default.Remove(StorageKey);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}
