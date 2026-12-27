using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Factories;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Migrations;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Stores;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations;
using TrivyOperator.Dashboard.Infrastructure.History.Stores;
using TrivyOperator.Dashboard.Infrastructure.Tests.Redis;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.DigestLifetimes.Migrations;

public sealed class DigestLifetimeV1MigrationTests(RedisFixture redis) : RedisTest(redis)
{
    private const string FirstSeenKey = "vr:digests:firstSeenAt";
    private static readonly Dictionary<ImageTagKey, TagSighting> Empty = [];
    private static readonly Digest Image = TestReports.ImageDigest;

    private DistributedCacheVulnerabilityReportsHistoryStore HistoryStore => new(
        Executor,
        new BrotliMemoryPackCacheEntityCodec(),
        new CacheEntityCodecFactory(),
        NullLogger<DistributedCacheVulnerabilityReportsHistoryStore>.Instance
    );

    private DistributedCacheDigestLifetimeStore LifetimeStore =>
        new(Executor, NullLogger<DistributedCacheDigestLifetimeStore>.Instance);

    // the image was first seen on day 0, its kept snapshots are of the days 3 and 5
    [Fact]
    public async Task Lifetime_is_built_from_the_history()
    {
        await WriteFirstSeen(Image, 0);
        await WriteSnapshot(3, "CVE-1");
        await WriteSnapshot(5, "CVE-2");

        await Migrate();

        DigestLifetime lifetime = Assert.Single(await LifetimeStore.GetAllAsync(Ctx)).Value;
        Assert.Equal(Image, lifetime.Digest);
        Assert.Equal(TestSnapshots.Day(0), lifetime.ClusterFirstSeenAt);
        Assert.Equal(TestSnapshots.Day(5), lifetime.ClusterLastSeenAt);
        (ImageTagKey tag, TagSighting sighting) = Assert.Single(lifetime.Tags);
        Assert.Equal("registry.example.com/team/app:1.0.0", tag.ToString());
        Assert.Equal(TagSighting.SeenInCluster(TestSnapshots.Day(3), TestSnapshots.Day(5)), sighting);
        Assert.False(await Db.KeyExistsAsync(FirstSeenKey));
    }

    [Fact]
    public async Task Missing_half_is_taken_from_the_other_one()
    {
        Digest onlyFirstSeen = new($"sha256:{new string('b', 64)}");
        await WriteFirstSeen(onlyFirstSeen, 1);
        await WriteSnapshot(3, "CVE-1");
        // not a moment: as if it was missing
        await Db.HashSetAsync(FirstSeenKey, Image.Value, "yesterday");

        await Migrate();

        IReadOnlyDictionary<Digest, DigestLifetime> lifetimes = await LifetimeStore.GetAllAsync(Ctx);
        Assert.Equal(
            (TestSnapshots.Day(3), TestSnapshots.Day(3)),
            (lifetimes[Image].ClusterFirstSeenAt, lifetimes[Image].ClusterLastSeenAt)
        );
        Assert.Equal(
            (TestSnapshots.Day(1), TestSnapshots.Day(1)),
            (lifetimes[onlyFirstSeen].ClusterFirstSeenAt, lifetimes[onlyFirstSeen].ClusterLastSeenAt)
        );
    }

    [Fact]
    public async Task Stored_lifetime_is_extended_not_replaced()
    {
        await LifetimeStore.MergeAsync(
            [new DigestLifetime(Image, TestSnapshots.Day(2), TestSnapshots.Day(9), Empty, DigestLifetime.NoManifests),],
            Ctx
        );
        await WriteFirstSeen(Image, 0);

        await Migrate();

        DigestLifetime lifetime = Assert.Single(await LifetimeStore.GetAllAsync(Ctx)).Value;
        Assert.Equal(
            (TestSnapshots.Day(0), TestSnapshots.Day(9)),
            (lifetime.ClusterFirstSeenAt, lifetime.ClusterLastSeenAt)
        );
    }

    [Fact]
    public async Task Empty_database_stays_empty()
    {
        await Migrate();

        Assert.Empty(await Dump());
    }

    [Fact]
    public async Task Migration_can_be_interrupted_anywhere() => await AssertCanBeInterrupted(
        async () =>
        {
            await WriteFirstSeen(Image, 0);
            await WriteFirstSeen(new Digest($"sha256:{new string('b', 64)}"), 1);
            await WriteSnapshot(3, "CVE-1");
            await WriteSnapshot(5, "CVE-2");
        },
        Migrate
    );

    // the history migration writes the first seen moments this one reads
    [Fact]
    public void It_runs_after_the_migration_of_the_history() => Assert.True(
        Migration.Order >
        new VulnerabilityReportsHistoryV2Migration(
            Executor,
            new BrotliMemoryPackCacheEntityCodec(),
            NullLogger<VulnerabilityReportsHistoryV2Migration>.Instance
        ).Order
    );

    private DigestLifetimeV1Migration Migration => new(
        Executor,
        HistoryStore,
        LifetimeStore,
        NullLogger<DigestLifetimeV1Migration>.Instance
    );

    private Task Migrate() => Migration.RunAsync(Ctx);

    private Task WriteFirstSeen(Digest digest, int day) =>
        Db.HashSetAsync(FirstSeenKey, digest.Value, TestSnapshots.Day(day).ToString());

    private async Task WriteSnapshot(int day, string cve)
    {
        Snapshot snapshot = TestSnapshots.Snapshot(TestSnapshots.Day(day), TestReports.Vulnerability(cve));
        await HistoryStore.UpsertSnapshotAsync(snapshot, Ctx);
    }
}