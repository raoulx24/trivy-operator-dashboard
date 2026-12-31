using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.TrivyReports;
using TrivyOperator.Dashboard.Infrastructure.Trivy.CacheEntryBuilders;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.InMemory.TrivyReports;

// the cache has one entry per image digest, with every workload that runs it (the occurrences)
public sealed class InMemoryImageReportCacheTests
{
    private static readonly Digest OtherDigest = new("sha256:other");

    private readonly InMemoryImageReportCache<VulnerabilityReport> cache;
    private readonly IKubernetesContextResolver contextResolver = Substitute.For<IKubernetesContextResolver>();
    private ContextName context = new("cluster-one");

    public InMemoryImageReportCacheTests()
    {
        contextResolver.TryGetCurrentContext(out Arg.Any<ContextName>())
            .Returns(call =>
                {
                    call[0] = context;
                    return true;
                }
            );

        cache = new InMemoryImageReportCache<VulnerabilityReport>(
            new ResourceDictionaryCache<Digest, CacheEntry<VulnerabilityReport, Digest>>(
                Substitute.For<IMetricsClient>()
            ),
            new VulnerabilityReportCacheEntryBuilder<VulnerabilityReport, Digest>(new MemoryPackCacheEntityCodec()),
            contextResolver,
            NullLogger<InMemoryImageReportCache<VulnerabilityReport>>.Instance
        );
    }

    [Fact]
    public async Task Stored_report_comes_back_with_its_vulnerabilities()
    {
        await Store("team-a", cve: "CVE-2026-0001");

        Assert.Equal(("team-a", "CVE-2026-0001"), await Read());
        Assert.Null(await cache.GetResource(OtherDigest, TestContext.Current.CancellationToken));
    }

    // whatever arrives first, the newest scan gives the vulnerabilities and both workloads are kept
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task Same_image_in_two_namespaces_is_one_report_with_the_newest_scan(int firstDay, int secondDay)
    {
        await Store("team-a", day: firstDay, cve: $"CVE-DAY-{firstDay}");
        await Store("team-b", day: secondDay, cve: $"CVE-DAY-{secondDay}");

        Assert.Equal(("team-a team-b", "CVE-DAY-2"), await Read());
        Assert.Single(await cache.GetResources(TestContext.Current.CancellationToken));
    }

