using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Shared;

public sealed class TrivyQuerySupportTests
{
    private static readonly VulnerabilityReport CriticalInA = Report('a', Severities.Critical, "team-a");
    private static readonly VulnerabilityReport LowInAAndB = Report('b', Severities.Low, "team-a", "team-b");
    private static readonly VulnerabilityReport CriticalInB = Report('c', Severities.Critical, "team-b");

    private readonly InMemoryResourceProvider<VulnerabilityReport, Digest> provider =
        new(CriticalInA, LowInAAndB, CriticalInB);

    [Theory]
    [InlineData(null, null, "abc")]
    [InlineData("team-a", null, "ab")]
    [InlineData(null, "1,2,3,4", "ac")]
    [InlineData("team-b", "1,2,3,4", "c")]
    [InlineData("team-c", null, "")]
    public async Task Reports_are_of_the_asked_namespaces_and_severities(
        string? namespaceName,
        string? excluded,
        string expected
    )
    {
        TrivyReportFilter filter = TrivyReportFilter
            .Create(namespaceName is null ? null : [namespaceName,], excluded)
            .Payload;

        Assert.Equal(
            expected,
            Names(await TrivyQuerySupport.GetResources(provider, filter, TestContext.Current.CancellationToken))
        );
    }

    [Fact]
    public async Task Reports_of_one_namespace()
    {
        CancellationToken ctx = TestContext.Current.CancellationToken;

        Assert.Equal("bc", Names(await TrivyQuerySupport.GetResources(provider, "team-b", ctx)));
        Assert.Equal("abc", Names(await TrivyQuerySupport.GetResources(provider, (string?)null, ctx)));
    }

    // a report of an image is found by the id of any of its workloads
    [Fact]
    public async Task Report_is_found_by_the_id_of_a_workload()
    {
        CancellationToken ctx = TestContext.Current.CancellationToken;
        string uid = LowInAAndB.Occurrences[1].Metadata.Uid.Value;

        Assert.Same(LowInAAndB, await TrivyQuerySupport.GetImageDigestReportDtoByUid(provider, uid, ctx));
        Assert.Null(await TrivyQuerySupport.GetImageDigestReportDtoByUid(provider, Uid.CreateUid().Value, ctx));
    }

    [Fact]
    public async Task Active_namespaces_are_the_ones_of_the_workloads() => Assert.Equal(
        ["team-a", "team-b",],
        (await TrivyQuerySupport.GetActiveNamespaces(provider, TestContext.Current.CancellationToken)).Order()
    );

    private static VulnerabilityReport Report(char digest, Severity severity, params string[] namespaces) =>
        TestReports.VulnerabilityReport(
            new Digest($"sha256:{new string(digest, 64)}"),
            [.. namespaces.Select(x => TestReports.Occurrence(namespaceName: x)),],
            vulnerabilities: TestReports.Vulnerability(severity: severity)
        );

    private static string Names(IEnumerable<VulnerabilityReport> reports) =>
        string.Concat(reports.Select(x => x.ImageDigest.Value[^1]).Order());
}