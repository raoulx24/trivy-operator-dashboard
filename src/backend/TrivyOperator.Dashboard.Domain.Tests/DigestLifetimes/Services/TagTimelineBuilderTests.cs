using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.DigestLifetimes.Services;

// the numbers are days (see TestSnapshots.Day)
public sealed class TagTimelineBuilderTests
{
    private static readonly Digest One = new("sha256:one");
    private static readonly Digest Two = new("sha256:two");
    private static readonly Digest IndexOne = new("sha256:index-one");
    private static readonly Digest IndexTwo = new("sha256:index-two");

    [Fact]
    public void Tag_with_nothing_running_has_no_timeline()
    {
        DigestLifetime stopped = Lifetime(One, InCluster(1, 5));
        DigestLifetime neverRan = Lifetime(Two, InRegistry(1, 5));

        Assert.Empty(TagTimelineBuilder.Build(ById(stopped, neverRan), Running(Two)));
    }

    [Fact]
    public void Tag_that_never_moved_is_one_build_without_drift()
    {
        TagTimeline timeline = Timeline(Running(One), Lifetime(One, InCluster(1, 5)));

        TagBuild build = Assert.Single(timeline.Builds);
        Assert.Equal(One, build.Digest);
        Assert.True(build.IsRunning);
        Assert.False(build.IsDrift);
        Assert.False(timeline.MixedRunning);
        Assert.False(timeline.AwaitingRescan);
        // the registry was never asked
        Assert.Null(timeline.UpstreamCurrent);
        Assert.False(timeline.UpstreamAhead);
    }

    [Fact]
    public void Tag_that_moved_is_a_drift_from_the_second_build_on()
    {
        TagTimeline timeline = Timeline(
            Running(Two),
            Lifetime(Two, InCluster(6, 9)),
            Lifetime(One, InCluster(1, 5))
        );

        Assert.Equal([One, Two,], timeline.Builds.Select(x => x.Digest));
        Assert.Equal([false, true,], timeline.Builds.Select(x => x.IsDrift));
        Assert.Equal([false, true,], timeline.Builds.Select(x => x.IsRunning));
        Assert.False(timeline.MixedRunning);
    }

