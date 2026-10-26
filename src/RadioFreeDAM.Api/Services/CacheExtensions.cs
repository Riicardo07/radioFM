using Microsoft.Extensions.Caching.Memory;

namespace RadioFreeDAM.Api.Services;

/// <summary>
/// La caché tiene un tamaño máximo (cada entrada cuenta 1) para que nadie pueda llenar la memoria
/// del servidor pidiendo miles de búsquedas o streams distintos.
/// </summary>
public static class CacheExtensions
{
    public const long MaxEntries = 20_000;

    public static void SetLimited<T>(this IMemoryCache cache, string key, T value, TimeSpan ttl) =>
        cache.Set(key, value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl, Size = 1 });
}
