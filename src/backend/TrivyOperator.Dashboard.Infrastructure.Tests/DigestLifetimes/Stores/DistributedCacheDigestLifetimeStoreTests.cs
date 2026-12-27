using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Stores;
using TrivyOperator.Dashboard.Infrastructure.Tests.Redis;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.DigestLifetimes.Stores;

public sealed class DistributedCacheDigestLifetimeStoreTests(RedisFixture redis) : RedisTest(redis)
{
    private const string RedisKey = DistributedCacheDigestLifetimeStore.LifetimesKey;
    private static readonly Digest Image = TestReports.ImageDigest;
    private static readonly Digest OtherImage = new($"sha256:{new string('b', 64)}");

    private DistributedCacheDigestLifetimeStore Store =>
        new(Executor, NullLogger<DistributedCacheDigestLifetimeStore>.Instance);

    [Fact]
    public async Task Lifetime_comes_back_as_it_was_stored()
    {
        DigestLifetime cluster = Lifetime(1, 2, "1.0", "latest") with { Manifests = Digests("sha256:arm", "sha256:amd"), };
        // known only from the registry
        DigestLifetime registry = new(
            OtherImage,
            null,
            null,
            new Dictionary<ImageTagKey, TagSighting>
            {
                [Tag("2.0")] = TagSighting.SeenInRegistry(TestSnapshots.Day(3), TestSnapshots.Day(4)),
            },
            DigestLifetime.NoManifests
        );

        await Store.MergeAsync([cluster, registry,], Ctx);

        IReadOnlyDictionary<Digest, DigestLifetime> stored = await Store.GetAllAsync(Ctx);
        Assert.Equal(2, stored.Count);
        AssertSame(cluster, stored[Image]);
        AssertSame(registry, stored[OtherImage]);
    }

    [Fact]
    public async Task Merge_extends_what_is_stored()
    {
        await Store.MergeAsync([Lifetime(3, 4, "1.0"),], Ctx);

        // two of the same image in one call
        await Store.MergeAsync([Lifetime(1, 2, "latest"), Lifetime(5, 6, "1.0"),], Ctx);

        AssertSame(
            Lifetime(3, 4, "1.0").Merge(Lifetime(1, 2, "latest")).Merge(Lifetime(5, 6, "1.0")),
            await Read()
        );
    }

    [Fact]
    public async Task Unchanged_lifetime_is_not_written()
    {
        await Store.MergeAsync([Lifetime(1, 5, "1.0", "latest"),], Ctx);
        List<string> commands = [];
        BeforeCommand = commands.Add;

        await Store.MergeAsync([], Ctx);
        await Store.MergeAsync([Lifetime(2, 4, "latest", "1.0"),], Ctx);

        Assert.Equal([nameof(IDatabase.HashGetAsync),], commands);
    }

    // the reports and the check of the registries write at the same time; each lost round means that another writer won,
    // so with 5 attempts none of 5 writers can lose
    [Fact]
    public async Task Parallel_writers_do_not_lose_each_other()
    {
        Digest[] images = [.. Enumerable.Range(0, 20).Select(x => new Digest($"sha256:{x}")),];

        await Task.WhenAll(
            Enumerable.Range(0, 5)
                .Select(writer => Store.MergeAsync(
                        [.. images.Select(x => Lifetime(writer, writer, $"tag-{writer}") with { Digest = x, }),],
                        Ctx
                    )
                )
        );

        Assert.All(
            (await Store.GetAllAsync(Ctx)).Values,
            x =>
            {
                Assert.Equal(5, x.Tags.Count);
                Assert.Equal((TestSnapshots.Day(0), TestSnapshots.Day(4)), (x.ClusterFirstSeenAt, x.ClusterLastSeenAt));
            }
        );
    }

