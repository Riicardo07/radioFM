using System.Net;
using System.Text;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Services;

/// <summary>Tipos de actividad de seguridad.</summary>
public static class SecurityEventTypes
{
    public const string Register = "register";
    public const string Login = "login";
    public const string LoginFailed = "login_failed";
    public const string Lockout = "lockout";
    public const string PasswordChanged = "password_changed";
    public const string LogoutAll = "logout_all";

    public static string Describe(string type) => type switch
    {
        Register => "Cuenta creada",
        Login => "Inicio de sesión",
        LoginFailed => "Contraseña incorrecta",
        Lockout => "Cuenta bloqueada 15 min por intentos fallidos",
        PasswordChanged => "Contraseña cambiada",
        LogoutAll => "Sesión cerrada en todos los dispositivos",
        _ => "Actividad"
    };

    /// <summary>Los que el usuario debería revisar si no los reconoce.</summary>
    public static bool IsWarning(string type) => type is LoginFailed or Lockout;
}

public interface ISecurityEventLog
{
    /// <summary>Registra la actividad con el dispositivo y la IP (recortada) de la petición actual. Nunca lanza.</summary>
    Task RecordAsync(int userId, string type, CancellationToken ct = default);
    Task<List<SecurityEventDto>> GetRecentAsync(int userId, CancellationToken ct = default);
}

public class SecurityEventLog(
    ISecurityEventRepository repository,
    IHttpContextAccessor http,
    ILogger<SecurityEventLog> logger) : ISecurityEventLog
{
    public async Task RecordAsync(int userId, string type, CancellationToken ct = default)
    {
        try
        {
            var context = http.HttpContext;
            await repository.AddAsync(new SecurityEvent
            {
                UserId = userId,
                Type = type,
                CreatedAt = DateTime.UtcNow,
                Device = CleanDevice(context?.Request.Headers.UserAgent.ToString()),
                IpMasked = MaskIp(context?.Connection.RemoteIpAddress)
            }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // La actividad es informativa: si no se puede guardar, el login sigue funcionando.
            logger.LogWarning("No se pudo guardar la actividad {Type}: {Message}", type, ex.Message);
        }
    }

    public async Task<List<SecurityEventDto>> GetRecentAsync(int userId, CancellationToken ct = default)
    {
        var events = await repository.GetRecentAsync(userId, 20, ct);
        return events.Select(e => new SecurityEventDto(
            e.Type,
            SecurityEventTypes.Describe(e.Type),
            SecurityEventTypes.IsWarning(e.Type),
            DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc),
            e.Device,
            e.IpMasked)).ToList();
    }

    /// <summary>192.168.1.37 → 192.168.1.x · 2a02:9130:1:2::5 → 2a02:9130:1::/48</summary>
    public static string? MaskIp(IPAddress? ip)
    {
        if (ip is null) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return "este equipo";

        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return $"{b[0]}.{b[1]}.{b[2]}.x";
        }

        var bytes = ip.GetAddressBytes();
        var groups = Enumerable.Range(0, 3).Select(i => ((bytes[i * 2] << 8) | bytes[i * 2 + 1]).ToString("x"));
        return string.Join(':', groups) + "::/48";
    }

    /// <summary>Solo caracteres imprimibles y 120 como máximo: el User-Agent lo escribe el cliente.</summary>
    public static string? CleanDevice(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return null;
        var sb = new StringBuilder();
        foreach (var c in userAgent)
        {
            if (sb.Length >= 120) break;
            if (c >= ' ' && c <= '~') sb.Append(c);
        }
        var text = sb.ToString().Trim();
        return text.Length == 0 ? null : text;
    }
}
