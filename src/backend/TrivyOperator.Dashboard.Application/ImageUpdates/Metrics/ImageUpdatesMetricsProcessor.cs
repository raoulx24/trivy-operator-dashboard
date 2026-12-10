using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Metrics;

// the rebuilds and newer tags metrics: each tag compared with what its previous successful checks said (kept in memory)
// - a tag seen for the first time (also every tag after a restart) is only recorded, nothing is counted
// - a check that did not succeed this tick keeps the previous value (a failure is not a change)
// - newer tags: only a None or Available check B (Incomplete may miss newer tags, so it says nothing)
// - the tags no longer kept are forgotten
public sealed class ImageUpdatesMetricsProcessor(ImageUpdatesMetrics metrics) : IImageUpdateResultsProcessor
{
    // used by one tick at a time (the ticks of the hosted service do not overlap)
    private readonly Dictionary<ImageTagKey, TagSeen> seen = [];

    public Task Process(ImageUpdateTickResults results, CancellationToken ctx = default)
    {
        HashSet<ImageTagKey> kept = [];

        // several subjects (running digests) of one tag share its checks
        foreach ((ImageUpdateSubject subject, ImageUpdateInfo info) in results.Results)
        {
            if (subject.TagKey is not { } key || !kept.Add(key))
            {
                continue;
            }

            Digest? upstream = info.TagCheckedAt is not null ? info.UpstreamDigest : null;
            NewerTags? newerTags = info.NewerTagState is NewerTagState.None or NewerTagState.Available
                ? info.NewerTags : null;

            if (!seen.TryGetValue(key, out TagSeen? previous))
            {
                seen[key] = new TagSeen(upstream, newerTags);
                continue;
            }

            if (upstream is { } current && previous.Upstream is { } before && current != before)
            {
                metrics.RecordRebuild(key);
            }

            if (newerTags is not null && previous.NewerTags is not null)
            {
                RecordNewerTag(key, "patch", previous.NewerTags.Patch, newerTags.Patch);
                RecordNewerTag(key, "minor", previous.NewerTags.Minor, newerTags.Minor);
                RecordNewerTag(key, "major", previous.NewerTags.Major, newerTags.Major);
            }

            seen[key] = new TagSeen(upstream ?? previous.Upstream, newerTags ?? previous.NewerTags);
        }

        foreach (ImageTagKey key in seen.Keys.Where(x => !kept.Contains(x)).ToArray())
        {
            seen.Remove(key);
        }

        return Task.CompletedTask;
    }

    // a newer tag of the level that was not there before, or another (newer) one than before
    private void RecordNewerTag(ImageTagKey key, string kind, ImageTag? before, ImageTag? current)
    {
        if (current is { } tag && before != tag)
        {
            metrics.RecordNewerTag(key, kind);
        }
    }

    // the last successful values of the two checks of a tag; null: never succeeded since the tag was first seen
    private sealed record TagSeen(Digest? Upstream, NewerTags? NewerTags);
}
