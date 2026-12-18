using System.Net;
using System.Net.Http.Json;
using UrlShortener.Api.Models.Dtos;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace UrlShortener.Tests.Integration;

public class UrlsEndpointsTests : IAsyncLifetime
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Create_ValidUrl_PrimesCacheImmediately()
    {
        var response = await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest(
            "https://example.com/article", "created1", null));
        var created = await response.Content.ReadFromJsonAsync<ShortUrlResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("created1", created!.Code);

        // Creation already wrote the cache entry, so the very first resolve is a hit.
        var resolved = await _client.GetFromJsonAsync<ResolveResponse>("/api/urls/created1/resolve");
        Assert.True(resolved!.CacheHit);
    }

    [Fact]
    public async Task Create_DuplicateCustomCode_Returns409()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/a", "dupe1", null));

        var response = await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/b", "dupe1", null));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Resolve_UnknownCode_Returns404()
    {
        var response = await _client.GetAsync("/api/urls/doesnotexist/resolve");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_InvalidatesCache_ResolveShowsNewUrlNotStaleOne()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/old", "upd1", null));

        await _client.PutAsJsonAsync("/api/urls/upd1", new UpdateShortUrlRequest("https://example.com/new"));
        var resolved = await _client.GetFromJsonAsync<ResolveResponse>("/api/urls/upd1/resolve");

        Assert.Equal("https://example.com/new", resolved!.OriginalUrl);
    }

    [Fact]
    public async Task Delete_InvalidatesCache_ResolveReturns404Afterward()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/temp", "del1", null));

        var deleteResponse = await _client.DeleteAsync("/api/urls/del1");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var resolveResponse = await _client.GetAsync("/api/urls/del1/resolve");
        Assert.Equal(HttpStatusCode.NotFound, resolveResponse.StatusCode);
    }

    [Fact]
    public async Task Redirect_ValidCode_Returns302ToOriginalUrl()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/redirect-target", "red1", null));

        var response = await _client.GetAsync("/red1");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("https://example.com/redirect-target", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Redirect_ExpiredCode_Returns410()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest(
            "https://example.com/expired", "exp1", DateTime.UtcNow.AddDays(-1)));

        var response = await _client.GetAsync("/exp1");

        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
    }

    [Fact]
    public async Task Redirect_UnknownCode_Returns404()
    {
        var response = await _client.GetAsync("/doesnotexist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetStats_NewlyCreatedUrl_StartsAtZeroClicks()
    {
        await _client.PostAsJsonAsync("/api/urls", new CreateShortUrlRequest("https://example.com/stats", "stats1", null));

        var stats = await _client.GetFromJsonAsync<ShortUrlStatsResponse>("/api/urls/stats1/stats");

        Assert.Equal(0, stats!.ClickCount);
        Assert.Null(stats.LastAccessedAtUtc);
    }
}
