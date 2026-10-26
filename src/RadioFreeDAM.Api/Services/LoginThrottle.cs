using Microsoft.Extensions.Caching.Memory;

namespace RadioFreeDAM.Api.Services;

/// <summary>
/// Bloqueo temporal de una cuenta tras varios intentos fallidos de contraseña (fuerza bruta lenta
/// desde muchas IPs, que el límite por IP no frena). Tras 5 fallos seguidos se bloquea 15 minutos.
/// </summary>
public class LoginThrottle(IMemoryCache cache)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    private static string Key(string email) => "login-fail|" + email;

    public bool IsLocked(string email) =>
        cache.TryGetValue(Key(email), out Counter? c) && c is not null && c.Failures >= MaxFailures;

    public void RegisterFailure(string email)
    {
        var counter = cache.TryGetValue(Key(email), out Counter? c) && c is not null ? c : new Counter();
        Interlocked.Increment(ref counter.Failures); // varias peticiones a la vez no se pisan el contador
        cache.Set(Key(email), counter, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = LockTime,
            Size = 1
        });
    }

    public void Reset(string email) => cache.Remove(Key(email));

    private sealed class Counter
    {
        public int Failures;
    }
}
