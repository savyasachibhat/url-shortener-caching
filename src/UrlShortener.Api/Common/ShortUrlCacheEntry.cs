namespace UrlShortener.Api.Common;

// OriginalUrl is null to represent a "confirmed does not exist" entry (negative caching) - this
// stops repeated lookups of a bad/typo'd code from hitting the database every single time.
public record ShortUrlCacheEntry(string? OriginalUrl, DateTime? ExpiresAtUtc)
{
    public static readonly ShortUrlCacheEntry NotFound = new(null, null);

    public bool IsNotFound => OriginalUrl is null;
}
