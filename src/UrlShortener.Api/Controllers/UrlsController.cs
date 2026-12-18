using UrlShortener.Api.Common;
using UrlShortener.Api.Data;
using UrlShortener.Api.Models.Dtos;
using UrlShortener.Api.Models.Entities;
using UrlShortener.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace UrlShortener.Api.Controllers;

[ApiController]
[Route("api/urls")]
public class UrlsController(AppDbContext db, IShortUrlCache cache, ShortUrlLookupService lookup) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ShortUrlResponse>> Create(CreateShortUrlRequest request)
    {
        string code;
        if (!string.IsNullOrWhiteSpace(request.CustomCode))
        {
            if (await db.ShortUrls.AnyAsync(s => s.Code == request.CustomCode))
            {
                return Conflict(new { message = $"Code '{request.CustomCode}' is already taken." });
            }

            code = request.CustomCode;
        }
        else
        {
            do
            {
                code = CodeGenerator.Generate();
            }
            while (await db.ShortUrls.AnyAsync(s => s.Code == code));
        }

        var shortUrl = new ShortUrl { Code = code, OriginalUrl = request.OriginalUrl, ExpiresAtUtc = request.ExpiresAtUtc };
        db.ShortUrls.Add(shortUrl);
        await db.SaveChangesAsync();

        // Prime the cache right away - the very first redirect doesn't have to be a miss.
        await cache.SetAsync(code, new ShortUrlCacheEntry(shortUrl.OriginalUrl, shortUrl.ExpiresAtUtc), TimeSpan.FromMinutes(10));

        return CreatedAtAction(nameof(GetStats), new { code }, ToResponse(shortUrl));
    }

    // A JSON "what would the redirect do" endpoint - lets tests and the benchmark check cache
    // hit/miss behavior directly, without having to follow (or suppress) a real HTTP redirect.
    [HttpGet("{code}/resolve")]
    public async Task<ActionResult<ResolveResponse>> Resolve(string code)
    {
        var result = await lookup.ResolveAsync(code);
        if (!result.Found || result.Expired)
        {
            return NotFound();
        }

        return new ResolveResponse(code, result.OriginalUrl!, result.CacheHit);
    }

    [HttpGet("{code}/stats")]
    public async Task<ActionResult<ShortUrlStatsResponse>> GetStats(string code)
    {
        var shortUrl = await db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(s => s.Code == code);
        return shortUrl is null
            ? NotFound()
            : new ShortUrlStatsResponse(shortUrl.Code, shortUrl.ClickCount, shortUrl.CreatedAtUtc, shortUrl.LastAccessedAtUtc);
    }

    [HttpPut("{code}")]
    public async Task<ActionResult<ShortUrlResponse>> Update(string code, UpdateShortUrlRequest request)
    {
        var shortUrl = await db.ShortUrls.FirstOrDefaultAsync(s => s.Code == code);
        if (shortUrl is null)
        {
            return NotFound();
        }

        shortUrl.OriginalUrl = request.OriginalUrl;
        await db.SaveChangesAsync();

        // Invalidate rather than update the cache in place - the next lookup repopulates it with
        // the new value. This is the step that's easy to forget and ship a bug: update the row,
        // forget the cache, and serve the old destination for the next 10 minutes.
        await cache.RemoveAsync(code);

        return ToResponse(shortUrl);
    }

    [HttpDelete("{code}")]
    public async Task<IActionResult> Delete(string code)
    {
        var shortUrl = await db.ShortUrls.FirstOrDefaultAsync(s => s.Code == code);
        if (shortUrl is null)
        {
            return NotFound();
        }

        db.ShortUrls.Remove(shortUrl);
        await db.SaveChangesAsync();
        await cache.RemoveAsync(code);

        return NoContent();
    }

    private static ShortUrlResponse ToResponse(ShortUrl s) => new(s.Code, s.OriginalUrl, s.CreatedAtUtc, s.ExpiresAtUtc);
}
