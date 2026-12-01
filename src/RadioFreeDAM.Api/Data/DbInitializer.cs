using Microsoft.EntityFrameworkCore;

namespace RadioFreeDAM.Api.Data;

/// <summary>
/// Crea la base de datos y añade las tablas o índices nuevos que falten.
/// EnsureCreated() no toca una base de datos que ya existe, así que una BD creada con una
/// versión anterior de la API (sin historial, por ejemplo) no tendría las tablas nuevas.
/// Aquí ejecutamos el script de creación con "IF NOT EXISTS": lo que ya existe se respeta
/// y no se pierde ningún dato. Funciona igual en SQLite y PostgreSQL.
/// </summary>
public static class DbInitializer
{
    public static void Initialize(AppDbContext db, ILogger logger)
    {
        db.Database.EnsureCreated();

        var script = db.Database.GenerateCreateScript();
        var statements = script
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0 && !s.StartsWith("--"));

        foreach (var raw in statements)
        {
            var sql = raw
                .Replace("CREATE TABLE IF NOT EXISTS ", "CREATE TABLE ", StringComparison.OrdinalIgnoreCase)
                .Replace("CREATE TABLE ", "CREATE TABLE IF NOT EXISTS ", StringComparison.OrdinalIgnoreCase)
                .Replace("CREATE UNIQUE INDEX IF NOT EXISTS ", "CREATE UNIQUE INDEX ", StringComparison.OrdinalIgnoreCase)
                .Replace("CREATE UNIQUE INDEX ", "CREATE UNIQUE INDEX IF NOT EXISTS ", StringComparison.OrdinalIgnoreCase)
                .Replace("CREATE INDEX IF NOT EXISTS ", "CREATE INDEX ", StringComparison.OrdinalIgnoreCase)
                .Replace("CREATE INDEX ", "CREATE INDEX IF NOT EXISTS ", StringComparison.OrdinalIgnoreCase);

            if (!sql.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                db.Database.ExecuteSqlRaw(sql);
            }
            catch (Exception ex)
            {
                logger.LogWarning("No se pudo aplicar una parte del esquema: {Message}", ex.Message);
            }
        }
    }

    /// <summary>Mensaje claro (sin contraseñas) para los fallos típicos al conectar.</summary>
    public static string Explain(Exception ex, string provider)
    {
        var text = ex.GetBaseException().Message;
        if (ex.GetBaseException() is ArgumentException || ex is ArgumentException)
            return $"La cadena de conexión de {provider} no es válida. Revisa ConnectionStrings:Default en appsettings.Local.json.";
        if (text.Contains("password authentication failed", StringComparison.OrdinalIgnoreCase))
            return "Usuario o contraseña de la base de datos incorrectos. Copia de nuevo la cadena de conexión desde Neon.";
        if (text.Contains("No such host", StringComparison.OrdinalIgnoreCase) || text.Contains("nodename nor servname", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Name or service not known", StringComparison.OrdinalIgnoreCase))
            return "No se encuentra el servidor de la base de datos. Revisa el host de la cadena de conexión y la conexión a internet.";
        if (ex is TimeoutException || text.Contains("timeout", StringComparison.OrdinalIgnoreCase))
            return "La base de datos no responde a tiempo. Comprueba la conexión a internet (o que la red no bloquee el puerto 5432).";
        return $"Error al abrir la base de datos {provider}: {Mask(text)}";
    }

    /// <summary>Quita contraseñas de un texto (formato URL y formato Password=...).</summary>
    public static string Mask(string text) =>
        System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(text, @"(://[^:/@\s]+:)[^@\s]+@", "$1***@"),
            @"(?i)(password\s*=\s*)[^;\s]+", "$1***");
}

