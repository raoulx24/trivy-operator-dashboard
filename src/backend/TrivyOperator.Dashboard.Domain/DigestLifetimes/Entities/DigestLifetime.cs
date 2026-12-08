using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;

// the lifetime of one digest, seen in the cluster, by the registry, or both; the tags are aliases over it
// - ClusterFirstSeenAt / ClusterLastSeenAt: seen in a vulnerability report (null: known only from the registry, an
//   upstream build that never ran here); the oldest running images read the first one
// - Tags: normalized (registry, repository, tag) -> sighting
// - Manifests: the platform manifests when the digest is an index (empty otherwise, or not fetched); a report holding
//   one of them shows the same build as the index
public sealed record DigestLifetime(
    Digest Digest,
    Timestamp? ClusterFirstSeenAt,
    Timestamp? ClusterLastSeenAt,
    IReadOnlyDictionary<ImageTagKey, TagSighting> Tags,
    IReadOnlySet<Digest> Manifests
)
{
    public static readonly IReadOnlySet<Digest> NoManifests = FrozenSet<Digest>.Empty;

    public bool IsSeenInCluster => ClusterFirstSeenAt is not null;

    // the latest moment any source saw it (retention)
    public Timestamp? LastSeenAt =>
        Tags.Values.Aggregate(ClusterLastSeenAt, static (last, x) => Timestamps.Max(last, x.LastSeenAt));

    // the earliest first seen, the latest last seen, the tags merged one by one (see TagSighting.Merge), the manifests
    // united (the content of a digest never changes, so they only grow when a fetch was missing)
    public DigestLifetime Merge(DigestLifetime other)
    {
        if (other.Digest != Digest)
        {
            throw new ArgumentException(
                $"Cannot merge the lifetime of {other.Digest} into the one of {Digest}.",
                nameof(other)
            );
        }

        return MergeTags(other.Tags) with
        {
            ClusterFirstSeenAt = Timestamps.Min(ClusterFirstSeenAt, other.ClusterFirstSeenAt),
            ClusterLastSeenAt = Timestamps.Max(ClusterLastSeenAt, other.ClusterLastSeenAt),
            Manifests = other.Manifests.IsSubsetOf(Manifests) ? Manifests
                : Manifests.Union(other.Manifests).ToFrozenSet(),
        };
    }

    // the given tags merged one by one (a tag not seen yet is added), the rest kept
    public DigestLifetime MergeTags(IEnumerable<KeyValuePair<ImageTagKey, TagSighting>> sightings)
    {
        Dictionary<ImageTagKey, TagSighting> tags = new(Tags);

        foreach ((ImageTagKey key, TagSighting sighting) in sightings)
        {
            tags[key] = tags.TryGetValue(key, out TagSighting? existing) ? existing.Merge(sighting) : sighting;
        }

        return this with
        {
            Tags = tags,
        };
    }
}
