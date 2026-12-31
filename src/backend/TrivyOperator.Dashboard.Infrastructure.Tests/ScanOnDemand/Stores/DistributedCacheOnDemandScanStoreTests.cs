using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.Entities;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Factories;
using TrivyOperator.Dashboard.Infrastructure.ScanOnDemand.Stores;
using TrivyOperator.Dashboard.Infrastructure.Tests.Redis;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Stores;

public sealed class DistributedCacheOnDemandScanStoreTests(RedisFixture redis) : RedisTest(redis)
{
    private static readonly Digest ImageOne = TestReports.ImageDigest;
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    // a scan record lives 24 hours after its creation
    private DistributedCacheOnDemandScanStore Store => CreateStore(new BrotliMemoryPackCacheEntityCodec());

    [Fact]
    public async Task Scan_comes_back_as_it_was()
    {
        OnDemandScan scan = Scan() with
        {
            State = ScanState.Completed,
            UpdatedAt = Now(1),
            StartedAt = Now(2),
            FinishedAt = Now(3),
            PodName = new ResourceName("sod-1"),
            ImageDigest = ImageOne,
            ProducedReportTypes = new HashSet<ScanReportType> { ScanReportType.SbomReport, },
            FailureMessage = "made-up",
        };

        await Store.SaveScanAsync(scan, Ctx);

        OnDemandScan back = (await Store.GetScanAsync(scan.Id, Ctx))!;
        Assert.True(back.RequestedReportTypes.SetEquals(scan.RequestedReportTypes));
        Assert.True(back.ProducedReportTypes.SetEquals(scan.ProducedReportTypes));
        Assert.Equal(
            scan,
            back with
            {
                RequestedReportTypes = scan.RequestedReportTypes, ProducedReportTypes = scan.ProducedReportTypes,
            }
        );
        Assert.Null(await Store.GetScanAsync(ScanId.New(), Ctx));
    }

    [Fact]
    public async Task Saved_scan_replaces_the_old_one_in_the_list()
    {
        OnDemandScan scan = Scan();
        await Store.SaveScanAsync(scan, Ctx);
        await Store.SaveScanAsync(Scan(), Ctx);

        await Store.SaveScanAsync(scan.MarkRunning(new ResourceName("sod-1"), Now()), Ctx);

        IReadOnlyList<OnDemandScan> scans = await Store.GetScansAsync(Ctx);
        Assert.Equal(2, scans.Count);
        Assert.Equal(ScanState.Running, scans.Single(x => x.Id == scan.Id).State);
    }

    [Fact]
    public async Task Scan_expires_after_the_configured_time()
    {
        OnDemandScan fresh = Scan();
        OnDemandScan old = Scan(-23 * 60);
        OnDemandScan veryOld = Scan(-48 * 60);
        await Store.SaveScanAsync(fresh, Ctx);
        await Store.SaveScanAsync(old, Ctx);
        await Store.SaveScanAsync(veryOld, Ctx);

        AssertAbout(24 * Hour, await Ttl(fresh));
        AssertAbout(Hour, await Ttl(old));
        // a little time, so its end can be seen
        AssertAbout(TimeSpan.FromMinutes(5), await Ttl(veryOld));
    }

    [Fact]
    public async Task Expired_scan_leaves_the_list()
    {
        OnDemandScan expired = Scan();
        OnDemandScan left = Scan();
        await Store.SaveScanAsync(expired, Ctx);
        await Store.SaveScanAsync(left, Ctx);
        await Db.KeyDeleteAsync($"sod:scan:{expired.Id}");

        Assert.Equal(left.Id, Assert.Single(await Store.GetScansAsync(Ctx)).Id);

        Assert.Equal([left.Id.Value,], (await Db.SetMembersAsync("sod:scans")).Select(x => x.ToString()));
    }

