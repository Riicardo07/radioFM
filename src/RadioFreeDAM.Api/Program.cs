using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;
using RadioFreeDAM.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Configuración que no se sube a GitHub (clave JWT, cadena de conexión de producción...).
builder.Configuration.AddJsonFile(LocalSecrets.FileName, optional: true, reloadOnChange: true);

// ---------- Servidor: sin cabecera "Server" y peticiones pequeñas (la API solo recibe JSON corto) ----------
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 32 * 1024;          // 32 KB
    kestrel.Limits.MaxRequestHeadersTotalSize = 32 * 1024;
    kestrel.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
});

// ---------- Base de datos (se lee la configuración al crear el contexto) ----------
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var provider = config["Database:Provider"] ?? "Sqlite";
    var connectionString = config.GetConnectionString("Default")
        ?? throw new InvalidOperationException("Falta ConnectionStrings:Default en appsettings.json");

    if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        options.UseNpgsql(PostgresConnection.Normalize(connectionString)); // BD remota (Neon, Supabase...); admite la URL postgresql://
    else
        options.UseSqlite(connectionString);   // Archivo radiofreedam.db junto a la API
});

// ---------- Capas: Repositories → Services ----------
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IFavoriteRepository, FavoriteRepository>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IFavoriteService, FavoriteService>();
builder.Services.AddScoped<IStationService, StationService>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<LoginThrottle>();

// ---------- Descubrimiento automático en la red local (UDP 5081) ----------
builder.Services.Configure<DiscoveryOptions>(builder.Configuration.GetSection("Discovery"));
builder.Services.AddHostedService<LanDiscoveryService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ISecurityEventRepository, SecurityEventRepository>();
builder.Services.AddScoped<ISecurityEventLog, SecurityEventLog>();
builder.Services.AddMemoryCache(o => o.SizeLimit = CacheExtensions.MaxEntries); // la caché no puede crecer sin límite

// ---------- Historial de escucha ----------
builder.Services.AddScoped<IHistoryRepository, HistoryRepository>();
builder.Services.AddScoped<IHistoryService, HistoryService>();

// ---------- YouTube (links + oEmbed público, sin claves) ----------
builder.Services.AddScoped<IYouTubeStationRepository, YouTubeStationRepository>();
builder.Services.AddScoped<IYouTubeStationService, YouTubeStationService>();
builder.Services.AddHttpClient<IYouTubeClient, YouTubeClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Ubicación y lo más escuchado cerca ----------
builder.Services.AddScoped<INearbyService, NearbyService>();
builder.Services.AddHttpClient<IGeoClient, GeoClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.MaxResponseContentBufferSize = 1024 * 1024;
    // Nominatim (OpenStreetMap) exige un User-Agent que identifique la aplicación.
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0 (proyecto educativo DAM)");
});

// ---------- Canción sonando (metadatos ICY): conexiones protegidas contra SSRF ----------
builder.Services.AddScoped<INowPlayingService, NowPlayingService>();
builder.Services.AddHttpClient(NowPlayingService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
}).ConfigurePrimaryHttpMessageHandler(SafeHttp.CreateHandler);

// ---------- Spotify (links + oEmbed público, sin claves). Los links cortos redirigen: conexiones protegidas. ----------
builder.Services.AddScoped<ISpotifyStationRepository, SpotifyStationRepository>();
builder.Services.AddScoped<ISpotifyStationService, SpotifyStationService>();
builder.Services.AddHttpClient<ISpotifyClient, SpotifyClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.MaxResponseContentBufferSize = 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
}).ConfigurePrimaryHttpMessageHandler(SafeHttp.CreateHandler);

// ---------- Radio Browser (API externa) ----------
builder.Services.Configure<RadioBrowserOptions>(builder.Configuration.GetSection("RadioBrowser"));
builder.Services.Configure<CatalogOptions>(builder.Configuration.GetSection("Catalog"));
builder.Services.AddSingleton<RadioBrowserHealth>();      // cortacircuitos compartido
builder.Services.AddSingleton<CatalogSnapshotStore>();    // última copia buena del catálogo en disco
builder.Services.AddHttpClient<IRadioBrowserClient, RadioBrowserClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(25); // cada servidor espejo tiene además su propio límite de 5 s
    client.MaxResponseContentBufferSize = 16 * 1024 * 1024;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Autenticación JWT ----------
