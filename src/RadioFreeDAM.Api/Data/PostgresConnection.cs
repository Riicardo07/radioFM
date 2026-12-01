namespace RadioFreeDAM.Api.Data;

/// <summary>
/// Neon, Supabase o Railway dan la conexión como URL (postgresql://usuario:clave@host/bd?sslmode=require),
/// pero Npgsql espera el formato "Host=...;Database=...". Aquí se acepta cualquiera de los dos.
/// </summary>
public static class PostgresConnection
{
    public static string Normalize(string connectionString)
    {
        var text = connectionString.Trim();
        if (!text.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return text; // ya está en el formato de Npgsql

        var uri = new Uri(text);
        var userInfo = uri.UserInfo.Split(':', 2);
        var parts = new List<string>
        {
            $"Host={uri.Host}",
            $"Database={Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))}",
            $"Username={Uri.UnescapeDataString(userInfo[0])}"
        };
        if (!uri.IsDefaultPort && uri.Port > 0) parts.Add($"Port={uri.Port}");
        if (userInfo.Length > 1) parts.Add($"Password={Uri.UnescapeDataString(userInfo[1])}");

        var sslMode = "Require"; // las bases de datos en la nube siempre van cifradas
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : string.Empty;
            switch (kv[0].ToLowerInvariant())
            {
                case "sslmode":
                    sslMode = value switch
                    {
                        "disable" => "Disable",
                        "allow" => "Allow",
                        "prefer" => "Prefer",
                        "verify-ca" => "VerifyCA",
                        "verify-full" => "VerifyFull",
                        _ => "Require"
                    };
                    break;
                case "channel_binding":
                    parts.Add($"Channel Binding={(value == "require" ? "Require" : value == "disable" ? "Disable" : "Prefer")}");
                    break;
            }
        }
        parts.Add($"SSL Mode={sslMode}");
        return string.Join(';', parts);
    }
}
