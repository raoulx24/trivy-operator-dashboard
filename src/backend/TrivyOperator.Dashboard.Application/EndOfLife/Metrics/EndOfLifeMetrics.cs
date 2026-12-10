using System.Diagnostics.Metrics;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.Services;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Metrics;

// the base OS metrics: the running images (digests of the namespaced vulnerability reports) per support phase of
// their OS (see EolLifecycle), per context
// - a snapshot recomputed by the end of life tick (Refresh); the gauge only returns it (its callback is synchronous
//   and runs on every scrape): the values lag by one tick at most, and are empty until the first tick
// - every state is reported for every context, zeros included, so the series do not vanish
// images: null when the namespaced vulnerability reports are not enabled (nothing is reported then)
public sealed class EndOfLifeMetrics
{
    private static readonly EolLifecycleState[] States = Enum.GetValues<EolLifecycleState>();

    private readonly IDetailReferenceProvider<EolImage>? images;
    private readonly ICache<EolSubject, EolInfo> eolInfos;
    private volatile Measurement<long>[] snapshot = [];

    public EndOfLifeMetrics(
        MetricsMeter metricsMeter,
        IDetailReferenceProvider<EolImage>? images,
        ICache<EolSubject, EolInfo> eolInfos
    )
    {
        this.images = images;
        this.eolInfos = eolInfos;

        metricsMeter.Meter.CreateObservableGauge(
            $"{metricsMeter.Prefix}.end_of_life.base_os.images",
            () => snapshot,
            "images",
            "The running images by the support phase of their OS (eol, eoas, supported, unknown), per context."
        );
    }

    public async Task Refresh(CancellationToken ctx = default)
    {
        if (images is null)
        {
            return;
        }

        IReadOnlyDictionary<ContextName, IReadOnlySet<EolImage>> referenced = await images.GetReferencedIds(ctx);
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        List<Measurement<long>> measurements = [];

        foreach ((ContextName contextName, IReadOnlySet<EolImage> contextImages) in referenced)
        {
            Dictionary<EolSubject, EolLifecycleState> stateBySubject = [];
            Dictionary<EolLifecycleState, long> counts = States.ToDictionary(static x => x, static _ => 0L);

            // one image per digest: a report has one OS
            foreach (EolImage image in contextImages)
            {
                if (!stateBySubject.TryGetValue(image.Subject, out EolLifecycleState state))
                {
                    state = EolLifecycle.StateOf(eolInfos.GetValueOrDefault(image.Subject), today);
                    stateBySubject[image.Subject] = state;
                }

                counts[state]++;
            }

            string? contextLabel = contextName.IsUnset ? null : contextName.Value;

            measurements.AddRange(
                counts.Select(x => new Measurement<long>(
                        x.Value,
                        new KeyValuePair<string, object?>("context_name", contextLabel),
                        new KeyValuePair<string, object?>("state", x.Key.ToString().ToLowerInvariant())
                    )
                )
            );
        }

        snapshot = [.. measurements,];
    }
}
