namespace TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Models;

// the value of a digest's field in the lifetimes hash (the digest is the field name)
// - ClusterFirstSeenAt / ClusterLastSeenAt: null for a digest known only from the registry
// - Tags: ordered by registry, repository and tag, Manifests ordered too, so an unchanged lifetime serializes to the
//   same text
// the fields of an older shape (registryCheckedAt, registryState, registryMovedSince, upstreamDigest) are ignored when
// read and dropped at the next write
public sealed record DigestLifetimePersistenceModel(
    DateTime? ClusterFirstSeenAt,
    DateTime? ClusterLastSeenAt,
    TagSightingPersistenceModel[] Tags,
    string[]? Manifests
);

public sealed record TagSightingPersistenceModel(
    string Registry,
    string Repository,
    string Tag,
    DateTime? ClusterFirstSeenAt,
    DateTime? ClusterLastSeenAt,
    DateTime? RegistryFirstSeenAt,
    DateTime? RegistryLastSeenAt
);
