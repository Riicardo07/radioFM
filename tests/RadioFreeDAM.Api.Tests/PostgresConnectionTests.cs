using RadioFreeDAM.Api.Data;

namespace RadioFreeDAM.Api.Tests;

public class PostgresConnectionTests
{
    [Fact]
    public void La_url_de_Neon_se_convierte_al_formato_de_Npgsql()
    {
        var result = PostgresConnection.Normalize(
            "postgresql://neondb_owner:abc123@ep-ejemplo-pooler.eu-central-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require");

        Assert.Equal(
            "Host=ep-ejemplo-pooler.eu-central-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=abc123;Channel Binding=Require;SSL Mode=Require",
            result);
        _ = new Npgsql.NpgsqlConnectionStringBuilder(result); // Npgsql la acepta
    }

    [Fact]
    public void Una_cadena_que_ya_es_de_Npgsql_no_se_toca()
    {
        const string cs = "Host=localhost;Database=radio;Username=u;Password=p";
        Assert.Equal(cs, PostgresConnection.Normalize(cs));
    }

    [Fact]
    public void El_puerto_y_los_caracteres_especiales_se_respetan()
    {
        var result = PostgresConnection.Normalize("postgres://u:p%40ss@db.example.com:6543/mi%20bd");

        Assert.Contains("Port=6543", result);
        Assert.Contains("Password=p@ss", result);
        Assert.Contains("Database=mi bd", result);
        Assert.EndsWith("SSL Mode=Require", result);
    }
}

public class DbStartupMessageTests
{
    [Fact]
    public void Las_contrasenas_no_aparecen_en_los_mensajes()
    {
        var masked = RadioFreeDAM.Api.Data.DbInitializer.Mask(
            "Couldn't set postgresql://neondb_owner:secreta123@ep-x.neon.tech/neondb y Host=x;Password=otra;Database=y");

        Assert.DoesNotContain("secreta123", masked);
        Assert.DoesNotContain("otra", masked);
        Assert.Contains("neondb_owner:***@", masked);
    }

    [Fact]
    public void Una_cadena_mal_escrita_da_un_mensaje_claro()
    {
        var message = RadioFreeDAM.Api.Data.DbInitializer.Explain(
            new ArgumentException("Couldn't set postgresql://u:secreta@h/db"), "Postgres");

        Assert.Contains("appsettings.Local.json", message);
        Assert.DoesNotContain("secreta", message);
    }
}
