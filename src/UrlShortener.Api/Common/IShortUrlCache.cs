namespace UrlShortener.Api.Common;

public interface IShortUrlCache
{
    Task<ShortUrlCacheEntry?> GetAsync(string code);
    Task SetAsync(string code, ShortUrlCacheEntry entry, TimeSpan ttl);
    Task RemoveAsync(string code);
}
