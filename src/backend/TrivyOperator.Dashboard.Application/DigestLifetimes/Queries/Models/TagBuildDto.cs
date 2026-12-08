using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Queries.Models;

// one build of a tag (see TagTimelineBuilder): a registry digest (an index, or a single manifest) with the digests the
// reports held for it, or a digest seen only in the cluster; shared by the Rebuilds widget and the image updates page
// - FirstSeenAt: the earlier of the registry and cluster first seen moments; FoundBy (the name of DriftSource) says which
// - the registry moments: the registry pointed the tag at it (the first one is a detection moment, at most one check
//   interval after the push); the cluster moments: a report showed it under the tag
// - IsDrift: not the tag's first build (FirstSeenAt is then the drift moment)
// - AwaitingRescan: it runs as far as the reports know, but they are older than a later build that already ran here (the
//   next scan tells whether it still runs)
public sealed record TagBuildDto(
    string Digest,
    IReadOnlyList<string> ClusterDigests,
    DateTime FirstSeenAt,
    string FoundBy,
    DateTime? RegistryFirstSeenAt,
    DateTime? RegistryLastSeenAt,
    DateTime? ClusterFirstSeenAt,
    DateTime? ClusterLastSeenAt,
    bool IsRunning,
    bool IsDrift,
    bool AwaitingRescan
);

public static class TagBuildDtoExtensions
{
    public static TagBuildDto ToTagBuildDto(this TagBuild build) =>
        new(
            build.Digest.Value,
            [.. build.ClusterDigests.Select(static x => x.Value).Order(StringComparer.Ordinal),],
            build.FirstSeenAt.Value,
            build.FoundBy.ToString(),
            build.RegistryFirstSeenAt?.Value,
            build.RegistryLastSeenAt?.Value,
            build.ClusterFirstSeenAt?.Value,
            build.ClusterLastSeenAt?.Value,
            build.IsRunning,
            build.IsDrift,
            build.AwaitingRescan
        );
}
