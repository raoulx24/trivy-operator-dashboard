using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.FileRepository.Services.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CacheEntryBuilders.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.FileRepository.Services;

public class FileTrivyReportProvider<TTrivyReport, TEntry, TKey>(
    IExpiringResourceDictionaryCache<TKey, CacheEntry<TEntry, TKey>> cache,
    ICacheEntryBuilder<TTrivyReport, TEntry, TKey> cacheEntryBuilder,
    IFileTrivyReportService<TTrivyReport, TKey> reportService,
    ILogger<FileTrivyReportProvider<TTrivyReport, TEntry, TKey>> logger
) : IResourceProvider<TTrivyReport, TKey>, IResourceEntryProvider<TEntry, TKey>
    where TTrivyReport : class, ITrivyReport<TTrivyReport, TKey>
    where TEntry : class, IEntity<TKey>
    where TKey : notnull
{
    private static readonly ContextName DefaultContext = new();
    private readonly SemaphoreSlim refreshLock = new(1, 1);

    public async Task<IReadOnlyList<TEntry>> GetEntries(CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

        return [.. entries.Values.Select(static x => x.Entry),];
    }

    public async Task<TTrivyReport?> GetResource(TKey key, CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

        CacheEntry<TEntry, TKey>? cacheEntry = entries.GetValueOrDefault(key);

        return cacheEntry is null ? null : cacheEntryBuilder.ToEntity(cacheEntry);
    }

    public async Task<IReadOnlyList<TTrivyReport>> GetResources(CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

        return
        [
            .. entries.Values.Select(cacheEntryBuilder.ToEntity),
        ];
    }

    public async Task<IReadOnlyList<TTrivyReport>> GetResources(IEnumerable<TKey> keys, CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> reports = await EnsureCacheLoaded(ctx);
        List<TTrivyReport> result = [];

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

    public async Task<TTrivyReport?> GetResourceSummary(TKey key, CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

        CacheEntry<TEntry, TKey>? cacheEntry = entries.GetValueOrDefault(key);

        return cacheEntry is null ? null : cacheEntryBuilder.ToSummary(cacheEntry);
    }

    public async Task<IReadOnlyList<TTrivyReport>> GetResourceSummaries(CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

        return
        [
            .. entries.Values.Select(cacheEntryBuilder.ToSummary),
        ];
    }

    public async Task<IReadOnlyList<TKey>> GetResourceIds(CancellationToken ctx = default)
    {
        ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> entries = await EnsureCacheLoaded(ctx);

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

    // the entries, loaded when missing: never loaded yet, or cleared by the cache's expiration (idle or max age);
    // returned, not read again from the cache by the callers: the cache may be cleared at any moment after this
    private async Task<ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>>> EnsureCacheLoaded(CancellationToken ctx)
    {
        if (cache.TryGetValue(DefaultContext, out ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>>? cached))
        {
            return cached;
        }

        await refreshLock.WaitAsync(ctx);

        try
        {
            if (cache.TryGetValue(DefaultContext, out cached))
            {
                return cached;
            }

            logger.LogInformation("Refreshing Trivy report cache");

            IReadOnlyDictionary<TKey, TTrivyReport> aggregated = await reportService.GetReportsAsync(ctx);

            ConcurrentDictionary<TKey, CacheEntry<TEntry, TKey>> reports = new(
                Environment.ProcessorCount,
                aggregated.Count
            );

            foreach ((TKey key, TTrivyReport value) in aggregated)
            {
                reports[key] = cacheEntryBuilder.ToCacheEntry(value);
            }

            cache.Clear();

            cache[DefaultContext] = reports;

            logger.LogInformation("Trivy report cache refreshed with {ReportCount} reports", reports.Count);

            return reports;
        }
        finally
        {
            refreshLock.Release();
        }
    }
}
