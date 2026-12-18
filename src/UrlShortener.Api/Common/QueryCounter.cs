namespace UrlShortener.Api.Common;

// Scoped per-request, so each request (or benchmark run) can report exactly how many SQL
// commands it issued - the cache benchmark uses this to prove the DB load reduction, not just
// assert "the cache helps".
public class QueryCounter
{
    public int Count { get; private set; }

    public void Increment() => Count++;
}
