namespace UrlShortener.Api.Models.Entities;

public class ShortUrl
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string OriginalUrl { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAtUtc { get; set; }
    public int ClickCount { get; set; }
    public DateTime? LastAccessedAtUtc { get; set; }

    public bool IsExpired => ExpiresAtUtc is not null && ExpiresAtUtc.Value < DateTime.UtcNow;
}
