using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.TrivyReports;
using TrivyOperator.Dashboard.Infrastructure.Trivy.CacheEntryBuilders;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.InMemory.TrivyReports;

// one entry for each report, unlike the images (see InMemoryImageReportCacheTests)
public sealed class InMemoryResourceReportCacheTests
{
    private readonly InMemoryResourceReportCache<ConfigAuditReport> cache;
    private ContextName context = new("cluster-one");

    public InMemoryResourceReportCacheTests()
    {
        IKubernetesContextResolver contextResolver = Substitute.For<IKubernetesContextResolver>();
        contextResolver.TryGetCurrentContext(out Arg.Any<ContextName>())
            .Returns(call =>
                {
                    call[0] = context;
                    return !context.IsUnset;
                }
            );
        cache = new InMemoryResourceReportCache<ConfigAuditReport>(
            new ResourceDictionaryCache<Uid, CacheEntry<ConfigAuditReport, Uid>>(Substitute.For<IMetricsClient>()),
            new SecurityAssessmentReportCacheEntryBuilder<ConfigAuditReport, Uid>(new MemoryPackCacheEntityCodec()),
            contextResolver,
            NullLogger<InMemoryResourceReportCache<ConfigAuditReport>>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Summary_has_the_counters_and_not_the_checks()
    {
        ConfigAuditReport report = await Store("team-a");

        ConfigAuditReport? full = await cache.GetResource(report.Id, Ctx);
        ConfigAuditReport? summary = await cache.GetResourceSummary(report.Id, Ctx);

        Assert.Equal("KSV-0001", Assert.Single(full!.Checks).CheckId.Value);
        Assert.Empty(summary!.Checks);
        Assert.Equal(1, summary.SeverityCounters.HighCount);
        Assert.Empty(Assert.Single(await cache.GetResourceSummaries(Ctx)).Checks);
    }

    [Fact]
    public async Task Asked_reports_are_given_and_the_unknown_ones_left_out()
    {
        ConfigAuditReport one = await Store("team-a");
        ConfigAuditReport two = await Store("team-a");
        await Store("team-b");

        IReadOnlyList<ConfigAuditReport> found = await cache.GetResources([two.Id, Uid.CreateUid(), one.Id,], Ctx);

        Assert.Equal([two.Id, one.Id,], found.Select(x => x.Id));
        Assert.Equal(3, (await cache.GetResourceIds(Ctx)).Count);
        Assert.Equal(3, (await cache.GetResources(Ctx)).Count);
        Assert.Null(await cache.GetResource(Uid.CreateUid(), Ctx));
        Assert.Null(await cache.GetResourceSummary(Uid.CreateUid(), Ctx));
    }

    [Fact]
    public async Task Newer_scan_replaces_the_checks_and_an_older_one_does_not()
    {
        ConfigAuditReport report = await Store("team-a");

        await cache.Upsert(Scan(report, 2, "KSV-0002"), Ctx);
        await cache.Upsert(Scan(report, 1, "KSV-0003"), Ctx);

        Assert.Equal("KSV-0002", Assert.Single((await cache.GetResource(report.Id, Ctx))!.Checks).CheckId.Value);
    }

    [Fact]
    public async Task Deleted_report_and_dropped_namespace_leave_the_others()
    {
        ConfigAuditReport deleted = await Store("team-a");
        await Store("team-a");
        ConfigAuditReport left = await Store("team-b");

        await cache.Delete(deleted.Id, deleted.Id, Ctx);
        Assert.Equal(2, (await cache.GetResourceIds(Ctx)).Count);

        await cache.ClearByNamespace(new NamespaceName("team-a"), Ctx);
        Assert.Equal([left.Id,], await cache.GetResourceIds(Ctx));
    }

    // the pages ask before the first report arrives
    [Fact]
    public async Task Empty_cache_gives_nothing()
    {
        Assert.Empty(await cache.GetResources(Ctx));
        Assert.Empty(await cache.GetResources([Uid.CreateUid(),], Ctx));
        Assert.Empty(await cache.GetResourceSummaries(Ctx));
        Assert.Empty(await cache.GetResourceIds(Ctx));
        Assert.Null(await cache.GetResource(Uid.CreateUid(), Ctx));
        await cache.Delete(Uid.CreateUid(), Uid.CreateUid(), Ctx);
        await cache.ClearByNamespace(new NamespaceName("team-a"), Ctx);
        await cache.ClearContext(Ctx);
    }

    // in the static and file modes there is no cluster
    [Fact]
    public async Task Reports_without_a_cluster_are_found()
    {
        context = new ContextName();

        ConfigAuditReport report = await Store("team-a");

        Assert.NotNull(await cache.GetResource(report.Id, Ctx));
        Assert.Single(await cache.GetResources(Ctx));
    }

    private static ConfigAuditReport Scan(ConfigAuditReport report, int day, string check) =>
        TestReports.Assessment<ConfigAuditReport>(
            "team-a",
            lastSeenAt: TestSnapshots.Day(day),
            checks: TestReports.Check(check)
        ) with
        {
            Metadata = report.Metadata,
        };

    private async Task<ConfigAuditReport> Store(string namespaceName)
    {
        ConfigAuditReport report = TestReports.Assessment<ConfigAuditReport>(
            namespaceName,
            lastSeenAt: TestSnapshots.Day(0),
            checks: TestReports.Check("KSV-0001")
        );
        await cache.Upsert(report, Ctx);

        return report;
    }
}