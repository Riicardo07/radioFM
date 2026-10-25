using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadioFreeDAM.Api.Services;

/// <summary>
/// Secretos de desarrollo que no deben subirse a GitHub.
/// Se guardan en appsettings.Local.json (está en .gitignore).
/// </summary>
public static class LocalSecrets
{
    public const string FileName = "appsettings.Local.json";

    /// <summary>Devuelve la clave JWT local; si no existe, genera una aleatoria de 512 bits y la guarda.</summary>
    public static string EnsureJwtKey(string contentRoot)
    {
        var path = Path.Combine(contentRoot, FileName);

        JsonObject root;
        try
        {
            root = File.Exists(path)
                ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject()
                : new JsonObject();
        }
        catch (JsonException)
        {
            root = new JsonObject();
        }

        var jwtNode = root["Jwt"] as JsonObject;
        var existing = jwtNode?["Key"]?.GetValue<string>();
        if (!string.IsNullOrWhiteSpace(existing) && existing.Length >= 32) return existing;

        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        jwtNode ??= new JsonObject();
        jwtNode["Key"] = key;
        root["Jwt"] = jwtNode;

        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return key;
    }
}
