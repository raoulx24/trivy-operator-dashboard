namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

// InMemoryCache - the expiry of the on-request caches, one per business slice
public class InMemoryCacheOptions
{
    // namespaces listed on request (no namespace watcher)
    public CacheExpirationSettings Namespaces { get; set; } = new();

    // Trivy reports listed on request for a non default context (multi-context)
    public CacheExpirationSettings MultiContextReports { get; set; } = new();

    // Trivy reports read from the file repository
    public CacheExpirationSettings FileRepositoryReports { get; set; } = new() { MaxAgeInMinutes = 60, };

    // CVE details fetched from the provider (cve.org / NVD)
    public CacheExpirationSettings CveDetails { get; set; } = new() { MaxAgeInMinutes = 1440, };

    // advisory details (not CVEs - GHSA, GO, DLA...) fetched from OSV.dev
    public CacheExpirationSettings AdvisoryDetails { get; set; } = new() { MaxAgeInMinutes = 1440, };
}
