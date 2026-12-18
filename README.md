# URL Shortener — Caching

A URL shortener built with ASP.NET Core 10, SQL Server, and Redis. This is project 4 of a [backend portfolio](../../ROADMAP.md). The point of this project is caching itself: the cache-aside pattern, cache invalidation on writes, TTLs, and real measured numbers showing what caching actually buys you (and what it doesn't).

## What this project shows

- **The cache-aside pattern.** A lookup checks the cache first. On a hit, the database is never touched. On a miss, it reads the database, saves the result in the cache with a TTL, and returns it. One shared service (`ShortUrlLookupService`) implements this once and is used by the real redirect endpoint, a debug endpoint, and the benchmark — so all three are provably doing the exact same lookup.
- **Cache invalidation on every write.** Updating a link's destination or deleting it removes the cache entry immediately. This is the easy step to forget — update the database, forget the cache, and the old destination keeps being served for the next 10 minutes. Tests prove this doesn't happen here.
- **Negative caching.** A lookup for a code that doesn't exist also gets cached (briefly - 1 minute), so repeatedly hitting a bad or mistyped code doesn't hit the database every single time. This is a real technique with a name ("cache penetration" protection), not something made up for this project.
- **Click tracking kept off the hot path.** A redirect's response doesn't wait for the click count to be saved — that update runs in the background, in its own scope, after the redirect has already been returned. The one request path this whole project is trying to keep fast doesn't get slowed down by a side effect.
- **Real measured numbers** for what caching changes, including an honest surprise - see below.

## The benchmark (real numbers)

Run with `dotnet run -- cache-benchmark 500` against a real SQL Server LocalDB and a real Redis (running in WSL for this test, no Docker needed — see "Running locally"). The question: look up the same short code repeatedly — once with no cache at all (every call hits the database directly), once through the real cache-aside path.

**Sequential, 500 lookups in a row:**

```
No cache:   500 DB queries, 133.8 ms total, 0.268 ms/lookup
With cache: 1 DB query,     174.6 ms total, 0.349 ms/lookup  (499 hits, 1 miss)
```

The honest surprise: **per-lookup, the cached version was not faster here.** The seeded table only has a handful of rows, SQL Server LocalDB keeps it entirely in memory, and a single indexed lookup on localhost is already about as fast as a database query can be. Redis adds its own round trip (here, over WSL's network bridge) plus JSON serialization, and on a query that was already sub-millisecond, that overhead shows up more than it saves. The query count still dropped from 500 to 1 — caching unquestionably reduced load on the database — but that's a different claim than "every single request got faster", and a results page that only showed the query-count win without mentioning this would be hiding something a real investigation would catch.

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

You need the .NET 10 SDK, SQL Server LocalDB (no setup needed, same as earlier projects), and a running Redis. This project's Redis ran inside WSL for development:

```bash
wsl --install -d Ubuntu          # one-time, if you don't already have a WSL distro
wsl -d Ubuntu -- sudo apt-get install -y redis-server
wsl -d Ubuntu -- sudo service redis-server start
```

WSL2 forwards `localhost` automatically, so the app's default connection string (`localhost:6379`) reaches it from Windows with no extra configuration. If Redis isn't running, the app still starts (`abortConnect=false` in the connection string) — cache operations just fail individually and every lookup falls through to the database, which is the same "ready to connect, don't require it" approach used for SQL Server in earlier projects.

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