    // one record that cannot be read must not hide the others
    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "id": "made-up" }""")]
    public async Task Damaged_scan_is_left_out(string damaged)
    {
        OnDemandScan bad = Scan();
        OnDemandScan good = Scan();
        await Store.SaveScanAsync(bad, Ctx);
        await Store.SaveScanAsync(good, Ctx);
        await Db.StringSetAsync($"sod:scan:{bad.Id}", damaged);

        Assert.Null(await Store.GetScanAsync(bad.Id, Ctx));
        Assert.Equal(good.Id, Assert.Single(await Store.GetScansAsync(Ctx)).Id);
    }

    [Fact]
    public async Task Result_comes_back_with_its_reports()
    {
        OnDemandScanResult result = Result(ScanId.New()) with
        {
            VulnerabilityReport = TestReports.VulnerabilityReport(vulnerabilities: TestReports.Vulnerability()),
            ExposedSecretReport = TestReports.ExposedSecretReport(secrets: TestReports.Secret()),
            SbomReport = TestReports.SbomReport(
                components: [TestReports.Component("image", dependsOn: "one"), TestReports.Component("one"),]
            ),
        };

        await Store.SaveResultAsync(result, Ctx);

        OnDemandScanResult back = (await Store.GetResultAsync(ImageOne, Ctx))!;
        Assert.Equal(
            (result.LastScanId, result.CollectedAt, result.ExpiresAt),
            (back.LastScanId, back.CollectedAt, back.ExpiresAt)
        );
        Assert.Equal("CVE-2026-0001", Assert.Single(back.VulnerabilityReport!.Vulnerabilities).Id.Value);
        Assert.Equal(1, back.VulnerabilityReport.SeverityCounters.HighCount);
        Assert.Equal(result.VulnerabilityReport!.Os, back.VulnerabilityReport.Os);
        Assert.Equal(result.ExposedSecretReport!.Secrets, back.ExposedSecretReport!.Secrets);
        Component root = back.SbomReport!.Components[0];
        Assert.Equal(root.Id, back.SbomReport.RootNodeBomRef);
        Assert.Equal([back.SbomReport.Components[1].Id,], root.DependsOnIds);
        Assert.Null(await Store.GetResultAsync(new Digest($"sha256:{new string('b', 64)}"), Ctx));
    }

    // a report of the old scan next to the new ones would be of another moment
    [Fact]
    public async Task Newer_result_replaces_the_whole_old_one()
    {
        await Store.SaveResultAsync(
            Result(ScanId.New()) with
            {
                SbomReport = TestReports.SbomReport(components: TestReports.Component("one")),
            },
            Ctx
        );

        await Store.SaveResultAsync(
            Result(ScanId.New()) with { ExposedSecretReport = TestReports.ExposedSecretReport(), },
            Ctx
        );

        OnDemandScanResult result = (await Store.GetResultAsync(ImageOne, Ctx))!;
        Assert.Null(result.SbomReport);
        Assert.NotNull(result.ExposedSecretReport);
    }

    [Fact]
    public async Task Scan_lives_as_long_as_its_result()
    {
        OnDemandScan scan = Scan(-23 * 60);
        await Store.SaveScanAsync(scan, Ctx);

        await Store.SaveResultAsync(Result(scan.Id, 48), Ctx);
        AssertAbout(48 * Hour, await Ttl(scan));

        // saved again, for example with its final state
        await Store.SaveScanAsync(scan, Ctx);
        AssertAbout(48 * Hour, await Ttl(scan));

        // never shorter
        await Store.SaveResultAsync(Result(scan.Id, 2), Ctx);
        AssertAbout(48 * Hour, await Ttl(scan));
        foreach (string key in (await Dump()).Where(x => x.Contains("sod:result")).Select(x => x.Split(' ')[0]))
        {
            AssertAbout(2 * Hour, await Db.KeyTimeToLiveAsync(key));
        }
    }

    [Fact]
    public async Task Deleted_scan_takes_its_result_away()
    {
        OnDemandScan scan = Scan() with { ImageDigest = ImageOne, };
        await Store.SaveScanAsync(scan, Ctx);
        await Store.SaveResultAsync(Result(scan.Id), Ctx);

        await Store.DeleteScanAsync(scan, Ctx);

        Assert.Empty(await Dump());
    }

    [Fact]
    public async Task Deleted_scan_leaves_the_result_of_a_newer_one()
    {
        OnDemandScan old = Scan() with { ImageDigest = ImageOne, };
        OnDemandScan newer = Scan() with { ImageDigest = ImageOne, };
        await Store.SaveScanAsync(old, Ctx);
        await Store.SaveResultAsync(Result(old.Id), Ctx);
        await Store.SaveScanAsync(newer, Ctx);
        await Store.SaveResultAsync(Result(newer.Id), Ctx);

        await Store.DeleteScanAsync(old, Ctx);

        Assert.Equal(newer.Id, (await Store.GetResultAsync(ImageOne, Ctx))!.LastScanId);
        Assert.Equal(newer.Id, Assert.Single(await Store.GetScansAsync(Ctx)).Id);
    }

    [Fact]
    public async Task Deleted_result_takes_all_its_scans_away()
    {
        OnDemandScan one = Scan();
        OnDemandScan two = Scan();
        OnDemandScan other = Scan();
        foreach (OnDemandScan scan in new[] { one, two, other, })
        {
            await Store.SaveScanAsync(scan, Ctx);
        }

        await Store.SaveResultAsync(Result(one.Id), Ctx);
        await Store.SaveResultAsync(Result(two.Id), Ctx);

        await Store.DeleteResultAsync(ImageOne, Ctx);

        Assert.Null(await Store.GetResultAsync(ImageOne, Ctx));
        Assert.Equal(other.Id, Assert.Single(await Store.GetScansAsync(Ctx)).Id);
        Assert.Equal(2, (await Dump()).Count);
    }

    // the codec was changed in a newer version of the app
    [Fact]
    public async Task Result_written_with_another_codec_is_read()
    {
        await CreateStore(new JsonCacheEntityCodec())
            .SaveResultAsync(
                Result(ScanId.New()) with
                {
                    ExposedSecretReport = TestReports.ExposedSecretReport(secrets: TestReports.Secret()),
                },
                Ctx
            );

        Assert.Single((await Store.GetResultAsync(ImageOne, Ctx))!.ExposedSecretReport!.Secrets);
    }

    [Theory]
    [InlineData("codec", "made-up")]
    [InlineData("expiresAt", "tomorrow")]
    [InlineData("es:header", "not json")]
    public async Task Damaged_result_is_as_a_missing_one(string field, string value)
    {
        await Store.SaveResultAsync(
            Result(ScanId.New()) with { ExposedSecretReport = TestReports.ExposedSecretReport(), },
            Ctx
        );
        RedisKey key = (await Dump()).Select(x => x.Split(' ')[0])
            .First(x => x.StartsWith("sod:result") && x.EndsWith('}'));
        await Db.HashSetAsync(key, field, value);

        Assert.Null(await Store.GetResultAsync(ImageOne, Ctx));
    }

    // whatever is left of the body
    [Fact]
    public async Task Cut_result_is_as_a_missing_one()
    {
        ICacheEntityCodec[] codecs =
            [new MemoryPackCacheEntityCodec(), new BrotliMemoryPackCacheEntityCodec(), new JsonCacheEntityCodec(),];

        foreach (ICacheEntityCodec codec in codecs)
        {
            DistributedCacheOnDemandScanStore store = CreateStore(codec);
            await store.SaveResultAsync(
                Result(ScanId.New()) with
                {
                    ExposedSecretReport = TestReports.ExposedSecretReport(secrets: TestReports.Secret()),
                },
                Ctx
            );
            RedisKey key = (await Dump()).Select(x => x.Split(' ')[0])
                .First(x => x.StartsWith("sod:result") && x.EndsWith('}'));
            byte[] body = (byte[])(await Db.HashGetAsync(key, "es:body"))!;

            foreach (int length in new[] { 1, body.Length / 2, body.Length - 1, })
            {
                await Db.HashSetAsync(key, "es:body", body[..length]);

                Assert.Null(await store.GetResultAsync(ImageOne, Ctx));
            }
        }
    }

    // Redis expires the keys with the real clock
    private static Timestamp Now(int minutes = 0) => new(DateTime.UtcNow.AddMinutes(minutes));

    private static OnDemandScan Scan(int createdMinutes = 0)
    {
        Assert.True(ImageReference.TryParse("registry.example.com/team/app:1.0", out ImageReference? image, out _));

        return new OnDemandScan(
            ScanId.New(),
            image,
            new HashSet<ScanReportType> { ScanReportType.VulnerabilityReport, ScanReportType.SbomReport, },
            "ana",
            Now(createdMinutes)
        );
    }

    private static OnDemandScanResult Result(ScanId scan, int hours = 24) =>
        new(ImageOne, scan, Now(), Now(hours * 60), null, null, null);

    // the clock of the Redis host can differ from the one here (seen: 3 seconds, Redis in WSL)
    private static void AssertAbout(TimeSpan expected, TimeSpan? actual) =>
        Assert.InRange(actual!.Value, expected - TimeSpan.FromMinutes(1), expected + TimeSpan.FromMinutes(1));

    private Task<TimeSpan?> Ttl(OnDemandScan scan) => Db.KeyTimeToLiveAsync($"sod:scan:{scan.Id}");

    private DistributedCacheOnDemandScanStore CreateStore(ICacheEntityCodec codec) => new(
        Executor,
        codec,
        new CacheEntityCodecFactory(),
        Options.Create(new ScanOnDemandOptions { ResultTtlHours = 24, }),
        NullLogger<DistributedCacheOnDemandScanStore>.Instance
    );
}