    // the registry gives the digest of the index, the reports the one of the platform manifest
    [Fact]
    public void Index_and_its_manifest_are_the_same_build()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(IndexOne, InRegistry(1, 9), One, Two),
            Lifetime(One, InCluster(2, 8))
        );

        TagBuild build = Assert.Single(timeline.Builds);
        Assert.Equal(IndexOne, build.Digest);
        Assert.Equal([One,], build.ClusterDigests);
        Assert.True(build.IsRunning);
        Assert.False(timeline.UpstreamAhead);
        Assert.Equal((TestSnapshots.Day(1), TestSnapshots.Day(9)), (build.RegistryFirstSeenAt, build.RegistryLastSeenAt));
        Assert.Equal((TestSnapshots.Day(2), TestSnapshots.Day(8)), (build.ClusterFirstSeenAt, build.ClusterLastSeenAt));
    }

    [Theory]
    [InlineData(1, 3, 1, DriftSource.Registry)]
    [InlineData(3, 1, 1, DriftSource.Cluster)]
    [InlineData(2, 2, 2, DriftSource.Cluster)]
    public void Build_was_found_by_who_saw_it_first(int registry, int cluster, int expectedDay, DriftSource expected)
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(One, InCluster(cluster, 9).Merge(InRegistry(registry, 9)))
        );

        TagBuild build = Assert.Single(timeline.Builds);
        Assert.Equal(expected, build.FoundBy);
        Assert.Equal(TestSnapshots.Day(expectedDay), build.FirstSeenAt);
    }

    [Fact]
    public void Two_builds_running_at_the_same_time_are_mixed()
    {
        TagTimeline timeline = Timeline(
            Running(One, Two),
            Lifetime(One, InCluster(1, 9)),
            Lifetime(Two, InCluster(6, 9))
        );

        Assert.True(timeline.MixedRunning);
        Assert.False(timeline.AwaitingRescan);
    }

    [Fact]
    public void Two_platforms_of_one_index_are_not_mixed()
    {
        TagTimeline timeline = Timeline(
            Running(One, Two),
            Lifetime(IndexOne, InRegistry(1, 9), One, Two),
            Lifetime(One, InCluster(1, 9)),
            Lifetime(Two, InCluster(1, 9))
        );

        Assert.Equal(2, Assert.Single(timeline.Builds).ClusterDigests.Count);
        Assert.False(timeline.MixedRunning);
    }

    // the last report of the old build is older than the new build, so nobody knows if the old one still runs
    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    public void Build_not_scanned_since_the_next_one_waits_for_a_rescan(int lastSeen, bool awaitsRescan)
    {
        TagTimeline timeline = Timeline(
            Running(One, Two),
            Lifetime(One, InCluster(1, lastSeen)),
            Lifetime(Two, InCluster(6, 9))
        );

        Assert.Equal([awaitsRescan, false,], timeline.Builds.Select(x => x.AwaitingRescan));
        Assert.Equal(awaitsRescan, timeline.AwaitingRescan);
        Assert.Equal(!awaitsRescan, timeline.MixedRunning);
    }

    [Fact]
    public void Build_that_never_ran_here_makes_nothing_wait_for_a_rescan()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(One, InCluster(1, 5)),
            Lifetime(Two, InRegistry(6, 9))
        );

        Assert.False(timeline.AwaitingRescan);
    }

    [Fact]
    public void Registry_is_ahead_when_its_build_does_not_run_here()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(One, InCluster(1, 9).Merge(InRegistry(1, 5))),
            Lifetime(Two, InRegistry(6, 9))
        );

        Assert.Equal(Two, timeline.UpstreamCurrent?.Digest);
        Assert.True(timeline.UpstreamAhead);
        Assert.True(timeline.Builds[1].IsDrift);
        Assert.False(timeline.MixedRunning);
    }

    // a rollback in the registry: the older build is the current one again
    [Fact]
    public void Registry_build_seen_last_is_the_current_one()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(One, InCluster(1, 9).Merge(InRegistry(1, 9))),
            Lifetime(Two, InRegistry(3, 5))
        );

        Assert.Equal(One, timeline.UpstreamCurrent?.Digest);
        Assert.False(timeline.UpstreamAhead);
    }

    // the new index holds the same manifest for the platform that runs here
    [Fact]
    public void Index_rebuilt_for_another_platform_is_not_a_drift()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(IndexOne, InRegistry(1, 4), One, new Digest("sha256:arm-old")),
            Lifetime(IndexTwo, InRegistry(5, 9), One, new Digest("sha256:arm-new")),
            Lifetime(One, InCluster(1, 9))
        );

        Assert.Equal(2, timeline.Builds.Count);
        Assert.DoesNotContain(timeline.Builds, x => x.IsDrift);
        Assert.Equal(IndexTwo, timeline.UpstreamCurrent?.Digest);
        Assert.False(timeline.UpstreamAhead);
        Assert.False(timeline.MixedRunning);
    }

    // both hold the manifest that runs here, so both are as old as it is; the digests are in the other order
    [Fact]
    public void Index_rebuilt_for_another_platform_comes_after_the_old_one()
    {
        TagTimeline timeline = Timeline(
            Running(One),
            Lifetime(IndexOne, InRegistry(6, 9), One),
            Lifetime(IndexTwo, InRegistry(2, 5), One),
            Lifetime(One, InCluster(1, 9))
        );

        Assert.Equal([IndexTwo, IndexOne,], timeline.Builds.Select(x => x.Digest));
        Assert.Equal([false, false,], timeline.Builds.Select(x => x.IsDrift));
    }

    [Theory]
    [InlineData("latest", true)]
    [InlineData("1.0.0", false)]
    public void Tag_that_is_not_a_version_is_floating(string tag, bool expected)
    {
        DigestLifetime lifetime = Lifetime(One, (Tag(tag), InCluster(1, 5)));

        Assert.Equal(expected, Assert.Single(TagTimelineBuilder.Build(ById(lifetime), Running(One))).IsFloating);
    }

    [Fact]
    public void Tags_of_one_digest_have_their_own_timelines_in_order()
    {
        DigestLifetime lifetime = Lifetime(One, (Tag("b"), InCluster(1, 5)), (Tag("a"), InCluster(3, 5)));

        IReadOnlyList<TagTimeline> timelines = TagTimelineBuilder.Build(ById(lifetime), Running(One));

        Assert.Equal(["a", "b",], timelines.Select(x => x.Tag.Tag.Value));
        Assert.Equal(TestSnapshots.Day(3), Assert.Single(timelines[0].Builds).FirstSeenAt);
        Assert.Equal(TestSnapshots.Day(1), Assert.Single(timelines[1].Builds).FirstSeenAt);
    }

    private static TagTimeline Timeline(IReadOnlySet<Digest> running, params DigestLifetime[] lifetimes) =>
        Assert.Single(TagTimelineBuilder.Build(ById(lifetimes), running));

    private static HashSet<Digest> Running(params Digest[] digests) => [.. digests,];

    private static Dictionary<Digest, DigestLifetime> ById(params DigestLifetime[] lifetimes) =>
        lifetimes.ToDictionary(x => x.Digest);

    private static TagSighting InCluster(int firstDay, int lastDay) =>
        TagSighting.SeenInCluster(TestSnapshots.Day(firstDay), TestSnapshots.Day(lastDay));

    private static TagSighting InRegistry(int firstDay, int lastDay) =>
        TagSighting.SeenInRegistry(TestSnapshots.Day(firstDay), TestSnapshots.Day(lastDay));

    private static DigestLifetime Lifetime(Digest digest, TagSighting sighting, params Digest[] manifests) =>
        Lifetime(digest, (Tag("1.0"), sighting)) with { Manifests = manifests.ToFrozenSet(), };

    private static DigestLifetime Lifetime(
        Digest digest,
        params (ImageTagKey Key, TagSighting Sighting)[] tags
    ) => new(
        digest,
        tags[0].Sighting.ClusterFirstSeenAt,
        tags[0].Sighting.ClusterLastSeenAt,
        tags.ToDictionary(x => x.Key, x => x.Sighting),
        DigestLifetime.NoManifests
    );

    private static ImageTagKey Tag(string tag) => new(
        new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository("team/app")),
        new ImageTag(tag)
    );
}