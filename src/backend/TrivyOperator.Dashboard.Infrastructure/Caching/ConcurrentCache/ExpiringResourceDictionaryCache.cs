using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

// a per context cache that clears itself when idle or too old (no per entry expiration - see CacheExpiration)
public class ExpiringResourceDictionaryCache<TKey, TValue> : ResourceDictionaryCache<TKey, TValue>, IDisposable,
    IExpiringResourceDictionaryCache<TKey, TValue>
    where TKey : notnull
{
    private readonly CacheExpiration expiration;

    public ExpiringResourceDictionaryCache(IMetricsClient metricsClient, CacheExpirationSettings settings)
        : base(metricsClient)
    {
        expiration = new CacheExpiration(settings, Clear, TimeProvider.System);
    }

    public void Dispose() => expiration.Dispose();

    protected override void OnAccess() => expiration.OnAccess();

    protected override void OnClear() => expiration.OnClear();
}
