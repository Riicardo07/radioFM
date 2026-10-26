namespace RadioFreeDAM.App.Helpers;

/// <summary>
/// Mismas reglas de contraseña que la API (PasswordPolicy) para avisar antes de enviar.
/// La API vuelve a comprobarlas: es la que manda.
/// </summary>
public static class PasswordRules
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    public static string? Validate(string? password)
    {
        password ??= string.Empty;
        if (password.Length < MinLength) return $"La contraseña debe tener al menos {MinLength} caracteres.";
        if (password.Length > MaxLength) return $"La contraseña no puede superar {MaxLength} caracteres.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "La contraseña debe combinar letras y números.";
        return null;
    }
}
