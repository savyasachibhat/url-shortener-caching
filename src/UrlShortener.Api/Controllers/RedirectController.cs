using UrlShortener.Api.Data;
using UrlShortener.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace UrlShortener.Api.Controllers;

[ApiController]
public class RedirectController(ShortUrlLookupService lookup, IServiceScopeFactory scopeFactory, ILogger<RedirectController> logger)
    : ControllerBase
{
    // The actual short link, e.g. GET /aB3dK9x - this is what a browser hits when someone
    // pastes the short link. Deliberately not under /api - that's a plain debug/management prefix.
    [HttpGet("/{code:regex(^[[A-Za-z0-9]]{{4,16}}$)}")]
    public async Task<IActionResult> RedirectToOriginal(string code)
    {
        var result = await lookup.ResolveAsync(code);
        if (!result.Found)
        {
            return NotFound();
        }

        if (result.Expired)
        {
            return StatusCode(StatusCodes.Status410Gone);
        }

        // Recording the click shouldn't slow down the redirect itself, which is the one request
        // path this whole project is trying to keep fast. It runs in its own scope since the
        // request's scope (and its DbContext) may already be gone by the time this finishes.
        TrackClickFireAndForget(code);

        return Redirect(result.OriginalUrl!);
    }

    private void TrackClickFireAndForget(string code)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var shortUrl = await db.ShortUrls.FirstOrDefaultAsync(s => s.Code == code);
                if (shortUrl is not null)
                {
                    shortUrl.ClickCount++;
                    shortUrl.LastAccessedAtUtc = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to record a click for code {Code}", code);
            }
        });
    }
}
