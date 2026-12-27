using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Details;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.Details;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.InMemory.Details;

// the shared details: many reports use one entry, and the housekeeping removes the entries that nobody uses
public sealed class InMemoryDetailRepositoryTests
{
    private static readonly ContextName One = new("cluster-one");
    private static readonly PackageVulnerabilityKey Key = KeyOf("CVE-2026-0001");

    private readonly InMemoryDetailRepository<PackageVulnerability, PackageVulnerabilityKey> repository;
    private ContextName context = One;

    public InMemoryDetailRepositoryTests()
    {
        IKubernetesContextResolver contextResolver = Substitute.For<IKubernetesContextResolver>();
        contextResolver.TryGetCurrentContext(out Arg.Any<ContextName>())
            .Returns(call =>
                {
                    call[0] = context;
                    return true;
                }
            );
        IOptionsMonitor<DetailsOptions> options = Substitute.For<IOptionsMonitor<DetailsOptions>>();
        options.CurrentValue.Returns(new DetailsOptions { TouchRefreshInSeconds = 3600, });
        repository = new InMemoryDetailRepository<PackageVulnerability, PackageVulnerabilityKey>(
            new ResourceDictionaryCache<PackageVulnerabilityKey, DetailEntry<PackageVulnerability>>(
                Substitute.For<IMetricsClient>()
            ),
            contextResolver,
            options,
            NullLogger<InMemoryDetailRepository<PackageVulnerability, PackageVulnerabilityKey>>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    // two images with the same package can have scans of different days, in any order
    [Theory]
    [InlineData(1, 2, "fixed-2")]
    [InlineData(2, 1, "fixed-1")]
    [InlineData(1, 1, "fixed-1")]
    public async Task Newest_scan_wins(int firstDay, int secondDay, string expected)
    {
        await Store("fixed-1", firstDay);
        await Store("fixed-2", secondDay);

        Assert.Equal(expected, (await Entry())!.Value.FixedVersion?.Value);
        Assert.Equal(TestSnapshots.Day(Math.Max(firstDay, secondDay)), (await Entry())!.LastSeenAt);
    }

    // the values of all the reports share one object
    [Fact]
    public async Task Same_value_of_a_newer_scan_keeps_the_object()
    {
        await Store("fixed-1", 1);
        PackageVulnerability before = (await Entry())!.Value;

        await Store("fixed-1", 2);

        Assert.Same(before, (await Entry())!.Value);
        Assert.Equal(TestSnapshots.Day(2), (await Entry())!.LastSeenAt);
    }

    [Fact]
    public async Task Repeated_scan_writes_nothing()
    {
        await Store("fixed-1", 1);
        DetailEntry<PackageVulnerability>? before = await Entry();

        await Store("fixed-1", 1);

        Assert.Same(before, await Entry());
    }

    [Fact]
    public async Task Only_the_known_ones_are_given()
    {
        await Store("fixed-1", 1);

        IReadOnlyDictionary<PackageVulnerabilityKey, PackageVulnerability> found =
            await repository.GetDetails([Key, KeyOf("CVE-2026-0002"),], Ctx);

        Assert.Equal([Key,], found.Keys);
    }

    [Fact]
    public async Task Unused_detail_is_removed()
    {
        await Store("fixed-1", 1);

        Assert.True(await repository.RemoveIf(One, Key, (await Entry())!, Ctx));

        Assert.Null(await Entry());
        Assert.Empty(await repository.GetDetails([Key,], Ctx));
    }

    // a report that uses it arrived between the check and the removal
    [Fact]
    public async Task Detail_used_again_in_the_meantime_is_not_removed()
    {
        await Store("fixed-1", 1);
        DetailEntry<PackageVulnerability> seen = (await Entry())!;
        await Store("fixed-1", 2);

        Assert.False(await repository.RemoveIf(One, Key, seen, Ctx));

        Assert.NotNull(await Entry());
        Assert.False(await repository.RemoveIf(new ContextName("unknown"), Key, seen, Ctx));
    }

    [Fact]
    public async Task Clusters_do_not_mix()
    {
        await Store("fixed-1", 1);
        context = new ContextName("cluster-two");
        Assert.Empty(await repository.GetDetails([Key,], Ctx));
        await Store("fixed-2", 1);

        Assert.True(await repository.RemoveIf(context, Key, (await Entry())!, Ctx));

        context = One;
        Assert.Equal("fixed-1", (await repository.GetDetails([Key,], Ctx))[Key].FixedVersion?.Value);
    }

    // the reports of several types are stored at the same time
    [Fact]
    public async Task Newest_of_many_parallel_scans_wins()
    {
        await Parallel.ForEachAsync(
            Enumerable.Range(0, 500),
            Ctx,
            async (i, _) => await Store($"fixed-{i}", i)
        );

        Assert.Equal("fixed-499", (await Entry())!.Value.FixedVersion?.Value);
    }

    private static PackageVulnerabilityKey KeyOf(string cve) =>
        new(new VulnerabilityId(cve), new PackageKey("pkg:deb/debian/openssl"));

    private Task Store(string fixedVersion, int day) => repository.Upsert(
        new PackageVulnerability(Key, Severities.High, new VulnerabilityScore(7), new PackageVersion(fixedVersion)),
        TestSnapshots.Day(day),
        Ctx
    );

    private async Task<DetailEntry<PackageVulnerability>?> Entry() =>
        (await repository.GetEntries(Ctx)).GetValueOrDefault(context)?.GetValueOrDefault(Key);
}