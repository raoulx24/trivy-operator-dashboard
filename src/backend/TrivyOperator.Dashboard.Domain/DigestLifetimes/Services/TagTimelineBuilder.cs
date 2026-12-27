using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.DigestLifetimes.Services;

// the tag timelines (one per tag alias with something running), from the digest lifetimes
// per tag:
// - the registry builds: the digests the registry pointed the tag at; each one takes the cluster digests of the tag that
//   are itself or among its manifests (a cluster digest can belong to several, when an index was rebuilt for another
//   platform only)
// - every other cluster digest of the tag is a build of its own (seen only in the cluster: registry not checked, or
//   the build is older than the registry data)
// no window here: the caller filters; ordered by tag
// the builds are in the order of their first moment; when it is the same (an index rebuilt for another platform has
// the cluster digests of the old one), in the order the registry had them
public static class TagTimelineBuilder
{
    public static IReadOnlyList<TagTimeline> Build(
        IReadOnlyDictionary<Digest, DigestLifetime> lifetimes,
        IReadOnlySet<Digest> running
    )
    {
        Dictionary<ImageTagKey, List<(DigestLifetime Lifetime, TagSighting Sighting)>> byTag = [];

        foreach (DigestLifetime lifetime in lifetimes.Values)
        {
            foreach ((ImageTagKey tag, TagSighting sighting) in lifetime.Tags)
            {
                if (!byTag.TryGetValue(tag, out List<(DigestLifetime, TagSighting)>? digests))
                {
                    digests = [];
                    byTag[tag] = digests;
                }

                digests.Add((lifetime, sighting));
            }
        }

        List<TagTimeline> timelines = [];

        foreach ((ImageTagKey tag, List<(DigestLifetime Lifetime, TagSighting Sighting)> digests) in byTag)
        {
            if (BuildOne(tag, digests, running) is { } timeline)
            {
                timelines.Add(timeline);
            }
        }

        return [.. timelines.OrderBy(static x => x.Tag.ToString(), StringComparer.Ordinal),];
    }

    private static TagTimeline? BuildOne(
        ImageTagKey tag,
        List<(DigestLifetime Lifetime, TagSighting Sighting)> digests,
        IReadOnlySet<Digest> running
    )
    {
        // the cluster digests of the tag: digest -> its sighting under the tag
        Dictionary<Digest, TagSighting> cluster = digests.Where(static x => x.Sighting.ClusterFirstSeenAt is not null)
            .ToDictionary(static x => x.Lifetime.Digest, static x => x.Sighting);

        if (!cluster.Keys.Any(running.Contains))
        {
            return null;
        }

        HashSet<Digest> linked = [];
        List<Draft> drafts = [];

        foreach ((DigestLifetime lifetime, TagSighting sighting) in digests.Where(static x =>
                     x.Sighting.RegistryFirstSeenAt is not null
                 ))
        {
            Digest[] own =
            [
                .. cluster.Keys.Where(x => x == lifetime.Digest || lifetime.Manifests.Contains(x)),
            ];

            linked.UnionWith(own);
            drafts.Add(new Draft(lifetime.Digest, own, sighting.RegistryFirstSeenAt, sighting.RegistryLastSeenAt));
        }

        drafts.AddRange(
            cluster.Keys.Where(x => !linked.Contains(x)).Select(static x => new Draft(x, [x,], null, null))
        );

        List<TagBuild> builds = [];
        HashSet<Digest> shownBefore = [];

        foreach (TagBuild build in drafts.Select(x => ToBuild(x, cluster, running))
                     .OrderBy(static x => x.FirstSeenAt)
                     .ThenBy(static x => x.RegistryFirstSeenAt)
                     .ThenBy(static x => x.Digest.Value, StringComparer.Ordinal))
        {
            bool isDrift = builds.Count > 0 &&
                           !(build.ClusterDigests.Count > 0 && build.ClusterDigests.All(shownBefore.Contains));

            shownBefore.UnionWith(build.ClusterDigests);
            builds.Add(
                build with
                {
                    IsDrift = isDrift,
                }
            );
        }

        // a running build superseded by a later build seen in the cluster, its last report older than that build
        for (int i = 0; i < builds.Count; i++)
        {
            if (builds[i] is { IsRunning: true, ClusterLastSeenAt: { } last, } build &&
                builds.Skip(i + 1).FirstOrDefault(static x => x.ClusterFirstSeenAt is not null) is { } next &&
                last < next.FirstSeenAt)
            {
                builds[i] = build with
                {
                    AwaitingRescan = true,
                };
            }
        }

        TagBuild? upstream = builds.Where(static x => x.RegistryLastSeenAt is not null)
            .MaxBy(static x => x.RegistryLastSeenAt!.Value);

        return new TagTimeline(
            tag,
            !TagVersion.TryParse(tag.Tag.Value, out _),
            builds,
            upstream,
            upstream is { IsRunning: false, },
            IsMixed(builds, running),
            builds.Any(static x => x.AwaitingRescan)
        );
    }

    // the digests running now (the builds awaiting a rescan left out) are not all digests of one build
    private static bool IsMixed(List<TagBuild> builds, IReadOnlySet<Digest> running)
    {
        Digest[] runningNow =
        [
            .. builds.Where(static x => x is { IsRunning: true, AwaitingRescan: false, })
                .SelectMany(static x => x.ClusterDigests)
                .Where(running.Contains)
                .Distinct(),
        ];

        return !builds.Any(x => runningNow.All(x.ClusterDigests.Contains));
    }

    private static TagBuild ToBuild(Draft draft, Dictionary<Digest, TagSighting> cluster, IReadOnlySet<Digest> running)
    {
        Timestamp? clusterFirst = null;
        Timestamp? clusterLast = null;

        foreach (Digest digest in draft.ClusterDigests)
        {
            TagSighting sighting = cluster[digest];
            clusterFirst = Timestamps.Min(clusterFirst, sighting.ClusterFirstSeenAt);
            clusterLast = Timestamps.Max(clusterLast, sighting.ClusterLastSeenAt);
        }

        // one of the two is always set: a registry build has RegistryFirstSeenAt, a cluster one ClusterFirstSeenAt
        bool registryFirst = draft.RegistryFirstSeenAt is { } r && (clusterFirst is not { } c || r < c);

        return new TagBuild(
            draft.Digest,
            draft.ClusterDigests.ToFrozenSet(),
            registryFirst ? draft.RegistryFirstSeenAt!.Value : clusterFirst!.Value,
            registryFirst ? DriftSource.Registry : DriftSource.Cluster,
            draft.RegistryFirstSeenAt,
            draft.RegistryLastSeenAt,
            clusterFirst,
            clusterLast,
            draft.ClusterDigests.Any(running.Contains),
            false,
            false
        );
    }

    private sealed record Draft(
        Digest Digest,
        Digest[] ClusterDigests,
        Timestamp? RegistryFirstSeenAt,
        Timestamp? RegistryLastSeenAt
    );
}