    // what the other writer stored stays; this one is seen again with the next report
    [Fact]
    public async Task Endless_conflict_is_given_up_without_overwriting()
    {
        int day = 10;
        BeforeCommand = x =>
        {
            if (x == nameof(IDatabase.CreateTransaction))
            {
                day++;
                Db.HashSet(RedisKey, Image.Value, $$"""{"clusterLastSeenAt":"{{TestSnapshots.Day(day)}}","tags":[]}""");
            }
        };

        // the other one first: its write must not be followed by one more conflict
        await Store.MergeAsync([Lifetime(1, 1, "1.0") with { Digest = OtherImage, }, Lifetime(1, 1, "1.0"),], Ctx);

        Assert.Equal(TestSnapshots.Day(day), (await Read()).ClusterLastSeenAt);
        Assert.Empty((await Read()).Tags);
        Assert.True((await Store.GetAllAsync(Ctx)).ContainsKey(OtherImage));
    }

    [Fact]
    public async Task Unreadable_lifetime_is_left_out_until_it_is_seen_again()
    {
        await Store.MergeAsync([Lifetime(1, 1, "1.0") with { Digest = OtherImage, },], Ctx);
        await Db.HashSetAsync(RedisKey, Image.Value, "{");
        Assert.Equal(OtherImage, Assert.Single(await Store.GetAllAsync(Ctx)).Key);

        await Store.MergeAsync([Lifetime(2, 3, "1.0"),], Ctx);

        AssertSame(Lifetime(2, 3, "1.0"), await Read());
    }

    [Fact]
    public async Task Fields_of_an_older_version_are_ignored()
    {
        await Db.HashSetAsync(
            RedisKey,
            Image.Value,
            $$"""{"clusterFirstSeenAt":"{{TestSnapshots.Day(1)}}","registryState":"Moved","upstreamDigest":"sha256:x"}"""
        );

        DigestLifetime lifetime = await Read();

        Assert.Equal(TestSnapshots.Day(1), lifetime.ClusterFirstSeenAt);
        Assert.Empty(lifetime.Tags);
    }

    [Fact]
    public async Task Delete_says_how_many_were_removed()
    {
        await Store.MergeAsync([Lifetime(1, 1, "1.0"), Lifetime(1, 1, "1.0") with { Digest = OtherImage, },], Ctx);

        Assert.Equal(0, await Store.DeleteAsync([], Ctx));
        Assert.Equal(1, await Store.DeleteAsync([Image, new Digest("sha256:unknown"),], Ctx));

        Assert.Equal(OtherImage, Assert.Single(await Store.GetAllAsync(Ctx)).Key);
    }

    private async Task<DigestLifetime> Read() => (await Store.GetAllAsync(Ctx))[Image];

    private static void AssertSame(DigestLifetime expected, DigestLifetime actual)
    {
        Assert.Equal(expected.Digest, actual.Digest);
        Assert.Equal(expected.ClusterFirstSeenAt, actual.ClusterFirstSeenAt);
        Assert.Equal(expected.ClusterLastSeenAt, actual.ClusterLastSeenAt);
        Assert.Equal(expected.Tags.OrderBy(x => x.Key.ToString()), actual.Tags.OrderBy(x => x.Key.ToString()));
        Assert.Equal(expected.Manifests.OrderBy(x => x.Value), actual.Manifests.OrderBy(x => x.Value));
    }

    private static DigestLifetime Lifetime(int firstDay, int lastDay, params string[] tags) => new(
        Image,
        TestSnapshots.Day(firstDay),
        TestSnapshots.Day(lastDay),
        tags.ToDictionary(
            Tag,
            _ => TagSighting.SeenInCluster(TestSnapshots.Day(firstDay), TestSnapshots.Day(lastDay))
        ),
        DigestLifetime.NoManifests
    );

    private static ImageTagKey Tag(string tag) => new(
        new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository("team/app")),
        new ImageTag(tag)
    );

    private static FrozenSet<Digest> Digests(params string[] values) =>
        values.Select(x => new Digest(x)).ToFrozenSet();
}