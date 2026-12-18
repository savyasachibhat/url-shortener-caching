namespace UrlShortener.Api.Common;

// Scoped per-request/per-benchmark-run, so a caller can report exactly how many cache hits vs
// misses happened - the benchmark CLI mode uses this to prove the cache is doing its job, not
// just assert "it feels faster".
public class CacheMetrics
{
    public int Hits { get; private set; }
    public int Misses { get; private set; }

    public void RecordHit() => Hits++;
    public void RecordMiss() => Misses++;
}
