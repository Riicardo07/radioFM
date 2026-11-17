using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    // ---------- Descubrimiento en la red local ----------

    private static LanDiscoveryService Discovery() =>
        new(Options.Create(new DiscoveryOptions()), NullLogger<LanDiscoveryService>.Instance);

    private static byte[] Ask => Encoding.ASCII.GetBytes(DiscoveryProtocol.Request);

    [Fact]
    public void El_descubrimiento_contesta_solo_a_la_red_local()
    {
        var discovery = Discovery();

        Assert.True(discovery.ShouldAnswer(IPAddress.Parse("192.168.1.20"), Ask));
        Assert.False(discovery.ShouldAnswer(IPAddress.Parse("8.8.8.8"), Ask));
    }

    [Theory]
    [InlineData("HOLA")]
    [InlineData("RADIOFREEDAM_DISCOVER_V2")]
    [InlineData("")]
    public void El_descubrimiento_ignora_mensajes_desconocidos(string message)
    {
        Assert.False(Discovery().ShouldAnswer(IPAddress.Parse("192.168.1.20"), Encoding.ASCII.GetBytes(message)));
    }

    [Fact]
    public void El_descubrimiento_ignora_mensajes_grandes()
    {
        var big = Encoding.ASCII.GetBytes(DiscoveryProtocol.Request + new string(' ', 100));
        Assert.False(Discovery().ShouldAnswer(IPAddress.Parse("192.168.1.20"), big));
    }

    [Fact]
    public void El_descubrimiento_limita_las_respuestas_por_ip()
    {
        var discovery = Discovery();
        var ip = IPAddress.Parse("10.0.0.7");
        var answered = Enumerable.Range(0, 20).Count(_ => discovery.ShouldAnswer(ip, Ask));

        Assert.Equal(5, answered);
        Assert.True(discovery.ShouldAnswer(IPAddress.Parse("10.0.0.8"), Ask)); // otra IP no se ve afectada
    }

    [Fact]
    public void La_respuesta_del_descubrimiento_solo_anuncia_el_puerto()
    {
        var json = Encoding.UTF8.GetString(DiscoveryProtocol.BuildResponse(5080));

        Assert.Equal("{\"service\":\"RadioFreeDAM.Api\",\"version\":1,\"scheme\":\"http\",\"port\":5080}", json);
    }

    // ---------- Actividad de la cuenta: datos mínimos ----------

    [Theory]
    [InlineData("192.168.1.37", "192.168.1.x")]
    [InlineData("::ffff:83.45.10.200", "83.45.10.x")]
    [InlineData("2a02:9130:1:2::5", "2a02:9130:1::/48")]
    [InlineData("127.0.0.1", "este equipo")]
    public void La_ip_se_guarda_recortada(string ip, string expected)
    {
        Assert.Equal(expected, SecurityEventLog.MaskIp(IPAddress.Parse(ip)));
    }

    [Fact]
    public void El_dispositivo_se_limpia_y_se_recorta()
    {
        Assert.Equal("Mozilla/5.0 test", SecurityEventLog.CleanDevice("Mozilla/5.0\u0000\n test"));
        Assert.Equal(120, SecurityEventLog.CleanDevice(new string('a', 500))!.Length);
        Assert.Null(SecurityEventLog.CleanDevice("   "));
    }
}
