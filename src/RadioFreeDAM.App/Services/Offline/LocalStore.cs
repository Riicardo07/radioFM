using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RadioFreeDAM.App.Services.Offline;

/// <summary>
/// Almacén local CIFRADO para que la app funcione sin conexión con la API
/// (catálogo, favoritas, historial y cambios pendientes de enviar).
///
/// Seguridad:
/// - Cada archivo va cifrado con AES-256 (CBC) y firmado con HMAC-SHA256 ("cifrar y luego firmar"):
///   si alguien lo modifica, la firma no cuadra y el archivo se descarta.
/// - La clave (512 bits aleatorios) se guarda en el almacén seguro del sistema (SecureStorage:
///   Keystore en Android, Keychain en iOS/Mac, DPAPI en Windows), nunca junto a los datos.
/// - Los nombres de archivo son un hash: no revelan qué se ha buscado.
/// - Cada usuario tiene su carpeta y se borra al cerrar sesión.
/// </summary>
public class LocalStore
{
    public const string PublicScope = "public";
    private const string KeyName = "local_store_key_v1";
    private const byte FormatVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private readonly string _root = Path.Combine(FileSystem.AppDataDirectory, "offline");
    private byte[]? _key;

    public async Task<T?> ReadAsync<T>(string scope, string key)
    {
        try
        {
            var path = PathFor(scope, key);
            if (!File.Exists(path)) return default;
            var plain = Decrypt(await File.ReadAllBytesAsync(path), await GetKeyAsync());
            return plain is null ? default : JsonSerializer.Deserialize<T>(plain, Json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        {
            Helpers.CrashLog.Write("LocalStore.Read", ex);
            return default;
        }
    }

    public async Task WriteAsync<T>(string scope, string key, T value)
    {
        try
        {
            var path = PathFor(scope, key);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var data = Encrypt(JsonSerializer.SerializeToUtf8Bytes(value, Json), await GetKeyAsync());
            var temp = path + ".tmp";
            await File.WriteAllBytesAsync(temp, data);
            File.Move(temp, path, overwrite: true); // nunca queda un archivo a medias
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Helpers.CrashLog.Write("LocalStore.Write", ex);
        }
    }

    /// <summary>Borra todos los datos de un ámbito (p. ej. los de un usuario al cerrar sesión).</summary>
    public void DeleteScope(string scope)
    {
        try
        {
            var dir = Path.Combine(_root, SafeName(scope));
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Helpers.CrashLog.Write("LocalStore.DeleteScope", ex);
        }
    }

    private string PathFor(string scope, string key) =>
        Path.Combine(_root, SafeName(scope), SafeName(key) + ".bin");

    private static string SafeName(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();

    // ------------------------------------------------------------------ clave

    private async Task<byte[]> GetKeyAsync()
    {
        if (_key is not null) return _key;
        await _keyLock.WaitAsync();
        try
        {
            if (_key is not null) return _key;
            try
            {
                var stored = await SecureStorage.Default.GetAsync(KeyName);
                if (!string.IsNullOrEmpty(stored) && Convert.FromBase64String(stored) is { Length: 64 } existing)
                    return _key = existing;

                var fresh = RandomNumberGenerator.GetBytes(64);
                await SecureStorage.Default.SetAsync(KeyName, Convert.ToBase64String(fresh));
                return _key = fresh;
            }
            catch (Exception ex)
            {
                // Sin almacén seguro (algún emulador): clave solo en memoria. Los datos guardados no se
                // podrán leer en el siguiente arranque, pero nunca quedan sin cifrar.
                Helpers.CrashLog.Write("LocalStore.Key", ex);
                return _key = RandomNumberGenerator.GetBytes(64);
            }
        }
        finally
        {
            _keyLock.Release();
        }
    }

    // ------------------------------------------------------------------ cifrado

    /// <summary>Formato: [versión 1 byte][IV 16][datos cifrados][HMAC 32].</summary>
    public static byte[] Encrypt(byte[] plain, byte[] key)
    {
        using var aes = Aes.Create();
        aes.Key = key[..32];
        aes.GenerateIV();
        var cipher = aes.EncryptCbc(plain, aes.IV);

        var body = new byte[1 + 16 + cipher.Length];
        body[0] = FormatVersion;
        aes.IV.CopyTo(body, 1);
        cipher.CopyTo(body, 17);

        var mac = HMACSHA256.HashData(key[32..], body);
        return [.. body, .. mac];
    }

    /// <summary>null si el archivo está dañado o alguien lo ha modificado.</summary>
    public static byte[]? Decrypt(byte[] data, byte[] key)
    {
        if (data.Length < 1 + 16 + 16 + 32 || data[0] != FormatVersion) return null;

        var body = data.AsSpan(0, data.Length - 32);
        var mac = data.AsSpan(data.Length - 32);
        var expected = HMACSHA256.HashData(key[32..], body);
        if (!CryptographicOperations.FixedTimeEquals(mac, expected)) return null;

        using var aes = Aes.Create();
        aes.Key = key[..32];
        return aes.DecryptCbc(body[17..], body.Slice(1, 16));
    }
}
