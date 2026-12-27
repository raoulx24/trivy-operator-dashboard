using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.EventProcessors.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.KubernetesEventProcessors;

// the cluster source of the digest lifetimes: each vulnerability report seen (added, modified, initial) records its
// digest and the tags of its occurrences, seen at the report's moment (LastSeenAt, as the history did); the digests of
// the image references that cannot be parsed are recorded without that tag
// a report seen again is not written again (the initial events of every restart and watcher reconnect): the first and
// the last moment written per digest are kept in memory; an older report that arrives later moves the first one back
public sealed class DigestLifetimeCollector(IDigestLifetimeStore store, ILogger<DigestLifetimeCollector> logger)
    : IKubernetesEventProcessor<VulnerabilityReport, Digest>
{
    // (digest, its tags as one text) -> the moments written; the same digest can come again with other tags
    private readonly ConcurrentDictionary<(Digest Digest, string Tags), (Timestamp First, Timestamp Last)> written =
        new();

    public async Task ProcessEvent(
        KubernetesEvent<VulnerabilityReport, Digest> kubernetesEvent,
        CancellationToken ctx = default
    )
    {
        switch (kubernetesEvent.PipelineEventType)
        {
            case PipelineEventType.Added:
            case PipelineEventType.Modified:
            case PipelineEventType.InitialAdded:
                await HandleUpsert(kubernetesEvent, ctx);
                break;
            case PipelineEventType.Initialized:
            case PipelineEventType.Deleted:
            case PipelineEventType.Error:
            case PipelineEventType.Flushed:
            case PipelineEventType.Bookmark:
            case PipelineEventType.WatcherConnected:
            case PipelineEventType.Throttled:
            case PipelineEventType.Skipped:
                break;
            case PipelineEventType.Unknown:
            default:
                logger.LogWarning(
                    "Unknown event type {eventType} for {kubernetesObjectType}",
                    kubernetesEvent.PipelineEventType,
                    nameof(VulnerabilityReport)
                );
                break;
        }
    }

    private async Task HandleUpsert(KubernetesEvent<VulnerabilityReport, Digest> kubernetesEvent, CancellationToken ctx)
    {
        VulnerabilityReport? report = kubernetesEvent.Resource;

        if (report is null || !report.ImageDigest.IsValid)
        {
            return;
        }

        Timestamp seenAt = report.LastSeenAt;
        Dictionary<ImageTagKey, TagSighting> tags = [];

        foreach (ReportImageOccurrence occurrence in report.Occurrences)
        {
            if (ImageUpdateSubject.TryFrom(occurrence.ImageMeta, report.ImageDigest, out ImageUpdateSubject subject) &&
                subject.TagKey is { } key)
            {
                tags[key] = TagSighting.SeenInCluster(seenAt, seenAt);
            }
        }

        (Digest, string) writtenKey = (report.ImageDigest,
            string.Join('|', tags.Keys.Select(static x => x.ToString()).Order(StringComparer.Ordinal)));

        bool isWritten = written.TryGetValue(writtenKey, out (Timestamp First, Timestamp Last) moments);

        if (isWritten && moments.First <= seenAt && seenAt <= moments.Last)
        {
            return;
        }

        await store.MergeAsync(
            [new DigestLifetime(report.ImageDigest, seenAt, seenAt, tags, DigestLifetime.NoManifests),],
            ctx
        );

        written[writtenKey] = isWritten
            ? (seenAt < moments.First ? seenAt : moments.First, seenAt > moments.Last ? seenAt : moments.Last)
            : (seenAt, seenAt);
    }
}
