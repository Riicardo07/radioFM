using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Registro e inicio de sesión: reglas de negocio del enunciado (correo único, contraseña con hash...).</summary>
public class AuthServiceTests : IDisposable
{
    private readonly TestDb _t = new();
    private readonly AuthService _auth;

    public AuthServiceTests()
    {
        var tokens = new TokenService(Options.Create(new JwtOptions { Key = new string('k', 48) }));
        _auth = new AuthService(_t.Users, tokens, new PasswordHasher<User>(), NullLogger<AuthService>.Instance);
    }

    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task Registro_con_datos_validos_devuelve_token_y_normaliza_el_correo()
    {
        var result = await _auth.RegisterAsync(new RegisterRequest("  Ana@Mail.COM ", "123456", "Ana"));

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Value!.Token));
        Assert.Equal("ana@mail.com", result.Value.User.Email);
    }

    [Fact]
    public async Task Registro_con_correo_repetido_devuelve_conflicto_aunque_cambien_las_mayusculas()
    {
        await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", "123456", "Ana"));

        var second = await _auth.RegisterAsync(new RegisterRequest("ANA@mail.com", "654321", "Otra Ana"));

        Assert.False(second.Success);
        Assert.Equal(ServiceError.Conflict, second.Error);
    }

    [Theory]
    [InlineData("esto-no-es-un-correo", "123456", "Ana")]
    [InlineData("ana@mail.com", "123", "Ana")]
    [InlineData("ana@mail.com", "123456", "A")]
    [InlineData("", "", "")]
    public async Task Registro_con_datos_invalidos_devuelve_error_de_validacion(string email, string password, string name)
    {
        var result = await _auth.RegisterAsync(new RegisterRequest(email, password, name));

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task La_contrasena_nunca_se_guarda_en_texto_plano()
    {
        await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", "secreta123", "Ana"));

        var stored = await _t.Db.Users.SingleAsync();
        Assert.NotEqual("secreta123", stored.PasswordHash);
        Assert.DoesNotContain("secreta123", stored.PasswordHash);
    }

    [Fact]
    public async Task Login_correcto_devuelve_token()
    {
        await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", "123456", "Ana"));

        var result = await _auth.LoginAsync(new LoginRequest("Ana@Mail.com", "123456"));

        Assert.True(result.Success);
        Assert.Equal("Ana", result.Value!.User.DisplayName);
    }

    [Fact]
    public async Task Login_con_contrasena_incorrecta_devuelve_no_autorizado()
    {
        await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", "123456", "Ana"));

        var result = await _auth.LoginAsync(new LoginRequest("ana@mail.com", "mala"));

        Assert.Equal(ServiceError.Unauthorized, result.Error);
    }

    [Fact]
    public async Task Login_de_usuario_inexistente_da_el_mismo_error_que_contrasena_incorrecta()
    {
        var result = await _auth.LoginAsync(new LoginRequest("nadie@mail.com", "123456"));

        // Mismo error para no revelar qué correos están registrados.
        Assert.Equal(ServiceError.Unauthorized, result.Error);
        Assert.Equal("Correo o contraseña incorrectos.", result.Message);
    }
}
