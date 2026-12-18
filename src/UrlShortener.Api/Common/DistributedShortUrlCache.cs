using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace UrlShortener.Api.Common;

// A thin wrapper over IDistributedCache - in production this is backed by Redis
// (Microsoft.Extensions.Caching.StackExchangeRedis); in tests it's backed by
// AddDistributedMemoryCache(), which implements the exact same interface and TTL semantics
// without needing a real Redis instance. The cache-aside logic doesn't know or care which one
// it's talking to.
public class DistributedShortUrlCache(IDistributedCache cache, CacheMetrics metrics) : IShortUrlCache
{
    private static string Key(string code) => $"shorturl:{code}";

    public async Task<ShortUrlCacheEntry?> GetAsync(string code)
    {
        var json = await cache.GetStringAsync(Key(code));
        if (json is null)
        {
            metrics.RecordMiss();
            return null;
        }

        metrics.RecordHit();
        return JsonSerializer.Deserialize<ShortUrlCacheEntry>(json);
    }

    public async Task SetAsync(string code, ShortUrlCacheEntry entry, TimeSpan ttl)
    {
        var json = JsonSerializer.Serialize(entry);
        await cache.SetStringAsync(Key(code), json, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl });
    }

    public Task RemoveAsync(string code) => cache.RemoveAsync(Key(code));
}
