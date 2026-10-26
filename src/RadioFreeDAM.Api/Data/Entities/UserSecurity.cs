namespace RadioFreeDAM.Api.Data.Entities;

/// <summary>
/// Datos de seguridad del usuario (tabla aparte para no modificar la tabla de usuarios).
/// TokenVersion va dentro de cada token: al incrementarlo, todos los tokens anteriores dejan
/// de valer (cambio de contraseña, "cerrar sesión en todos los dispositivos").
/// </summary>
public class UserSecurity
{
    public int UserId { get; set; }
    public User? User { get; set; }

    public int TokenVersion { get; set; }
    public DateTime? PasswordChangedAt { get; set; }
}
