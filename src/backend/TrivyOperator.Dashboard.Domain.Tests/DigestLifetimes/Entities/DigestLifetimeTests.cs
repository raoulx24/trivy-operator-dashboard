using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.DigestLifetimes.Entities;

public sealed class DigestLifetimeTests
{
    private static readonly ImageTagKey TagOne = Tag("1.0");
    private static readonly ImageTagKey TagTwo = Tag("2.0");

    // the first argument is the stored one or the incoming one: the result must be the same
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Merge_keeps_the_earliest_first_and_the_latest_last_moment(bool storedFirst)
    {
        DigestLifetime early = InCluster(1, 5);
        DigestLifetime late = InCluster(3, 9);

        DigestLifetime merged = storedFirst ? early.Merge(late) : late.Merge(early);

        Assert.Equal(TestSnapshots.Day(1), merged.ClusterFirstSeenAt);
        Assert.Equal(TestSnapshots.Day(9), merged.ClusterLastSeenAt);
    }

    [Fact]
    public void Moments_missing_on_one_side_come_from_the_other()
    {
        DigestLifetime merged = Lifetime(null, null).Merge(InCluster(3, 9));

        Assert.Equal(TestSnapshots.Day(3), merged.ClusterFirstSeenAt);
        Assert.Equal(TestSnapshots.Day(9), merged.ClusterLastSeenAt);
        Assert.True(merged.IsSeenInCluster);
    }

    [Fact]
    public void Merge_keeps_the_tags_of_both()
    {
        TagSighting inCluster = TagSighting.SeenInCluster(TestSnapshots.Day(1), TestSnapshots.Day(2));
        TagSighting inRegistry = TagSighting.SeenInRegistry(TestSnapshots.Day(3), TestSnapshots.Day(4));

        DigestLifetime merged = Lifetime(null, null, (TagOne, inCluster))
            .Merge(Lifetime(null, null, (TagOne, inRegistry), (TagTwo, inRegistry)));

        Assert.Equal(2, merged.Tags.Count);
        Assert.Equal(inRegistry, merged.Tags[TagTwo]);
        Assert.Equal(
            new TagSighting(TestSnapshots.Day(1), TestSnapshots.Day(2), TestSnapshots.Day(3), TestSnapshots.Day(4)),
            merged.Tags[TagOne]
        );
    }

    [Fact]
    public void Merge_unites_the_manifests()
    {
        Digest one = new("sha256:1");
        Digest two = new("sha256:2");

        DigestLifetime merged = (InCluster(1, 1) with { Manifests = new[] { one, }.ToFrozenSet(), })
            .Merge(InCluster(1, 1) with { Manifests = new[] { one, two, }.ToFrozenSet(), });

        Assert.Equal([one, two,], merged.Manifests.OrderBy(x => x.Value));
    }

    [Fact]
    public void Other_digest_cannot_be_merged() => Assert.Throws<ArgumentException>(() =>
        InCluster(1, 1).Merge(InCluster(1, 1) with { Digest = new Digest("sha256:other"), })
    );

    // retention looks at it: a build still seen by any source must not be deleted
    [Theory]
    [InlineData(9, 1, 9)]
    [InlineData(1, 9, 9)]
    [InlineData(null, 5, 5)]
    [InlineData(5, null, 5)]
    [InlineData(null, null, null)]
    public void Last_seen_is_the_latest_of_all_sources(int? cluster, int? registry, int? expected)
    {
        (ImageTagKey, TagSighting)[] tags = registry is { } day
            ? [(TagOne, TagSighting.SeenInRegistry(TestSnapshots.Day(0), TestSnapshots.Day(day))),] : [];

        Assert.Equal(ToMoment(expected), Lifetime(ToMoment(cluster), ToMoment(cluster), tags).LastSeenAt);
    }

    private static DigestLifetime InCluster(int firstDay, int lastDay) =>
        Lifetime(TestSnapshots.Day(firstDay), TestSnapshots.Day(lastDay));

    private static DigestLifetime Lifetime(
        Timestamp? firstSeenAt,
        Timestamp? lastSeenAt,
        params (ImageTagKey Key, TagSighting Sighting)[] tags
    ) => new(
        TestReports.ImageDigest,
        firstSeenAt,
        lastSeenAt,
        tags.ToDictionary(x => x.Key, x => x.Sighting),
        DigestLifetime.NoManifests
    );

    private static ImageTagKey Tag(string tag) => new(
        new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository("team/app")),
        new ImageTag(tag)
    );

    private static Timestamp? ToMoment(int? day) => day is { } value ? TestSnapshots.Day(value) : null;
}