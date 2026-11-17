using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using RadioFreeDAM.Api.Dtos;

namespace RadioFreeDAM.Api.Tests;

/// <summary>
/// La API completa arrancada en memoria (WebApplicationFactory) con una BD SQLite temporal.
/// Comprueba la seguridad "de verdad", a través de HTTP: tokens, revocación, cabeceras y límites.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"radiofreedam-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Sqlite",
            ["ConnectionStrings:Default"] = $"Data Source={_dbPath}",
            ["Jwt:Key"] = "clave-de-pruebas-solo-para-tests-0123456789-abcdefghij",
            ["Discovery:Enabled"] = "false",
            ["Catalog:CacheDirectory"] = Path.Combine(Path.GetTempPath(), "rfd-test-cache-" + Guid.NewGuid().ToString("N"))
        }));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_dbPath); } catch (IOException) { /* el SO lo limpiará */ }
    }
}

public class SecurityIntegrationTests : IDisposable
{
    private const string Pass = "Clave1234";
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public SecurityIntegrationTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    private async Task<AuthResponse> RegisterAsync(string email = "ana@mail.com")
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Pass, "Ana"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    [Theory]
    [InlineData("/api/favorites")]
    [InlineData("/api/history")]
    [InlineData("/api/spotify-stations")]
    [InlineData("/api/youtube-stations")]
    [InlineData("/api/auth/me")]
    [InlineData("/api/auth/activity")]
    [InlineData("/api/stations/nowplaying?url=https://example.com/stream")]
    [InlineData("/api/stations/nearby")]
    public async Task Los_datos_privados_exigen_token(string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, url, token: null));
    }

    [Fact]
    public async Task Todas_las_respuestas_llevan_cabeceras_de_seguridad()
    {
        using var response = await _client.GetAsync("/api/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(response.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Un_token_valido_da_acceso()
    {
        var ana = await RegisterAsync();

        Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/api/auth/me", ana.Token));
    }

    [Fact]
    public async Task Un_token_manipulado_se_rechaza()
    {
        var ana = await RegisterAsync();
        var parts = ana.Token.Split('.');
        // Cambiamos el usuario del token por otro (sub = 2) sin poder volver a firmarlo.
        var payload = Encoding.UTF8.GetString(Base64UrlDecode(parts[1])).Replace("\"sub\":\"1\"", "\"sub\":\"2\"");
        var forged = $"{parts[0]}.{Base64UrlEncode(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "/api/auth/me", forged));
    }

    [Fact]
    public async Task Un_token_sin_firma_alg_none_se_rechaza()
    {
        var ana = await RegisterAsync();
        var payload = ana.Token.Split('.')[1];
        var header = Base64UrlEncode(Encoding.UTF8.GetBytes("{\"alg\":\"none\",\"typ\":\"JWT\"}"));

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "/api/auth/me", $"{header}.{payload}."));
    }

    [Fact]
    public async Task Cerrar_sesion_en_todos_invalida_el_token()
    {
        var ana = await RegisterAsync();

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Post, "/api/auth/logout-all", ana.Token, new { }));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "/api/auth/me", ana.Token));
    }

    [Fact]
    public async Task Cambiar_contrasena_invalida_el_token_viejo_y_el_nuevo_funciona()
    {
        var ana = await RegisterAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
        {
            Content = JsonContent.Create(new ChangePasswordRequest(Pass, "NuevaClave77"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ana.Token);
        using var response = await _client.SendAsync(request);
        var renewed = await response.Content.ReadFromJsonAsync<AuthResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "/api/auth/me", ana.Token));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/api/auth/me", renewed!.Token));
    }

    [Fact]
    public async Task Al_borrar_la_cuenta_el_token_deja_de_valer()
    {
        var ana = await RegisterAsync();

        Assert.Equal(HttpStatusCode.NoContent,
            await SendAsync(HttpMethod.Post, "/api/auth/delete-account", ana.Token, new DeleteAccountRequest(Pass)));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(HttpMethod.Get, "/api/auth/me", ana.Token));
    }

    [Fact]
    public async Task Un_usuario_no_puede_borrar_datos_de_otro()
    {
        var ana = await RegisterAsync("ana@mail.com");
        var luis = await RegisterAsync("luis@mail.com");
        var add = new AddFavoriteRequest("estacion-1", "Radio Rap", "https://example.com/stream", null, null, null);
        Assert.Equal(HttpStatusCode.Created, await SendAsync(HttpMethod.Post, "/api/favorites", ana.Token, add));

        // Luis intenta borrar la favorita de Ana: solo puede tocar las suyas.
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Delete, "/api/favorites/estacion-1", luis.Token));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/favorites");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ana.Token);
        using var response = await _client.SendAsync(request);
        var favorites = await response.Content.ReadFromJsonAsync<List<FavoriteDto>>();
        Assert.Single(favorites!);
    }

    [Fact]
    public async Task El_login_tiene_limite_de_intentos_por_minuto()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            using var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest($"user{i}@mail.com", "MalaClave1"));
            statuses.Add(response.StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }

    [Fact]
    public async Task Los_errores_no_muestran_detalles_internos()
    {
        using var response = await _client.PostAsync("/api/auth/login",
            new StringContent("{ esto no es json", Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("StackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("   at ", body);
    }

    [Fact]
    public async Task La_actividad_de_la_cuenta_registra_inicios_y_fallos()
    {
        var ana = await RegisterAsync();
        using (await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@mail.com", "MalaClave1"))) { }
        using (await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ana@mail.com", Pass))) { }

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/activity");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ana.Token);
        request.Headers.UserAgent.ParseAdd("RadioFreeDAM-Tests/1.0");
        using var response = await _client.SendAsync(request);
        var events = await response.Content.ReadFromJsonAsync<List<SecurityEventDto>>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new[] { "login", "login_failed", "register" }, events!.Select(e => e.Type));
        Assert.True(events![1].IsWarning);
    }

    [Fact]
    public async Task La_actividad_de_otro_usuario_no_es_visible()
    {
        await RegisterAsync("ana@mail.com");
        var luis = await RegisterAsync("luis@mail.com");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/activity");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", luis.Token);
        using var response = await _client.SendAsync(request);
        var events = await response.Content.ReadFromJsonAsync<List<SecurityEventDto>>();

        Assert.Equal("register", Assert.Single(events!).Type);
    }

    [Fact]
    public async Task El_estado_del_servidor_incluye_el_del_catalogo()
    {
        var body = await _client.GetStringAsync("/api/health");

        Assert.Contains("\"catalog\":\"ok\"", body);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string text)
    {
        text = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(text.PadRight(text.Length + (4 - text.Length % 4) % 4, '='));
    }
}
