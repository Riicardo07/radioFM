using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using RadioFreeDAM.Api.Data.Entities;

namespace RadioFreeDAM.Api.Services;

public class JwtOptions
{
    public string Issuer { get; set; } = "RadioFreeDAM.Api";
    public string Audience { get; set; } = "RadioFreeDAM.App";
    public string Key { get; set; } = string.Empty;
    public int ExpirationDays { get; set; } = 7;

    public SymmetricSecurityKey GetSigningKey() => new(Encoding.UTF8.GetBytes(Key));
}

public interface ITokenService
{
    /// <summary>Crea el token. <paramref name="tokenVersion"/> permite revocar todos los anteriores.</summary>
    (string Token, DateTime ExpiresAt) CreateToken(User user, int tokenVersion);
}

/// <summary>Genera el token JWT que identifica al usuario en cada petición de la app.</summary>
public class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    /// <summary>Claim con la versión de los tokens del usuario.</summary>
    public const string VersionClaim = "ver";

    private readonly JwtOptions _opt = options.Value;

    public (string Token, DateTime ExpiresAt) CreateToken(User user, int tokenVersion)
    {
        var expires = DateTime.UtcNow.AddDays(Math.Clamp(_opt.ExpirationDays, 1, 30));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _opt.Issuer,
            Audience = _opt.Audience,
            IssuedAt = DateTime.UtcNow,
            NotBefore = DateTime.UtcNow,
            Expires = expires,
            SigningCredentials = new SigningCredentials(_opt.GetSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
                [JwtRegisteredClaimNames.Email] = user.Email,
                ["name"] = user.DisplayName,
                [VersionClaim] = tokenVersion.ToString()
            }
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);
        return (token, expires);
    }
}
