using TrivyOperator.Dashboard.Application.Metrics.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

// a plain cache that clears itself when idle or too old (no per entry expiration - see CacheExpiration)
public class ExpiringCache<TKey, TValue> : Cache<TKey, TValue>, IDisposable
    where TKey : notnull
{
    private readonly CacheExpiration expiration;

    public ExpiringCache(IMetricsClient metricsClient, CacheExpirationSettings settings)
        : base(metricsClient)
    {
        expiration = new CacheExpiration(settings, Clear, TimeProvider.System);
    }

    public void Dispose() => expiration.Dispose();

    protected override void OnAccess() => expiration.OnAccess();

    protected override void OnClear() => expiration.OnClear();
}
