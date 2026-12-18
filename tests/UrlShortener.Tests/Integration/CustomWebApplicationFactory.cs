using UrlShortener.Api.Common;
using UrlShortener.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace UrlShortener.Tests.Integration;

// Swaps SQL Server for a uniquely-named InMemory database, and Redis for
// AddDistributedMemoryCache() - a real in-process implementation of the same IDistributedCache
// interface (same TTL semantics, same get/set/remove behavior), so the cache-aside logic being
// tested is identical to what runs against real Redis. No live Redis needed to run `dotnet test`.
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"UrlShortenerTests-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>((sp, options) =>
                options.UseInMemoryDatabase(_databaseName).AddInterceptors(sp.GetRequiredService<QueryCounterInterceptor>()));

            services.RemoveAll<IDistributedCache>();
            services.AddDistributedMemoryCache();
        });
    }
}
