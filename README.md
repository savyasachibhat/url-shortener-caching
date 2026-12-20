# URL Shortener — Caching

A URL shortener built with ASP.NET Core 10, SQL Server, and Redis. This is project 4 of a [backend portfolio](../../ROADMAP.md). The point of this project is caching itself: the cache-aside pattern, cache invalidation on writes, TTLs, and real measured numbers showing what caching actually buys you (and what it doesn't).

## What this project shows

- **The cache-aside pattern.** A lookup checks the cache first. On a hit, the database is never touched. On a miss, it reads the database, saves the result in the cache with a TTL, and returns it. One shared service (`ShortUrlLookupService`) implements this once and is used by the real redirect endpoint, a debug endpoint, and the benchmark — so all three are provably doing the exact same lookup.
- **Cache invalidation on every write.** Updating a link's destination or deleting it removes the cache entry immediately. This is the easy step to forget — update the database, forget the cache, and the old destination keeps being served for the next 10 minutes. Tests prove this doesn't happen here.
- **Negative caching.** A lookup for a code that doesn't exist also gets cached (briefly - 1 minute), so repeatedly hitting a bad or mistyped code doesn't hit the database every single time. This is a real technique with a name ("cache penetration" protection), not something made up for this project.
- **Click tracking kept off the hot path.** A redirect's response doesn't wait for the click count to be saved — that update runs in the background, in its own scope, after the redirect has already been returned. The one request path this whole project is trying to keep fast doesn't get slowed down by a side effect.
- **Real measured numbers** for what caching changes, including an honest surprise - see below.

## The benchmark (real numbers)

Run with `dotnet run -- cache-benchmark 500` against a real SQL Server LocalDB and a real local Redis server (see "Running locally" — Memurai Developer on Windows, Redis via Docker, or Redis on Linux/macOS/WSL). The question: look up the same short code repeatedly — once with no cache at all (every call hits the database directly), once through the real cache-aside path.

**Sequential, 500 lookups in a row:**

```
No cache:   500 DB queries, 133.8 ms total, 0.268 ms/lookup
With cache: 1 DB query,     174.6 ms total, 0.349 ms/lookup  (499 hits, 1 miss)
```

The honest surprise: **per-lookup, the cached version was not faster here.** The seeded table only has a handful of rows, SQL Server LocalDB keeps it entirely in memory, and a single indexed lookup on localhost is already about as fast as a database query can be. Redis adds its own round trip plus JSON serialization, and on a query that was already sub-millisecond, that overhead shows up more than it saves. The query count still dropped from 500 to 1 — caching unquestionably reduced load on the database — but that's a different claim than "every single request got faster", and a results page that only showed the query-count win without mentioning this would be hiding something a real investigation would catch.

**Concurrent, 200 requests at once (cache already warm — the realistic case for a popular link):**

```
No cache:   68.2 ms for all 200 to finish
With cache: 18.1 ms for all 200 to finish
```

**About 3.8x faster.** This is where caching actually earns its keep: 200 requests competing for SQL Server's connection pool queue up behind each other, while 200 Redis reads don't contend with anything close to as much. The lesson from running both benchmarks together: caching's real benefit on a small, fast, local database isn't "each request is faster" — it's "the database stops being a bottleneck once a lot of requests want the same popular thing at once." That's also exactly when caching matters most in production.

### How to reproduce this

```bash
cd src/UrlShortener.Api
dotnet run -- cache-benchmark 500
```

## Running locally

You need the .NET 10 SDK, SQL Server LocalDB (no setup needed, same as earlier projects), and a running Redis-compatible server on `localhost:6379`.

**Option 1 — Memurai Developer (recommended native Windows install):**
```bash
winget install --exact --id Memurai.MemuraiDeveloper
```
*(If the MSI installer reports `SFXCA: Failed to create temp directory`, run the installer from an Administrator prompt or right-click the `.msi`.)* Memurai runs as a Windows service on `localhost:6379`.

**Option 2 — Docker:**
```bash
docker run -d --name redis -p 6379:6379 redis:7
```

If Redis isn't running, the app still starts (`abortConnect=false` in the connection string) — cache operations just fail individually and every lookup falls through to the database, which is the same "ready to connect, don't require it" approach used for SQL Server in earlier projects.

```bash
cd src/UrlShortener.Api
dotnet run
```

Try it at `/swagger`. A handful of demo links are seeded automatically, including one expired one (`oldsale1`) to show the 410 Gone behavior.

## API

| Method | Route | What it does |
|---|---|---|
| POST | `/api/urls` | Create a short link (optional custom code, optional expiry) |
| GET | `/{code}` | The real redirect — 302 to the original URL, 404 if unknown, 410 if expired |
| GET | `/api/urls/{code}/resolve` | Same lookup as the redirect, as JSON — reports whether it was a cache hit |
| GET | `/api/urls/{code}/stats` | Click count, created date, last accessed date |
| PUT | `/api/urls/{code}` | Change where a code points — invalidates the cache |
| DELETE | `/api/urls/{code}` | Delete a short link — invalidates the cache |

## Tests

```bash
dotnet test
```

12 tests covering creation (including cache priming on create), duplicate codes, the full update/delete invalidation story, redirect behavior (valid, expired, unknown), and stats. These run against EF Core's InMemory database and `AddDistributedMemoryCache()` — a real implementation of the same cache interface Redis uses, with the same TTL and get/set/remove semantics, so no live Redis is needed to run the suite.

## Tools, packages & software

**Software & runtime**

| Item | Version | Why it's used |
|---|---|---|
| .NET SDK / ASP.NET Core | `net10.0` | Builds and runs the API and cache benchmark command |
| SQL Server LocalDB | Local dev | Stores short URLs, click stats, and expiry dates |
| Memurai Developer (or Redis via Docker) | Redis-compatible / `redis:7` | Native Windows Redis-compatible server (`localhost:6379`) used as the distributed cache |
| `dotnet-ef` (local tool) | `10.0.1` | Creates and applies database migrations for this repo only (see `dotnet-tools.json`) |

**Backend packages**

| Package | Version | Why it's used |
|---|---|---|
| `Microsoft.Extensions.Caching.StackExchangeRedis` | `10.0.1` | Connects ASP.NET Core's `IDistributedCache` interface directly to Redis |
| `Microsoft.EntityFrameworkCore.SqlServer` | `10.0.1` | Connects Entity Framework Core to SQL Server |
| `Microsoft.EntityFrameworkCore.Design` | `10.0.1` | Lets `dotnet-ef` generate migrations from our C# models |
| `Swashbuckle.AspNetCore` | `11.0.1` | Serves Swagger UI to create links and inspect cache hits/misses |
| `System.Security.Cryptography.Pkcs` | `9.0.23` | Explicit version pin for cryptographic support needed by SQL Server libraries |

**Testing packages**

| Package | Version | Why it's used |
|---|---|---|
| `xunit` | `2.9.3` | Runs unit and integration tests for caching, TTLs, and invalidation |
| `xunit.runner.visualstudio` | `3.1.4` | Lets `dotnet test` and Visual Studio discover and run xUnit tests |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Core test runner platform used by `dotnet test` |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | Boots the real API in memory with `AddDistributedMemoryCache()` instead of live Redis |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Replaces SQL Server during tests so `dotnet test` needs no real database |
| `coverlet.collector` | `6.0.4` | Collects code coverage data when running tests |

## Folder structure

```
backend/
  UrlShortener.slnx
  dotnet-tools.json
  src/UrlShortener.Api/
    Common/              # cache abstraction, negative-cache entry, query counter
    Controllers/
    Data/                 # DbContext, seeder, migrations
    Models/
      Entities/
      Dtos/
    Services/             # the one cache-aside lookup, shared by every caller
  tests/UrlShortener.Tests/
    Unit/
    Integration/
```

## Next steps (not yet done)

Docker, automatic testing on every push (CI/CD), and putting this online with a live link — still to do for every project in the portfolio, see [ROADMAP.md](../../ROADMAP.md).
