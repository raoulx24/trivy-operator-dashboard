using k8s;
using k8s.Models;
using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CacheEntryBuilders.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.PersistenceAggregators.Abstracts;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.Providers;

public class KubernetesResourceProvider<TKubernetesObject, TResource, TEntry, TKey>(
    IExpiringResourceDictionaryCache<TKey, CacheEntry<TEntry, TKey>> cache,
    ICacheEntryBuilder<TResource, TEntry, TKey> cacheEntryBuilder,
    IKubernetesResourceService<TKubernetesObject> resourceService,
    IKubernetesContextResolver contextResolver,
    IResourceAggregator<TKubernetesObject, TResource, TKey> aggregator,
    ILogger<KubernetesResourceProvider<TKubernetesObject, TResource, TEntry, TKey>> logger
) : IExpiringResourceProvider<TResource, TKey>, IResourceEntryProvider<TEntry, TKey>
    where TKubernetesObject : IKubernetesObject<V1ObjectMeta>
    where TResource : class, IEntity<TKey>
    where TEntry : class, IEntity<TKey>
    where TKey : notnull
{
    // one refresh at a time by design. if multiple Kubernetes contexts are used concurrently,
    // this may be replaced with per-context locks
    private readonly SemaphoreSlim refreshLock = new(1, 1);

    public async Task<TResource?> GetResource(TKey key, CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        CacheEntry<TEntry, TKey>? cacheEntry = entries.GetValueOrDefault(key);

        return cacheEntry is null ? null : cacheEntryBuilder.ToEntity(cacheEntry);
    }

    public async Task<IReadOnlyList<TResource>> GetResources(CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        return
        [
            .. entries.Values.Select(cacheEntryBuilder.ToEntity),
        ];
    }

    public async Task<IReadOnlyList<TResource>> GetResources(IEnumerable<TKey> keys, CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> reports = await EnsureCacheLoaded(contextName, ctx);
        List<TResource> result = [];

        foreach (TKey key in keys)
        {
            ctx.ThrowIfCancellationRequested();

            if (reports.TryGetValue(key, out CacheEntry<TEntry, TKey>? entry))
            {
                result.Add(cacheEntryBuilder.ToEntity(entry));
            }
        }

        return result;
    }

    public async Task<TResource?> GetResourceSummary(TKey key, CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        CacheEntry<TEntry, TKey>? cacheEntry = entries.GetValueOrDefault(key);

        return cacheEntry is null ? null : cacheEntryBuilder.ToSummary(cacheEntry);
    }

    public async Task<IReadOnlyList<TResource>> GetResourceSummaries(CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        return
        [
            .. entries.Values.Select(cacheEntryBuilder.ToSummary),
        ];
    }

    public async Task<IReadOnlyList<TKey>> GetResourceIds(CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        return [.. entries.Keys,];
    }

    public async Task Clear(CancellationToken ctx = default)
    {
        await refreshLock.WaitAsync(ctx);

        try
        {
            cache.Clear();
        }
        finally
        {
            refreshLock.Release();
        }
    }

    public async Task<IReadOnlyList<TEntry>> GetEntries(CancellationToken ctx = default)
    {
        _ = contextResolver.TryGetCurrentContext(out ContextName contextName);
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(contextName, ctx);

        return [.. entries.Values.Select(static x => x.Entry),];
    }

    // the context's entries, loaded when missing: never loaded yet, or cleared by the cache's expiration (idle or max age)
    // returned, not read again from the cache by the callers: the cache may be cleared at any moment after this
    private async Task<ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>>> EnsureCacheLoaded(
        ContextName context,
        CancellationToken ctx
    )
    {
        if (cache.TryGetValue(context, out ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>>? cached))
        {
            return cached;
        }

        await refreshLock.WaitAsync(ctx);

        try
        {
            if (cache.TryGetValue(context, out cached))
            {
                return cached;
            }

            logger.LogInformation("Refreshing Kubernetes resource cache for context {Context}", context);

            IList<TKubernetesObject> resources = await resourceService.GetResources(ctx);

            IReadOnlyDictionary<TKey, TResource> aggregated = aggregator.Aggregate(resources, ctx);

            ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> reports = new(
                Environment.ProcessorCount,
                aggregated.Count
            );

            foreach ((TKey key, TResource value) in aggregated)
            {
                reports[key] = cacheEntryBuilder.ToCacheEntry(value);
            }

            cache[context] = reports;

            logger.LogInformation(
                "Kubernetes resource cache refreshed with {ReportCount} reports for context {Context}",
                reports.Count,
                context
            );

            return reports;
        }
        finally
        {
            refreshLock.Release();
        }
    }
}
