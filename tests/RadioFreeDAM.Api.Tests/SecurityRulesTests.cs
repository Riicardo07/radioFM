using System.Net;
using RadioFreeDAM.Api.Services;

namespace RadioFreeDAM.Api.Tests;

/// <summary>Reglas de seguridad sueltas: direcciones internas (SSRF), URLs aceptadas y contraseñas.</summary>
public class SecurityRulesTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.1.10")]
    [InlineData("169.254.169.254")] // metadatos de la nube (AWS/Azure/GCP)
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void Las_direcciones_internas_se_consideran_privadas(string ip)
    {
        Assert.True(GeoClient.IsPrivate(IPAddress.Parse(ip)));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("151.101.1.140")]
    [InlineData("2606:4700:4700::1111")]
    public void Las_direcciones_publicas_no_son_privadas(string ip)
    {
        Assert.False(GeoClient.IsPrivate(IPAddress.Parse(ip)));
    }

    [Theory]
    [InlineData("https://stream.example.com/radio.mp3", true)]
    [InlineData("http://stream.example.com:8000/live", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("data:text/html,hola", false)]
    [InlineData("ftp://example.com/a", false)]
    [InlineData("https://usuario:clave@example.com/", false)]
    [InlineData("/ruta/relativa", false)]
    [InlineData("", false)]
    public void Solo_se_aceptan_urls_web(string url, bool expected)
    {
        Assert.Equal(expected, InputRules.IsWebUrl(url));
    }

    [Fact]
    public void Las_urls_demasiado_largas_se_rechazan()
    {
        Assert.False(InputRules.IsWebUrl("https://example.com/" + new string('a', InputRules.MaxUrlLength)));
    }

    [Theory]
    [InlineData("Clave1234", null)]
    [InlineData("MiRadioFavorita2026", null)]
    public void Contrasenas_validas(string password, string? email)
    {
        Assert.Null(PasswordPolicy.Validate(password, email));
    }

    [Theory]
    [InlineData("Abc123")]          // corta
    [InlineData("soloLetrasAqui")]  // sin números
    [InlineData("1234567890")]      // sin letras
    [InlineData("Password123")]     // común (sin distinguir mayúsculas)
    [InlineData("qwerty123")]
    public void Contrasenas_invalidas(string password)
    {
        Assert.NotNull(PasswordPolicy.Validate(password));
    }
}
