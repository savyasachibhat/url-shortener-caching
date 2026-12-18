using System.ComponentModel.DataAnnotations;

namespace UrlShortener.Api.Models.Dtos;

public record CreateShortUrlRequest(
    [Required, Url] string OriginalUrl,
    [RegularExpression("^[A-Za-z0-9]{4,16}$")] string? CustomCode,
    DateTime? ExpiresAtUtc);

public record ShortUrlResponse(string Code, string OriginalUrl, DateTime CreatedAtUtc, DateTime? ExpiresAtUtc);

public record UpdateShortUrlRequest([Required, Url] string OriginalUrl);

public record ResolveResponse(string Code, string OriginalUrl, bool CacheHit);

public record ShortUrlStatsResponse(string Code, int ClickCount, DateTime CreatedAtUtc, DateTime? LastAccessedAtUtc);
