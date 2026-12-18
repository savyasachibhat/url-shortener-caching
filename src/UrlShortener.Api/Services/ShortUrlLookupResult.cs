namespace UrlShortener.Api.Services;

public record ShortUrlLookupResult(bool Found, bool Expired, string? OriginalUrl, bool CacheHit);
