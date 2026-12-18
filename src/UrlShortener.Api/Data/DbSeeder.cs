using UrlShortener.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace UrlShortener.Api.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.ShortUrls.AnyAsync())
        {
            return;
        }

        db.ShortUrls.AddRange(
            new ShortUrl { Code = "efcore1", OriginalUrl = "https://learn.microsoft.com/en-us/ef/core/" },
            new ShortUrl { Code = "redisdoc", OriginalUrl = "https://redis.io/docs/latest/" },
            new ShortUrl { Code = "oldsale1", OriginalUrl = "https://example.com/diwali-sale", ExpiresAtUtc = DateTime.UtcNow.AddDays(-1) });

        await db.SaveChangesAsync();
    }
}
