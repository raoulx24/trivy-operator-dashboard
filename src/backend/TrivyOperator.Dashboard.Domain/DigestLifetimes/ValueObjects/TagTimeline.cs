using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;

// who saw a build first
public enum DriftSource
{
    Registry,
    Cluster,
}

// one tag alias over time, derived from the digest lifetimes (nothing stored), see TagTimelineBuilder
// - Builds: ordered by FirstSeenAt; every build but the first one is a drift unless it changed nothing that runs here
// - UpstreamCurrent: the build the registry saw last under the tag (null: never checked)
// - UpstreamAhead: UpstreamCurrent does not run here (a rebuild not picked up, e.g. behind a pull through cache)
// - MixedRunning: 2+ builds of the tag run now, as far as the reports know (the builds awaiting a rescan not counted)
// - AwaitingRescan: one of its builds awaits a rescan (see TagBuild)
public sealed record TagTimeline(
    ImageTagKey Tag,
    bool IsFloating,
    IReadOnlyList<TagBuild> Builds,
    TagBuild? UpstreamCurrent,
    bool UpstreamAhead,
    bool MixedRunning,
    bool AwaitingRescan
);

// one build of a tag: a registry digest (an index with the platform manifests the reports may hold, or a single
// manifest), or a digest seen only in the cluster
// - Digest: the registry digest when known, else the cluster digest
// - ClusterDigests: the digests the reports held for it under the tag (the digest itself, or its manifests)
// - FirstSeenAt: the earlier of RegistryFirstSeenAt and ClusterFirstSeenAt, FoundBy says which (the cluster on a tie)
// - IsDrift: not the tag's first build, and not only digests an earlier build already showed (an index rebuilt for
//   another platform than the one running here)
// - AwaitingRescan: it runs, but a later build already ran here and its last report is older than that build: the
//   workloads that still show it were not scanned since the rebuild, so whether they still run it is not known yet
//   (they may run the newer build already; the next scan tells)
public sealed record TagBuild(
    Digest Digest,
    IReadOnlySet<Digest> ClusterDigests,
    Timestamp FirstSeenAt,
    DriftSource FoundBy,
    Timestamp? RegistryFirstSeenAt,
    Timestamp? RegistryLastSeenAt,
    Timestamp? ClusterFirstSeenAt,
    Timestamp? ClusterLastSeenAt,
    bool IsRunning,
    bool IsDrift,
    bool AwaitingRescan
);
