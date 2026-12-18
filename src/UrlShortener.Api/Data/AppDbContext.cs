using UrlShortener.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace UrlShortener.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ShortUrl> ShortUrls => Set<ShortUrl>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<ShortUrl>(e =>
        {
            e.HasIndex(s => s.Code).IsUnique();
            e.Property(s => s.Code).HasMaxLength(16);
            e.Property(s => s.OriginalUrl).HasMaxLength(2048);
        });
    }
}
