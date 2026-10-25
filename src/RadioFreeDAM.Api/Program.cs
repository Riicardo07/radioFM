using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RadioFreeDAM.Api.Data;
using RadioFreeDAM.Api.Data.Entities;
using RadioFreeDAM.Api.Dtos;
using RadioFreeDAM.Api.Repositories;
using RadioFreeDAM.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Permite sobrescribir la configuración (clave JWT, cadena de conexión...) sin subirla a GitHub.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// ---------- Base de datos ----------
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Default en appsettings.json");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        options.UseNpgsql(connectionString);   // BD remota (Neon, Supabase, Railway...)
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
builder.Services.AddMemoryCache();

// ---------- Historial de escucha ----------
builder.Services.AddScoped<IHistoryRepository, HistoryRepository>();
builder.Services.AddScoped<IHistoryService, HistoryService>();

// ---------- YouTube (links + oEmbed público, sin claves) ----------
builder.Services.AddScoped<IYouTubeStationRepository, YouTubeStationRepository>();
builder.Services.AddScoped<IYouTubeStationService, YouTubeStationService>();
builder.Services.AddHttpClient<IYouTubeClient, YouTubeClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Ubicación y lo más escuchado cerca ----------
builder.Services.AddScoped<INearbyService, NearbyService>();
builder.Services.AddHttpClient<IGeoClient, GeoClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    // Nominatim (OpenStreetMap) exige un User-Agent que identifique la aplicación.
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0 (proyecto educativo DAM)");
});

// ---------- Canción sonando (metadatos ICY de las emisoras) ----------
builder.Services.AddScoped<INowPlayingService, NowPlayingService>();
builder.Services.AddHttpClient(NowPlayingService.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Spotify (links + oEmbed público, sin claves) ----------
builder.Services.AddScoped<ISpotifyStationRepository, SpotifyStationRepository>();
builder.Services.AddScoped<ISpotifyStationService, SpotifyStationService>();
builder.Services.AddHttpClient<ISpotifyClient, SpotifyClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Radio Browser (API externa) ----------
builder.Services.Configure<RadioBrowserOptions>(builder.Configuration.GetSection("RadioBrowser"));
builder.Services.AddHttpClient<IRadioBrowserClient, RadioBrowserClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RadioFreeDAM/1.0");
});

// ---------- Autenticación JWT ----------
var jwtSection = builder.Configuration.GetSection("Jwt");
builder.Services.Configure<JwtOptions>(jwtSection);
var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
{
    // La clave NUNCA se sube a GitHub. En desarrollo se genera una aleatoria la primera vez y se
    // guarda en appsettings.Local.json (ignorado por git). En producción debe venir de una variable
    // de entorno (Jwt__Key) o de un gestor de secretos.
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("Falta Jwt:Key (mínimo 32 caracteres). Defínela con la variable de entorno Jwt__Key.");

    jwt.Key = LocalSecrets.EnsureJwtKey(builder.Environment.ContentRootPath);
    builder.Configuration["Jwt:Key"] = jwt.Key;
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // mantenemos "sub", "email", "name" tal cual
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = jwt.GetSigningKey(),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// ---------- Límite de intentos (frena ataques de fuerza bruta contra el login) ----------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,                 // 10 intentos...
            Window = TimeSpan.FromMinutes(1), // ...por minuto y por IP
            QueueLimit = 0
        }));
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(
            new ErrorResponse("Demasiados intentos. Espera un minuto y vuelve a probar."),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)), ct);
    };
});

builder.Services.AddControllers();

// Documentación de la API (OpenAPI): http://localhost:5080/openapi/v1.json en desarrollo.
builder.Services.AddOpenApi();

var app = builder.Build();

// Crea la base de datos y las tablas que falten (sin borrar datos existentes).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DbInitializer.Initialize(db, app.Logger);
}

// Cualquier excepción no controlada → 500 con JSON legible para la app.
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

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/", () => Results.Text("RadioFreeDAM API funcionando. Prueba /api/health"));

app.Logger.LogInformation("Base de datos: {Provider}", provider);
app.Run();
