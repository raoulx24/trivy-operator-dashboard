namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;

// marker: a resource dictionary cache that clears itself (see CacheExpiration) - its readers load what is missing
public interface IExpiringResourceDictionaryCache<TKey, TValue> : IResourceDictionaryCache<TKey, TValue>
    where TKey : notnull;
