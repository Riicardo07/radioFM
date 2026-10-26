using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Cuentas: registro, login, política de contraseñas, bloqueo, cambio de contraseña y borrado.</summary>
public class AuthServiceTests : IDisposable
{
    private const string Pass = "Clave1234";
    private readonly TestDb _t = new();
    private readonly AuthService _auth;

    public AuthServiceTests()
    {
        var tokens = new TokenService(Options.Create(new JwtOptions { Key = new string('k', 48) }));
        var throttle = new LoginThrottle(new MemoryCache(new MemoryCacheOptions()));
        _auth = new AuthService(_t.Users, tokens, new PasswordHasher<User>(), throttle, NullLogger<AuthService>.Instance);
    }

    public void Dispose() => _t.Dispose();

    private async Task<AuthResponse> RegisterAnaAsync()
    {
        var result = await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", Pass, "Ana"));
        Assert.True(result.Success, result.Message);
        return result.Value!;
    }

    // ---------- Registro ----------

    [Fact]
    public async Task Registro_con_datos_validos_devuelve_token_y_normaliza_el_correo()
    {
        var result = await _auth.RegisterAsync(new RegisterRequest("  Ana@Mail.COM ", Pass, "Ana"));

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Value!.Token));
        Assert.Equal("ana@mail.com", result.Value.User.Email);
    }

    [Fact]
    public async Task Registro_con_correo_repetido_devuelve_conflicto_aunque_cambien_las_mayusculas()
    {
        await RegisterAnaAsync();

        var second = await _auth.RegisterAsync(new RegisterRequest("ANA@mail.com", "OtraClave99", "Otra Ana"));

        Assert.False(second.Success);
        Assert.Equal(ServiceError.Conflict, second.Error);
    }

    [Theory]
    [InlineData("esto-no-es-un-correo", Pass, "Ana")]
    [InlineData("ana@mail.com", "Ab1", "Ana")]             // corta
    [InlineData("ana@mail.com", "12345678", "Ana")]        // solo números (y común)
    [InlineData("ana@mail.com", "abcdefgh", "Ana")]        // solo letras
    [InlineData("ana@mail.com", "password1", "Ana")]       // demasiado común
    [InlineData("ana.garcia@mail.com", "ana.garcia1", "Ana")] // contiene el correo
    [InlineData("ana@mail.com", Pass, "A")]
    [InlineData("", "", "")]
    public async Task Registro_con_datos_invalidos_devuelve_error_de_validacion(string email, string password, string name)
    {
        var result = await _auth.RegisterAsync(new RegisterRequest(email, password, name));

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Contrasena_demasiado_larga_se_rechaza()
    {
        var result = await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", new string('a', 200) + "1", "Ana"));

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task El_nombre_se_limpia_de_caracteres_de_control()
    {
        var result = await _auth.RegisterAsync(new RegisterRequest("ana@mail.com", Pass, "  Ana\u0000\n  García "));

        Assert.Equal("Ana García", result.Value!.User.DisplayName);
    }

    [Fact]
    public async Task La_contrasena_nunca_se_guarda_en_texto_plano()
    {
        await RegisterAnaAsync();

        var stored = await _t.Db.Users.SingleAsync();
        Assert.NotEqual(Pass, stored.PasswordHash);
        Assert.DoesNotContain(Pass, stored.PasswordHash);
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_correcto_devuelve_token()
    {
        await RegisterAnaAsync();

        var result = await _auth.LoginAsync(new LoginRequest("Ana@Mail.com", Pass));

        Assert.True(result.Success);
        Assert.Equal("Ana", result.Value!.User.DisplayName);
    }

    [Fact]
    public async Task Login_con_contrasena_incorrecta_devuelve_no_autorizado()
    {
        await RegisterAnaAsync();

        var result = await _auth.LoginAsync(new LoginRequest("ana@mail.com", "mala"));

        Assert.Equal(ServiceError.Unauthorized, result.Error);
    }

    [Fact]
    public async Task Login_de_usuario_inexistente_da_el_mismo_error_que_contrasena_incorrecta()
    {
        var result = await _auth.LoginAsync(new LoginRequest("nadie@mail.com", Pass));

        // Mismo error para no revelar qué correos están registrados.
        Assert.Equal(ServiceError.Unauthorized, result.Error);
        Assert.Equal("Correo o contraseña incorrectos.", result.Message);
    }

    [Fact]
    public async Task Tras_5_fallos_la_cuenta_se_bloquea_aunque_luego_se_acierte()
    {
        await RegisterAnaAsync();
        for (var i = 0; i < LoginThrottle.MaxFailures; i++)
            await _auth.LoginAsync(new LoginRequest("ana@mail.com", "mala" + i));

        var result = await _auth.LoginAsync(new LoginRequest("ana@mail.com", Pass));

        Assert.Equal(ServiceError.TooManyRequests, result.Error);
    }

    [Fact]
    public async Task Un_login_correcto_reinicia_el_contador_de_fallos()
    {
        await RegisterAnaAsync();
        for (var i = 0; i < LoginThrottle.MaxFailures - 1; i++)
            await _auth.LoginAsync(new LoginRequest("ana@mail.com", "mala"));
        Assert.True((await _auth.LoginAsync(new LoginRequest("ana@mail.com", Pass))).Success);

        await _auth.LoginAsync(new LoginRequest("ana@mail.com", "mala"));
        var result = await _auth.LoginAsync(new LoginRequest("ana@mail.com", Pass));

        Assert.True(result.Success);
    }

    // ---------- Cambio de contraseña y sesiones ----------

    [Fact]
    public async Task Cambiar_contrasena_exige_la_actual()
    {
        var ana = await RegisterAnaAsync();

        var result = await _auth.ChangePasswordAsync(ana.User.Id, new ChangePasswordRequest("mala", "NuevaClave77"));

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Cambiar_contrasena_invalida_los_tokens_anteriores_y_permite_entrar_con_la_nueva()
    {
        var ana = await RegisterAnaAsync();
        var versionBefore = await _t.Users.GetTokenVersionAsync(ana.User.Id);

        var result = await _auth.ChangePasswordAsync(ana.User.Id, new ChangePasswordRequest(Pass, "NuevaClave77"));

        Assert.True(result.Success, result.Message);
        Assert.True(await _t.Users.GetTokenVersionAsync(ana.User.Id) > versionBefore);
        Assert.Equal(ServiceError.Unauthorized, (await _auth.LoginAsync(new LoginRequest("ana@mail.com", Pass))).Error);
        Assert.True((await _auth.LoginAsync(new LoginRequest("ana@mail.com", "NuevaClave77"))).Success);
    }

    [Fact]
    public async Task La_nueva_contrasena_tambien_cumple_la_politica()
    {
        var ana = await RegisterAnaAsync();

        var result = await _auth.ChangePasswordAsync(ana.User.Id, new ChangePasswordRequest(Pass, "12345678"));

        Assert.Equal(ServiceError.Validation, result.Error);
    }

    [Fact]
    public async Task Cerrar_sesion_en_todos_sube_la_version_del_token()
    {
        var ana = await RegisterAnaAsync();

        await _auth.LogoutEverywhereAsync(ana.User.Id);

        Assert.Equal(1, await _t.Users.GetTokenVersionAsync(ana.User.Id));
    }

    // ---------- Borrado de cuenta ----------

    [Fact]
    public async Task Borrar_cuenta_exige_la_contrasena()
    {
        var ana = await RegisterAnaAsync();

        var result = await _auth.DeleteAccountAsync(ana.User.Id, new DeleteAccountRequest("mala"));

        Assert.Equal(ServiceError.Validation, result.Error);
        Assert.Equal(1, await _t.Db.Users.CountAsync());
    }

    [Fact]
    public async Task Borrar_cuenta_elimina_el_usuario_y_todos_sus_datos()
    {
        var ana = await RegisterAnaAsync();
        var otherId = await _t.CreateUserAsync("otro@mail.com");
        var favorites = new FavoriteRepository(_t.Db);
        await favorites.AddAsync(new Favorite { UserId = ana.User.Id, StationId = "s1", Name = "Radio 1", StreamUrl = "https://a/b" });
        await favorites.AddAsync(new Favorite { UserId = otherId, StationId = "s1", Name = "Radio 1", StreamUrl = "https://a/b" });
        await _auth.LogoutEverywhereAsync(ana.User.Id);

        var result = await _auth.DeleteAccountAsync(ana.User.Id, new DeleteAccountRequest(Pass));

        Assert.True(result.Success);
        Assert.Null(await _t.Db.Users.FirstOrDefaultAsync(u => u.Id == ana.User.Id));
        Assert.Empty(await _t.Db.Favorites.Where(f => f.UserId == ana.User.Id).ToListAsync());
        Assert.Empty(await _t.Db.UserSecurity.Where(s => s.UserId == ana.User.Id).ToListAsync());
        // Los datos de los demás usuarios no se tocan.
        Assert.Single(await _t.Db.Favorites.Where(f => f.UserId == otherId).ToListAsync());
    }

    [Fact]
    public void Los_correos_se_enmascaran_en_los_logs()
    {
        Assert.Equal("an***@mail.com", AuthService.Mask("ana.garcia@mail.com"));
        Assert.Equal("***", AuthService.Mask("sin-arroba"));
    }
}
