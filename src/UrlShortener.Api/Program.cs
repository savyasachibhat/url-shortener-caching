using System.Diagnostics;
using UrlShortener.Api.Common;
using UrlShortener.Api.Data;
using UrlShortener.Api.Models.Entities;
using UrlShortener.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddScoped<QueryCounter>();
builder.Services.AddScoped<QueryCounterInterceptor>();
builder.Services.AddScoped<CacheMetrics>();
builder.Services.AddScoped<IShortUrlCache, DistributedShortUrlCache>();
builder.Services.AddScoped<ShortUrlLookupService>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
        .AddInterceptors(sp.GetRequiredService<QueryCounterInterceptor>()));

// AbortOnConnectFail=false lets the app start even if Redis isn't reachable yet - cache
// operations fail individually (falling through to the database) instead of crashing startup.
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName = "urlshortener:";
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "URL Shortener (Caching)", Version = "v1" }));

var app = builder.Build();

// CLI-only benchmark mode - doesn't start the web server. Compares N lookups of the same short
// code with no cache at all against N lookups through the real cache-aside lookup service.
if (args is ["cache-benchmark", ..])
{
    var iterations = args.Length > 1 ? int.Parse(args[1]) : 500;
    const string benchmarkCode = "bench001";

    using (var seedScope = app.Services.CreateScope())
    {
        var seedDb = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await seedDb.Database.MigrateAsync();
        await DbSeeder.SeedAsync(seedDb);

        if (!await seedDb.ShortUrls.AnyAsync(s => s.Code == benchmarkCode))
        {
            seedDb.ShortUrls.Add(new ShortUrl { Code = benchmarkCode, OriginalUrl = "https://example.com/popular-link" });
            await seedDb.SaveChangesAsync();
        }

        var cache = seedScope.ServiceProvider.GetRequiredService<IShortUrlCache>();
        await cache.RemoveAsync(benchmarkCode); // make sure scenario 2 starts from a true miss
    }

    double noCacheMs;
    int noCacheQueries;
    using (var noCacheScope = app.Services.CreateScope())
    {
        var db = noCacheScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var counter = noCacheScope.ServiceProvider.GetRequiredService<QueryCounter>();

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            _ = await db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(s => s.Code == benchmarkCode);
        }
        sw.Stop();

        noCacheMs = sw.Elapsed.TotalMilliseconds;
        noCacheQueries = counter.Count;
    }

    double cachedMs;
    int cachedQueries;
    int cacheHits;
    int cacheMisses;
    using (var cachedScope = app.Services.CreateScope())
    {
        var lookup = cachedScope.ServiceProvider.GetRequiredService<ShortUrlLookupService>();
        var counter = cachedScope.ServiceProvider.GetRequiredService<QueryCounter>();
        var metrics = cachedScope.ServiceProvider.GetRequiredService<CacheMetrics>();

        var sw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            await lookup.ResolveAsync(benchmarkCode);
        }
        sw.Stop();

        cachedMs = sw.Elapsed.TotalMilliseconds;
        cachedQueries = counter.Count;
        cacheHits = metrics.Hits;
        cacheMisses = metrics.Misses;
    }

    Console.WriteLine($"Sequential, {iterations} iterations:");
    Console.WriteLine($"  No cache:   {noCacheQueries} DB queries, {noCacheMs:F1} ms total, {noCacheMs / iterations:F3} ms/lookup");
    Console.WriteLine($"  With cache: {cachedQueries} DB queries, {cacheHits} cache hits, {cacheMisses} cache misses, " +
        $"{cachedMs:F1} ms total, {cachedMs / iterations:F3} ms/lookup");

    // The sequential numbers above mostly prove the query-count drop - on a tiny local table,
    // SQL Server is already so fast that raw per-call latency doesn't move much. Caching's real
    // latency win shows up under concurrency, where every "no cache" request competes for a
    // limited DB connection pool and every "with cache" request (once warm) doesn't touch the
    // database at all. This simulates a popular link already being warm in the cache.
    const int concurrency = 200;

    double noCacheConcurrentMs;
    using (var concurrentNoCacheScope = app.Services.CreateScope())
    {
        var scopeFactory = concurrentNoCacheScope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        var sw = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, concurrency).Select(async _ =>
        {
            using var callScope = scopeFactory.CreateScope();
            var db = callScope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ShortUrls.AsNoTracking().FirstOrDefaultAsync(s => s.Code == benchmarkCode);
        }));
        sw.Stop();
        noCacheConcurrentMs = sw.Elapsed.TotalMilliseconds;
    }

    double cachedConcurrentMs;
    using (var concurrentCachedScope = app.Services.CreateScope())
    {
        var scopeFactory = concurrentCachedScope.ServiceProvider.GetRequiredService<IServiceScopeFactory>();
        var sw = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, concurrency).Select(async _ =>
        {
            using var callScope = scopeFactory.CreateScope();
            var lookup = callScope.ServiceProvider.GetRequiredService<ShortUrlLookupService>();
            await lookup.ResolveAsync(benchmarkCode);
        }));
        sw.Stop();
        cachedConcurrentMs = sw.Elapsed.TotalMilliseconds;
    }

    Console.WriteLine($"Concurrent, {concurrency} requests at once (cache already warm):");
    Console.WriteLine($"  No cache:   {noCacheConcurrentMs:F1} ms total for all {concurrency} to finish");
    Console.WriteLine($"  With cache: {cachedConcurrentMs:F1} ms total for all {concurrency} to finish");
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Migrations are written for SQL Server specifically. Tests run against a different
        // relational provider (see CustomWebApplicationFactory if one is needed later) - it builds
        // its schema straight from the current model.
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.SqlServer")
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        await DbSeeder.SeedAsync(db);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex,
            "Could not migrate/seed the database. The API will still start, but URL endpoints will fail " +
            "until a reachable SQL Server connection string is configured and migrations are applied.");
    }
}

app.Run();

public partial class Program;
