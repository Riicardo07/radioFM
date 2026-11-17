using RadioFreeDAM.App.Models;

namespace RadioFreeDAM.App.Services;

/// <summary>Registro, inicio y cierre de sesión contra nuestra API.</summary>
public class AuthService(ApiClient api, SessionService session)
{
    public async Task LoginAsync(string email, string password, bool remember)
    {
        var result = await api.PostAsync<AuthResult>("/api/auth/login", new LoginRequest(email.Trim(), password));
        await session.StartAsync(result, remember);
    }

    public async Task RegisterAsync(string displayName, string email, string password, bool remember)
    {
        var result = await api.PostAsync<AuthResult>("/api/auth/register",
            new RegisterRequest(email.Trim(), password, displayName.Trim()));
        await session.StartAsync(result, remember);
    }

    /// <summary>Recupera la sesión guardada y comprueba con la API que el token sigue siendo válido.</summary>
    public async Task<bool> TryRestoreSessionAsync()
    {
        if (!await session.LoadStoredAsync()) return false;
        try
        {
            var user = await api.GetAsync<UserInfo>("/api/auth/me");
            session.UpdateUser(user);
            return true;
        }
        catch (ApiException ex) when (ex.IsUnauthorized)
        {
            session.End();
            return false;
        }
        catch (ApiException)
        {
            // Servidor apagado: dejamos entrar con la sesión guardada; los fallos se verán en cada pantalla.
            return true;
        }
    }

    /// <summary>Cambia la contraseña. La API invalida los tokens anteriores y devuelve uno nuevo.</summary>
    public async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        var result = await api.PostAsync<AuthResult>("/api/auth/change-password",
            new ChangePasswordRequest(currentPassword, newPassword));
        await session.StartAsync(result, session.Remember);
    }

    /// <summary>Últimos inicios de sesión, intentos fallidos y cambios de la cuenta.</summary>
    public Task<List<SecurityEventDto>> GetActivityAsync() =>
        api.GetAsync<List<SecurityEventDto>>("/api/auth/activity", cache: CacheMode.None);

    /// <summary>Invalida la sesión en todos los dispositivos (incluido este).</summary>
    public Task LogoutEverywhereAsync() => api.PostAsync<object>("/api/auth/logout-all", new { });

    /// <summary>Borra la cuenta y todos sus datos en el servidor.</summary>
    public Task DeleteAccountAsync(string password) =>
        api.PostAsync<object>("/api/auth/delete-account", new DeleteAccountRequest(password));
}
