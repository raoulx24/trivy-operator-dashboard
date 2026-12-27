using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.ScanOnDemand.Kubernetes;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Factories;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Kubernetes;

public sealed class ScanReportReaderTests
{
    private static readonly ResourceName PodName = new("sod-1");
    private static readonly string DigestA = $"sha256:{new string('a', 64)}";
    private static readonly string DigestB = $"sha256:{new string('b', 64)}";

    private static readonly HashSet<ScanReportType> All =
    [
        ScanReportType.VulnerabilityReport, ScanReportType.ExposedSecretReport, ScanReportType.SbomReport,
    ];

    private readonly FakeApiServer server = new();

    // the reports of the API server, by the name of their type in the address
    private readonly Dictionary<string, List<string>> reports = [];

    public ScanReportReaderTests()
    {
        server.Answer = request =>
        {
            string type = request.RequestUri!.AbsolutePath.Split('/')[^1];

            return (HttpStatusCode.OK, $$"""
                { "metadata": { }, "items": [ {{string.Join(",", reports.GetValueOrDefault(type) ?? [])}} ] }
                """);
        };
    }

    [Fact]
    public async Task Reports_of_the_pod_are_read()
    {
        Add("vulnerabilityreports", DigestA);
        Add("exposedsecretreports", DigestA);
        Add("sbomreports", DigestA);

        ScanReports result = await Read(All);

        Assert.Equal(new Digest(DigestA), result.ImageDigest);
        Assert.True(result.Present.SetEquals(All));
        Assert.All(
            server.Calls,
            x => Assert.StartsWith("GET /apis/aquasecurity.github.io/v1alpha1/namespaces/scans/", x)
        );
    }

    [Fact]
    public async Task Only_the_asked_types_are_read()
    {
        Add("vulnerabilityreports", DigestA);
        Add("sbomreports", DigestA);

        ScanReports result = await Read(new HashSet<ScanReportType> { ScanReportType.SbomReport, });

        Assert.Equal([ScanReportType.SbomReport,], result.Present);
        Assert.Single(server.Calls);
    }

    // several scans run at once, and the init container of the pod is scanned too
    [Fact]
    public async Task Reports_of_others_are_left_out()
    {
        Add("vulnerabilityreports", DigestB, pod: "sod-2");
        Add("vulnerabilityreports", DigestB, container: "wait-forever");
        Add("vulnerabilityreports", DigestB, kind: "ReplicaSet");
        Assert.Null((await Read(All)).VulnerabilityReport);
        Assert.False((await Read(All)).ImageDigest.IsValid);

        Add("vulnerabilityreports", DigestA);

        Assert.Equal(new Digest(DigestA), (await Read(All)).VulnerabilityReport?.ImageDigest);
    }

    [Fact]
    public async Task Newest_of_several_reports_is_used()
    {
        Add("vulnerabilityreports", DigestB, day: 1);
        Add("vulnerabilityreports", DigestA, day: 3);
        Add("vulnerabilityreports", DigestB, day: 2);

        Assert.Equal(new Digest(DigestA), (await Read(All)).ImageDigest);
    }

    // the tag moved between the two: the result would mix two images
    [Fact]
    public async Task Reports_of_different_images_are_refused()
    {
        Add("vulnerabilityreports", DigestA);
        Add("sbomreports", DigestB);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Read(All));
    }

    private void Add(
        string type,
        string digest,
        string pod = "sod-1",
        string container = "target",
        string kind = "Pod",
        int day = 1
    )
    {
        if (!reports.TryGetValue(type, out List<string>? list))
        {
            reports[type] = list = [];
        }

        list.Add(
            $$"""
            {
              "metadata": {
                "name": "report", "namespace": "scans", "uid": "00000000-0000-0000-0000-000000000001",
                "creationTimestamp": "2026-01-0{{day}}T08:00:00Z",
                "labels": { "trivy-operator.container.name": "{{container}}" },
                "ownerReferences": [ { "apiVersion": "v1", "kind": "{{kind}}", "name": "{{pod}}",
                  "uid": "00000000-0000-0000-0000-000000000002" } ]
              },
              "report": {
                "updateTimestamp": "2026-01-15T12:00:00Z",
                "artifact": { "repository": "team/app", "tag": "1.0", "digest": "{{digest}}" },
                "registry": { "server": "registry.example.com" }
              }
            }
            """
        );
    }

    private Task<ScanReports> Read(IReadOnlySet<ScanReportType> types) => new ScanReportReader(
        server.ClientFactory,
        FakeApiServer.Contexts,
        new TrivyReportCrdFactory(),
        Options.Create(new ScanOnDemandOptions { NamespaceName = "scans", }),
        NullLogger<ScanReportReader>.Instance
    ).ReadAsync(PodName, types, TestContext.Current.CancellationToken);
}