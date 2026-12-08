using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;

// one tag alias of a digest, as seen in the cluster (the vulnerability reports) and by the registry (check A of the
// image updates: the tag pointed to this digest)
// - ClusterFirstSeenAt / ClusterLastSeenAt: a report showed the digest under this tag (null: never)
// - RegistryFirstSeenAt / RegistryLastSeenAt: the registry pointed this tag at the digest (null: never); the first one
//   is a detection moment (the push happened between that check and the one before)
public sealed record TagSighting(
    Timestamp? ClusterFirstSeenAt,
    Timestamp? ClusterLastSeenAt,
    Timestamp? RegistryFirstSeenAt,
    Timestamp? RegistryLastSeenAt
)
{
    // the latest moment either source saw it
    public Timestamp? LastSeenAt => Timestamps.Max(ClusterLastSeenAt, RegistryLastSeenAt);

    public static TagSighting SeenInCluster(Timestamp firstSeenAt, Timestamp lastSeenAt) =>
        new(firstSeenAt, lastSeenAt, null, null);

    public static TagSighting SeenInRegistry(Timestamp firstSeenAt, Timestamp lastSeenAt) =>
        new(null, null, firstSeenAt, lastSeenAt);

    // each source: the earliest first seen, the latest last seen
    public TagSighting Merge(TagSighting other) =>
        new(
            Timestamps.Min(ClusterFirstSeenAt, other.ClusterFirstSeenAt),
            Timestamps.Max(ClusterLastSeenAt, other.ClusterLastSeenAt),
            Timestamps.Min(RegistryFirstSeenAt, other.RegistryFirstSeenAt),
            Timestamps.Max(RegistryLastSeenAt, other.RegistryLastSeenAt)
        );
}

internal static class Timestamps
{
    public static Timestamp? Min(Timestamp? a, Timestamp? b) =>
        a is null ? b : b is null ? a : a.Value <= b.Value ? a : b;

    public static Timestamp? Max(Timestamp? a, Timestamp? b) =>
        a is null ? b : b is null ? a : a.Value >= b.Value ? a : b;
}
