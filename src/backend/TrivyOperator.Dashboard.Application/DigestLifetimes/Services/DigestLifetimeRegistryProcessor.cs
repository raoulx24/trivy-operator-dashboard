using System.Collections.Frozen;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Services;

// the registry source of the digest lifetimes: check A of each tag (which digest the tag points to upstream), written
// on that upstream digest as "the registry saw the tag on it at this moment", with its platform manifests when it is
// an index whose manifests were fetched; the lifetime is created when missing (an upstream build that never ran here)
// - only a successful check A (TagCheckedAt set, the upstream digest known)
// - only the tags whose check A ran again since the last write (the moment last written per tag is kept in memory): a
//   tick writes nothing when no tag was checked
public sealed class DigestLifetimeRegistryProcessor(
    IDigestLifetimeStore store,
    ILogger<DigestLifetimeRegistryProcessor> logger
) : IImageUpdateResultsProcessor
{
    // used by one tick at a time (the ticks of the hosted service do not overlap)
    private readonly Dictionary<ImageTagKey, Timestamp> written = [];

    public async Task Process(ImageUpdateTickResults results, CancellationToken ctx = default)
    {
        // several subjects (running digests) of one tag share its check
        Dictionary<ImageTagKey, DigestLifetime> changed = [];

        foreach ((ImageUpdateSubject subject, ImageUpdateInfo info) in results.Results)
        {
            if (subject.TagKey is not { } key ||
                info.TagCheckedAt is not { } checkedAt ||
                info.UpstreamDigest is not { } upstream ||
                changed.ContainsKey(key) ||
                (written.TryGetValue(key, out Timestamp previous) && previous >= checkedAt))
            {
                continue;
            }

            changed[key] = new DigestLifetime(
                upstream,
                null,
                null,
                new Dictionary<ImageTagKey, TagSighting>
                {
                    [key] = TagSighting.SeenInRegistry(checkedAt, checkedAt),
                },
                results.IndexChildren.TryGetValue(upstream, out IReadOnlySet<Digest>? children) ? children.ToFrozenSet()
                    : DigestLifetime.NoManifests
            );
        }

        // the tags no longer kept are forgotten
        HashSet<ImageTagKey> kept = [.. results.Results.Keys.Select(static x => x.TagKey).OfType<ImageTagKey>(),];

        foreach (ImageTagKey key in written.Keys.Where(x => !kept.Contains(x)).ToArray())
        {
            written.Remove(key);
        }

        if (changed.Count == 0)
        {
            return;
        }

        await store.MergeAsync([.. changed.Values,], ctx);

        foreach ((ImageTagKey key, DigestLifetime lifetime) in changed)
        {
            written[key] = lifetime.Tags[key].RegistryLastSeenAt!.Value;
        }

        logger.LogDebug("Digest lifetimes - {count} registry checks written", changed.Count);
    }
}
