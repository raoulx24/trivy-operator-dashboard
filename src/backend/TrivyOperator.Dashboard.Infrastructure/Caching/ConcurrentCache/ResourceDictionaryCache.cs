using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

public class ResourceDictionaryCache<TKey, TValue>(IMetricsClient metricsClient)
    : Cache<ContextName, ConcurrentDictionary<TKey, TValue>>(metricsClient), IResourceDictionaryCache<TKey, TValue>
    where TKey : notnull
{
    protected override IEnumerable<Measurement<long>> GetCacheMeasurements()
    {
        List<Measurement<long>> measurements = [];
        measurements.AddRange(
            GetEntriesForMetrics()
                .Select(entry => new Measurement<long>(
                        entry.Value.Count,
                        new KeyValuePair<string, object?>("value_kind", "concurrent_dictionary"),
                        new KeyValuePair<string, object?>("value_type", typeof(TValue).Name),
                        new KeyValuePair<string, object?>("key_name", entry.Key)
                    )
                )
        );

        return measurements;
    }
}
