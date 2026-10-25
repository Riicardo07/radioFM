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
}

/// <summary>Registro e inicio de sesión: validaciones, hash de contraseña y emisión del token.</summary>
public class AuthService(
    IUserRepository users,
    ITokenService tokens,
    IPasswordHasher<User> hasher,
    ILogger<AuthService> logger) : IAuthService
{
    public const int MinPasswordLength = 6;

    public async Task<ServiceResult<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        var name = request.DisplayName?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;

        if (!IsValidEmail(email))
            return ServiceResult<AuthResponse>.Fail(ServiceError.Validation, "Introduce un correo electrónico válido.");
        if (name.Length is < 2 or > 40)
            return ServiceResult<AuthResponse>.Fail(ServiceError.Validation, "El nombre debe tener entre 2 y 40 caracteres.");
        if (password.Length < MinPasswordLength)
            return ServiceResult<AuthResponse>.Fail(ServiceError.Validation, $"La contraseña debe tener al menos {MinPasswordLength} caracteres.");

        if (await users.EmailExistsAsync(email, ct))
            return ServiceResult<AuthResponse>.Fail(ServiceError.Conflict, "Ya existe una cuenta con ese correo.");

        var user = new User { Email = email, DisplayName = name };
        user.PasswordHash = hasher.HashPassword(user, password);

        try
        {
            await users.AddAsync(user, ct);
        }
        catch (DbUpdateException ex)
        {
            // Dos registros simultáneos con el mismo correo: lo frena el índice único.
            logger.LogWarning(ex, "Registro duplicado para {Email}", email);
            return ServiceResult<AuthResponse>.Fail(ServiceError.Conflict, "Ya existe una cuenta con ese correo.");
        }

        logger.LogInformation("Usuario registrado: {Email}", email);
        return ServiceResult<AuthResponse>.Ok(BuildResponse(user));
    }

    public async Task<ServiceResult<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = NormalizeEmail(request.Email);
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(request.Password))
            return ServiceResult<AuthResponse>.Fail(ServiceError.Validation, "Introduce tu correo y tu contraseña.");

        var user = await users.GetByEmailAsync(email, ct);
        if (user is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            // Mismo mensaje en ambos casos: no revelamos qué correos existen.
            return ServiceResult<AuthResponse>.Fail(ServiceError.Unauthorized, "Correo o contraseña incorrectos.");
        }

        return ServiceResult<AuthResponse>.Ok(BuildResponse(user));
    }

    public async Task<ServiceResult<UserDto>> GetUserAsync(int userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        return user is null
            ? ServiceResult<UserDto>.Fail(ServiceError.Unauthorized, "La sesión ya no es válida.")
            : ServiceResult<UserDto>.Ok(ToDto(user));
    }

    private AuthResponse BuildResponse(User user)
    {
        var (token, expires) = tokens.CreateToken(user);
        return new AuthResponse(token, expires, ToDto(user));
    }

    private static UserDto ToDto(User u) => new(u.Id, u.Email, u.DisplayName);

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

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
