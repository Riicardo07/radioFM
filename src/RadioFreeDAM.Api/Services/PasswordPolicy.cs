namespace RadioFreeDAM.Api.Services;

/// <summary>
/// Reglas de contraseña (recomendaciones NIST/OWASP): mínimo 8 caracteres, con letras y números,
/// máximo 128 (evita peticiones gigantes que hagan trabajar de más al hash) y que no sea una
/// contraseña muy común ni contenga el correo.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "12345678", "123456789", "1234567890", "password", "password1", "password123", "contraseña",
        "contrasena1", "qwerty123", "qwertyuiop", "abc12345", "abcd1234", "11111111", "00000000",
        "iloveyou1", "admin123", "welcome1", "radiofreedam", "radiofreedam1", "123123123", "1q2w3e4r",
        "aa123456", "asdf1234", "zxcvbnm1", "letmein1", "football1", "baseball1", "dragon123", "master123"
    };

    /// <summary>Devuelve el motivo por el que la contraseña no es válida, o null si es correcta.</summary>
    public static string? Validate(string? password, string? email = null)
    {
        password ??= string.Empty;

        if (password.Length < MinLength)
            return $"La contraseña debe tener al menos {MinLength} caracteres.";
        if (password.Length > MaxLength)
            return $"La contraseña no puede tener más de {MaxLength} caracteres.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "La contraseña debe combinar letras y números.";
        if (Common.Contains(password))
            return "Esa contraseña es demasiado común. Elige otra.";

        var local = email?.Split('@')[0];
        if (!string.IsNullOrEmpty(local) && local.Length >= 4 &&
            password.Contains(local, StringComparison.OrdinalIgnoreCase))
            return "La contraseña no debe contener tu correo.";

        return null;
    }
}
