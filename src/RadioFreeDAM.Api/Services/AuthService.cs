using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

public interface IAuthService
{
    Task<ServiceResult<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<ServiceResult<UserDto>> GetUserAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<AuthResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> LogoutEverywhereAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult<bool>> DeleteAccountAsync(int userId, DeleteAccountRequest request, CancellationToken ct = default);
    Task<ServiceResult<List<SecurityEventDto>>> GetActivityAsync(int userId, CancellationToken ct = default);
}

/// <summary>
/// Cuentas de usuario: registro, inicio de sesión, cambio de contraseña, revocación de sesiones
/// y borrado de la cuenta. Medidas de seguridad:
/// - Contraseñas con hash PBKDF2 (PasswordHasher) y política de contraseñas.
/// - Bloqueo temporal de la cuenta tras 5 fallos (LoginThrottle).
/// - Mismo mensaje y mismo tiempo de respuesta exista o no el correo (no se puede averiguar quién está registrado).
/// - Tokens con versión: cambiar la contraseña o "cerrar sesión en todos" invalida los tokens anteriores.
/// </summary>
public class AuthService(
    IUserRepository users,
    ITokenService tokens,
    IPasswordHasher<User> hasher,
    LoginThrottle throttle,
    ILogger<AuthService> logger,
    ISecurityEventLog? events = null) : IAuthService
{
    private const string BadCredentials = "Correo o contraseña incorrectos.";

    // Hash de una contraseña cualquiera: se verifica contra él cuando el correo no existe,
    // para que la respuesta tarde lo mismo y no delate si el correo está registrado.
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(new User(), "dummy-password-123");

    public async Task<ServiceResult<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        var name = CleanName(request.DisplayName);
        var password = request.Password ?? string.Empty;

        if (!IsValidEmail(email))
            return Fail(ServiceError.Validation, "Introduce un correo electrónico válido.");
        if (name.Length is < 2 or > 40)
            return Fail(ServiceError.Validation, "El nombre debe tener entre 2 y 40 caracteres.");
        if (PasswordPolicy.Validate(password, email) is { } passwordError)
            return Fail(ServiceError.Validation, passwordError);

        if (await users.EmailExistsAsync(email, ct))
            return Fail(ServiceError.Conflict, "Ya existe una cuenta con ese correo.");

        var user = new User { Email = email, DisplayName = name };
        user.PasswordHash = hasher.HashPassword(user, password);

        try
        {
            await users.AddAsync(user, ct);
        }
        catch (DbUpdateException ex)
        {
            // Dos registros simultáneos con el mismo correo: lo frena el índice único.
            logger.LogWarning(ex, "Registro duplicado para {Email}", Mask(email));
            return Fail(ServiceError.Conflict, "Ya existe una cuenta con ese correo.");
        }

        logger.LogInformation("Usuario registrado: {Email}", Mask(email));
        await RecordAsync(user.Id, SecurityEventTypes.Register, ct);
        return ServiceResult<AuthResponse>.Ok(BuildResponse(user, tokenVersion: 0));
    }

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        var password = request.Password ?? string.Empty;

        if (email.Length == 0 || password.Length == 0)
            return Fail(ServiceError.Validation, "Introduce tu correo y tu contraseña.");
        if (email.Length > 254 || password.Length > PasswordPolicy.MaxLength)
            return Fail(ServiceError.Unauthorized, BadCredentials);

        if (throttle.IsLocked(email))
            return Fail(ServiceError.TooManyRequests,
                "Demasiados intentos fallidos. La cuenta está bloqueada 15 minutos por seguridad.");

        var user = await users.GetByEmailAsync(email, ct);
        var result = hasher.VerifyHashedPassword(user ?? new User(), user?.PasswordHash ?? DummyHash, password);

        if (user is null || result == PasswordVerificationResult.Failed)
        {
            throttle.RegisterFailure(email);
            logger.LogWarning("Inicio de sesión fallido para {Email}", Mask(email));
            if (user is not null)
            {
                // El dueño de la cuenta verá en "Cuenta y seguridad" que alguien lo ha intentado.
                await RecordAsync(user.Id, throttle.IsLocked(email) ? SecurityEventTypes.Lockout : SecurityEventTypes.LoginFailed, ct);
            }
            return Fail(ServiceError.Unauthorized, BadCredentials);
        }

        throttle.Reset(email);
        await RecordAsync(user.Id, SecurityEventTypes.Login, ct);

        // Si el algoritmo de hash se ha actualizado, guardamos la contraseña con el nuevo.
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            await users.UpdatePasswordAsync(user.Id, hasher.HashPassword(user, password), ct);

        var version = await users.GetTokenVersionAsync(user.Id, ct);
        return ServiceResult<AuthResponse>.Ok(BuildResponse(user, version));
    }

    public async Task<ServiceResult<UserDto>> GetUserAsync(int userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        return user is null
            ? ServiceResult<UserDto>.Fail(ServiceError.Unauthorized, "La sesión ya no es válida.")
            : ServiceResult<UserDto>.Ok(ToDto(user));
    }

    public async Task<ServiceResult<AuthResponse>> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null) return Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        var current = request.CurrentPassword ?? string.Empty;
        var next = request.NewPassword ?? string.Empty;

        if (current.Length is 0 or > PasswordPolicy.MaxLength ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed)
            return Fail(ServiceError.Validation, "La contraseña actual no es correcta.");

        if (PasswordPolicy.Validate(next, user.Email) is { } passwordError)
            return Fail(ServiceError.Validation, passwordError);
        if (next == current)
            return Fail(ServiceError.Validation, "La nueva contraseña debe ser distinta de la actual.");

        await users.UpdatePasswordAsync(userId, hasher.HashPassword(user, next), ct);

        // Todas las sesiones abiertas (otros dispositivos, un token robado...) dejan de valer.
        var version = await users.IncrementTokenVersionAsync(userId, ct);
        logger.LogInformation("Contraseña cambiada para el usuario {UserId}", userId);
        await RecordAsync(userId, SecurityEventTypes.PasswordChanged, ct);
        return ServiceResult<AuthResponse>.Ok(BuildResponse(user, version));
    }

    public async Task<ServiceResult<bool>> LogoutEverywhereAsync(int userId, CancellationToken ct = default)
    {
        if (await users.GetByIdAsync(userId, ct) is null)
            return ServiceResult<bool>.Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        await users.IncrementTokenVersionAsync(userId, ct);
        logger.LogInformation("Sesiones revocadas para el usuario {UserId}", userId);
        await RecordAsync(userId, SecurityEventTypes.LogoutAll, ct);
        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<bool>> DeleteAccountAsync(int userId, DeleteAccountRequest request, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null) return ServiceResult<bool>.Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");

        // Se pide la contraseña: un token robado no basta para borrar la cuenta.
        var password = request.Password ?? string.Empty;
        if (password.Length is 0 or > PasswordPolicy.MaxLength ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
            return ServiceResult<bool>.Fail(ServiceError.Validation, "La contraseña no es correcta.");

        await users.DeleteAsync(userId, ct);
        logger.LogInformation("Cuenta eliminada: usuario {UserId}", userId);
        return ServiceResult<bool>.Ok(true);
    }

    /// <summary>Actividad de seguridad de la cuenta (últimos 20 eventos).</summary>
    public async Task<ServiceResult<List<SecurityEventDto>>> GetActivityAsync(int userId, CancellationToken ct = default)
    {
        if (await users.GetByIdAsync(userId, ct) is null)
            return ServiceResult<List<SecurityEventDto>>.Fail(ServiceError.Unauthorized, "La sesión ya no es válida.");
        return ServiceResult<List<SecurityEventDto>>.Ok(events is null ? new() : await events.GetRecentAsync(userId, ct));
    }

    private Task RecordAsync(int userId, string type, CancellationToken ct) =>
        events?.RecordAsync(userId, type, ct) ?? Task.CompletedTask;

    private AuthResponse BuildResponse(User user, int tokenVersion)
    {
        var (token, expires) = tokens.CreateToken(user, tokenVersion);
        return new AuthResponse(token, expires, ToDto(user));
    }

    private static ServiceResult<AuthResponse> Fail(ServiceError e, string m) => ServiceResult<AuthResponse>.Fail(e, m);

    private static UserDto ToDto(User u) => new(u.Id, u.Email, u.DisplayName);

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Quita caracteres de control y espacios repetidos del nombre visible.</summary>
    private static string CleanName(string? name)
    {
        var chars = (name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray();
        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>"ana.garcia@mail.com" → "an***@mail.com" para los registros del servidor (datos personales).</summary>
    public static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        var visible = email[..Math.Min(2, at)];
        return visible + "***" + email[at..];
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length is 0 or > 254 || !email.Contains('@')) return false;
        try
        {
            var addr = new MailAddress(email);
            return addr.Address == email && addr.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
