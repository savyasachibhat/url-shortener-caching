using UrlShortener.Api.Common;
using UrlShortener.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace UrlShortener.Api.Services;

// The one cache-aside implementation shared by the redirect endpoint, the debug "resolve"
// endpoint, and the benchmark CLI mode - so all three are provably doing the exact same lookup,
// not three slightly different copies of the same logic.
public class ShortUrlLookupService(AppDbContext db, IShortUrlCache cache)
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    // Short TTL on purpose - a mistyped code shouldn't poison the cache for long if it's later
    // created for real.
    private static readonly TimeSpan NegativeCacheTtl = TimeSpan.FromMinutes(1);

    public async Task<ShortUrlLookupResult> ResolveAsync(string code)
    {
        var cached = await cache.GetAsync(code);
        if (cached is not null)
        {
            if (cached.IsNotFound)
            {
                return new ShortUrlLookupResult(Found: false, Expired: false, OriginalUrl: null, CacheHit: true);
            }

            var expired = cached.ExpiresAtUtc is not null && cached.ExpiresAtUtc < DateTime.UtcNow;
            return new ShortUrlLookupResult(Found: true, Expired: expired, OriginalUrl: cached.OriginalUrl, CacheHit: true);
        }

        var shortUrl = await db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(s => s.Code == code);
        if (shortUrl is null)
        {
            // Cache the negative result too - this is what stops repeated requests for a bad
            // code from hitting the database every single time ("cache penetration").
            await cache.SetAsync(code, ShortUrlCacheEntry.NotFound, NegativeCacheTtl);
            return new ShortUrlLookupResult(Found: false, Expired: false, OriginalUrl: null, CacheHit: false);
        }

        await cache.SetAsync(code, new ShortUrlCacheEntry(shortUrl.OriginalUrl, shortUrl.ExpiresAtUtc), CacheTtl);
        return new ShortUrlLookupResult(Found: true, Expired: shortUrl.IsExpired, OriginalUrl: shortUrl.OriginalUrl, CacheHit: false);
    }
}