    // the ids are new in every report, so the root and the layers must be of the report that gave the components; the
    // moment is the same when two workloads are scanned in one second, or when the report is sent again
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(1, 1)]
    public async Task Root_and_layers_of_an_sbom_fit_its_components(int firstDay, int secondDay)
    {
        InMemoryImageReportCache<SbomReport> sboms = new(
            new ResourceDictionaryCache<Digest, CacheEntry<SbomReport, Digest>>(Substitute.For<IMetricsClient>()),
            new SbomReportCacheEntryBuilder<SbomReport, Digest>(new MemoryPackCacheEntityCodec()),
            contextResolver,
            NullLogger<InMemoryImageReportCache<SbomReport>>.Instance
        );
        await sboms.Upsert(Sbom("one", firstDay), TestContext.Current.CancellationToken);
        await sboms.Upsert(Sbom("two", secondDay), TestContext.Current.CancellationToken);

        SbomReport report = (await sboms.GetResource(TestReports.ImageDigest, TestContext.Current.CancellationToken))!;

        string expected = firstDay > secondDay ? "one" : "two";
        Assert.Equal(expected, report.Components.Single(x => x.Id == report.RootNodeBomRef).Name.Value);
        Assert.Equal($"sha256:{expected}", Assert.Single(report.Layers).DiffId.Value);
        Assert.Equal(2, report.Occurrences.Count);
    }

    [Fact]
    public async Task Rescan_of_a_workload_does_not_list_it_twice()
    {
        Uid uid = await Store("team-a", day: 1);

        await Store("team-a", day: 2, uid: uid);

        Assert.Equal("team-a", (await Read()).Namespaces);
    }

    [Fact]
    public async Task Report_goes_away_with_its_last_workload()
    {
        Uid one = await Store("team-a");
        Uid two = await Store("team-b");

        await cache.Delete(TestReports.ImageDigest, one, TestContext.Current.CancellationToken);
        Assert.Equal("team-b", (await Read()).Namespaces);

        await cache.Delete(TestReports.ImageDigest, two, TestContext.Current.CancellationToken);
        Assert.Empty(await cache.GetResources(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Delete_of_something_unknown_changes_nothing()
    {
        Uid uid = await Store("team-a");

        await cache.Delete(TestReports.ImageDigest, Uid.CreateUid(), TestContext.Current.CancellationToken);
        await cache.Delete(OtherDigest, uid, TestContext.Current.CancellationToken);

        Assert.Equal("team-a", (await Read()).Namespaces);
    }

    [Fact]
    public async Task Clearing_a_namespace_leaves_the_others()
    {
        await Store("team-a");
        await Store("team-b");
        await Store("team-a", OtherDigest);

        await cache.ClearByNamespace(new NamespaceName("team-a"), TestContext.Current.CancellationToken);

        Assert.Equal("team-b", (await Read()).Namespaces);
        Assert.Null(await cache.GetResource(OtherDigest, TestContext.Current.CancellationToken));
    }

    // Trivy overwrites the report of a DaemonSet at each rollout: same uid, other image
    [Fact]
    public async Task Workload_that_moves_to_another_image_leaves_the_old_one()
    {
        Uid uid = await Store("team-a");
        await Store("team-b");

        await Store("team-a", OtherDigest, uid: uid);

        Assert.Equal("team-b", (await Read()).Namespaces);
        Assert.Equal("team-a", (await Read(OtherDigest)).Namespaces);
    }

    [Fact]
    public async Task Images_without_a_digest_stay_apart()
    {
        await Store("team-a", Digest.StandInFor(TestReports.Image("team/app")));
        await Store("team-a", Digest.StandInFor(TestReports.Image("team/other")));

        Assert.Equal(2, (await cache.GetResources(TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public async Task Clusters_do_not_mix()
    {
        await Store("team-a");
        context = new ContextName("cluster-two");
        Assert.Empty(await cache.GetResources(TestContext.Current.CancellationToken));
        await Store("team-b");

        await cache.ClearContext(TestContext.Current.CancellationToken);

        Assert.Empty(await cache.GetResources(TestContext.Current.CancellationToken));
        context = new ContextName("cluster-one");
        Assert.Equal("team-a", (await Read()).Namespaces);
    }

    // the events of several namespaces arrive at the same time
    [Fact]
    public async Task Parallel_reports_of_an_image_are_all_kept()
    {
        await Parallel.ForEachAsync(
            Enumerable.Range(0, 200),
            TestContext.Current.CancellationToken,
            async (i, _) => await Store($"team-{i}", day: i % 7)
        );

        Assert.Equal(200, (await Read()).Namespaces.Split(' ').Length);
    }

    private static SbomReport Sbom(string root, int day) => TestReports.SbomReport(
        lastSeenAt: TestSnapshots.Day(day),
        components: [TestReports.Component(root), TestReports.Component("openssl"),]
    ) with { Layers = [new ImageLayer(new Digest($"sha256:{root}"), new Digest(null)),], };

    private async Task<Uid> Store(
        string namespaceName,
        Digest? digest = null,
        int day = 0,
        string cve = "CVE-2026-0001",
        Uid? uid = null
    )
    {
        ReportImageOccurrence occurrence = TestReports.Occurrence(namespaceName: namespaceName, uid: uid);
        await cache.Upsert(
            TestReports.VulnerabilityReport(
                digest,
                [occurrence,],
                TestSnapshots.Day(day),
                TestReports.Vulnerability(cve)
            ),
            TestContext.Current.CancellationToken
        );

        return occurrence.Metadata.Uid;
    }

    private async Task<(string Namespaces, string Cve)> Read(Digest? digest = null)
    {
        VulnerabilityReport? report = await cache.GetResource(
            digest ?? TestReports.ImageDigest,
            TestContext.Current.CancellationToken
        );
        Assert.NotNull(report);

        return (string.Join(' ', report.Occurrences.Select(x => x.Metadata.NamespaceName.Value).Order()),
            Assert.Single(report.Vulnerabilities).Id.Value);
    }
}