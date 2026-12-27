using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ExposedSecretReports;
using TrivyOperator.Dashboard.Testing;
using k8s;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToDomain.Extensions;

public sealed class ExposedSecretMappingExtensionsTests
{
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private const string Json = """
        {
          "metadata": {
            "name": "replicaset-app", "namespace": "team-a", "uid": "00000000-0000-0000-0000-000000000001",
            "creationTimestamp": "2026-01-14T08:00:00Z", "labels": { "trivy-operator.container.name": "app" }
          },
          "report": {
            "updateTimestamp": "2026-01-15T12:00:00Z",
            "artifact": {
              "repository": "team/app", "tag": "1.0.0",
              "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
            },
            "registry": { "server": "registry.example.com" },
            "scanner": { "name": "Trivy", "vendor": "Aqua Security", "version": "0.70.0" },
            "summary": { "criticalCount": 1, "highCount": 2, "mediumCount": 3, "lowCount": 4 },
            "secrets": [ {
              "category": "GitHub", "match": "token=****", "ruleID": "github-pat", "severity": "CRITICAL",
              "target": "/app/settings", "title": "A token"
            } ]
          }
        }
        """;

    [Fact]
    public void Report_is_mapped()
    {
        ExposedSecretReport report = Map(null);

        Assert.Equal(new Digest(Digest), report.ImageDigest);
        Assert.Equal(TestReports.Image(), Assert.Single(report.Occurrences).ImageMeta);
        Assert.Equal(new SeverityCounters(1, 2, 3, 4, 0, 0), report.SeverityCounters);
        Assert.Equal(
            new Secret(
                new Rule(new Category("GitHub"), new RuleId("github-pat"), Severities.Critical, new Title("A token")),
                new Match("token=****"),
                new Target("/app/settings")
            ),
            Assert.Single(report.Secrets)
        );
    }

    [Theory]
    [InlineData(-1, "github-pat")]
    [InlineData(1, "known")]
    public void Newest_scan_of_an_image_wins(int knownDay, string expected)
    {
        ExposedSecretReport known = TestReports.ExposedSecretReport(
            new Digest(Digest),
            lastSeenAt: TestSnapshots.Day(knownDay),
            secrets: TestReports.Secret("known")
        );

        ExposedSecretReport merged = Map(known);

        Assert.Equal(expected, Assert.Single(merged.Secrets).Rule.RuleId.Value);
        Assert.Equal(2, merged.Occurrences.Count);
        Assert.Equal(TestSnapshots.Day(Math.Max(0, knownDay)), merged.LastSeenAt);
    }

    [Fact]
    public void Report_of_another_image_is_not_merged()
    {
        ExposedSecretReport other = TestReports.ExposedSecretReport(
            new Digest($"sha256:{new string('b', 64)}"),
            lastSeenAt: TestSnapshots.Day(1)
        );

        Assert.Equal(new Digest(Digest), Map(other).ImageDigest);
        Assert.Single(Map(other).Occurrences);
    }

    private static ExposedSecretReport Map(ExposedSecretReport? existing) =>
        KubernetesJson.Deserialize<ExposedSecretReportCr>(Json).ToVExposedSecretReport(existing);
}