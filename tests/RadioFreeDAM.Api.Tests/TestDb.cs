using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Repositories;

namespace RadioFreeDAM.Api.Tests;

/// <summary>
/// Base de datos SQLite en memoria con el mismo esquema que la real (índices únicos, claves foráneas...).
/// Cada test crea la suya, así que los tests no se afectan entre sí.
/// </summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public AppDbContext Db { get; }

    public TestDb()
    {
        _connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        Db = new AppDbContext(options);
        Db.Database.EnsureCreated();
    }

    public UserRepository Users => new(Db);

    /// <summary>Crea un usuario de prueba y devuelve su Id.</summary>
    public async Task<int> CreateUserAsync(string email = "ana@test.com")
    {
        var user = new User { Email = email, DisplayName = "Ana", PasswordHash = "hash" };
        await Users.AddAsync(user);
        return user.Id;
    }

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
