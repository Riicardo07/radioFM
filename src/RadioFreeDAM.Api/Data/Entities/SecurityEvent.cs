namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>
/// Actividad de seguridad de una cuenta (inicios de sesión, cambios de contraseña...).
/// El usuario la ve en "Cuenta y seguridad" para detectar accesos que no reconoce.
/// La IP se guarda recortada (192.168.1.x) para no almacenar más datos personales de los necesarios.
/// </summary>
public class SecurityEvent
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }

    public string Type { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? Device { get; set; }
    public string? IpMasked { get; set; }
}