builder.Services.AddOptions<JwtOptions>()
    .Configure<IConfiguration>((o, config) => config.GetSection("Jwt").Bind(o))
    .PostConfigure<IHostEnvironment>((o, env) =>
    {
        if (!string.IsNullOrWhiteSpace(o.Key) && o.Key.Length >= 32) return;

        // La clave NUNCA se sube a GitHub. En desarrollo se genera una aleatoria la primera vez y se
        // guarda en appsettings.Local.json (ignorado por git). En producción debe venir de una variable
        // de entorno (Jwt__Key) o de un gestor de secretos.
        if (!env.IsDevelopment())
            throw new InvalidOperationException("Falta Jwt:Key (mínimo 32 caracteres). Defínela con la variable de entorno Jwt__Key.");
        o.Key = LocalSecrets.EnsureJwtKey(env.ContentRootPath);
    });

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // mantenemos "sub", "email", "name" tal cual
        options.Events = new JwtBearerEvents
        {
            // Además de firma y caducidad: el usuario debe existir y el token ser de la versión actual.
            // Así un token deja de valer al borrar la cuenta, cambiar la contraseña o cerrar sesión en todos lados.
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var ver = context.Principal?.FindFirst(TokenService.VersionClaim)?.Value;
                if (!int.TryParse(sub, out var userId) || !int.TryParse(ver, out var version))
                {
                    context.Fail("Token incompleto.");
                    return;
                }

                var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
                var ct = context.HttpContext.RequestAborted;
                if (await users.GetByIdAsync(userId, ct) is null || await users.GetTokenVersionAsync(userId, ct) != version)
                    context.Fail("Token revocado.");
            }
        };
    });

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
    {
        var jwt = jwtOptions.Value;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwt.GetSigningKey(),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // nada de "alg: none" ni cambios de algoritmo
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// ---------- Límites de peticiones ----------
static string ClientIp(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "desconocida";
static string UserOrIp(HttpContext c) =>
    c.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value is { } sub ? "u:" + sub : "ip:" + ClientIp(c);
static FixedWindowRateLimiterOptions PerMinute(int permits) =>
    new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 };

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // General: 300 peticiones por minuto y por IP (abusos / denegación de servicio).
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientIp(context), _ => PerMinute(300)));

    // Login, registro y cuenta: 10 por minuto y por IP (fuerza bruta).
    options.AddPolicy(RateLimits.Auth, context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientIp(context), _ => PerMinute(10)));

    // Endpoints que llaman a servicios externos: 40 por minuto y por usuario.
    options.AddPolicy(RateLimits.External, context =>
        RateLimitPartition.GetFixedWindowLimiter(UserOrIp(context), _ => PerMinute(40)));

    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(
            new ErrorResponse("Demasiadas peticiones. Espera un minuto y vuelve a probar."),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)), ct);
    };
});

builder.Services.AddControllers();

// Documentación de la API (OpenAPI): http://localhost:5080/openapi/v1.json en desarrollo.
builder.Services.AddOpenApi();

var app = builder.Build();

// Comprueba la configuración de seguridad al arrancar (en producción falla si no hay clave JWT).
_ = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;

// Crea la base de datos y las tablas que falten (sin borrar datos existentes).
// Si la base de datos no responde, se explica claramente (consola + api-arranque.log) en vez de un error largo.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var provider = app.Configuration["Database:Provider"] ?? "Sqlite";
    var startupLog = Path.Combine(app.Environment.ContentRootPath, "api-arranque.log");
    try
    {
        DbInitializer.Initialize(db, app.Logger);
        var where = db.Database.GetDbConnection().DataSource;
        app.Logger.LogInformation("Base de datos conectada: {Provider} ({Where})", provider, where);
        TryWrite(startupLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} OK · base de datos {provider} conectada ({where})");
    }
    catch (Exception ex)
    {
        var message = DbInitializer.Explain(ex, provider);
        app.Logger.LogCritical("{Message}", message);
        TryWrite(startupLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ERROR · {message}{Environment.NewLine}{ex.GetType().Name}: {DbInitializer.Mask(ex.GetBaseException().Message)}");
        Console.Error.WriteLine();
        Console.Error.WriteLine("No se pudo conectar con la base de datos: " + message);
        Environment.Exit(1);
    }
}

static void TryWrite(string path, string text)
{
    try { File.WriteAllText(path, text + Environment.NewLine); } catch (IOException) { } catch (UnauthorizedAccessException) { }
}

// Cualquier excepción no controlada → 500 con mensaje genérico (nunca detalles internos).
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var feature = context.Features.Get<IExceptionHandlerFeature>();
    app.Logger.LogError(feature?.Error, "Error no controlado");
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/json";
    await context.Response.WriteAsync(JsonSerializer.Serialize(
        new ErrorResponse("Error interno del servidor."),
        new JsonSerializerOptions(JsonSerializerDefaults.Web)));
}));

// En producción: solo HTTPS (y el cliente lo recuerda con HSTS).
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Cabeceras de seguridad en todas las respuestas.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
    headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";
    headers["Cache-Control"] = "no-store";
    await next();
});

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/", () => Results.Text("RadioFreeDAM API funcionando. Prueba /api/health"));

app.Logger.LogInformation("Base de datos: {Provider}", app.Configuration["Database:Provider"] ?? "Sqlite");
app.Run();

/// <summary>Visible para los tests de integración (WebApplicationFactory).</summary>
public partial class Program;
