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
}
