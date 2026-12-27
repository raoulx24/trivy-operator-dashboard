using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ConfigAuditReports;
using TrivyOperator.Dashboard.Testing;
using k8s;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToDomain.Extensions;

public sealed class SecurityAssessmentMappingExtensionsTests
{
    private const string Json = """
        {
          "metadata": {
            "name": "replicaset-app", "namespace": "team-a", "uid": "00000000-0000-0000-0000-000000000001",
            "creationTimestamp": "2026-01-14T08:00:00Z"
          },
          "report": {
            "updateTimestamp": "2026-01-15T12:00:00Z",
            "scanner": { "name": "Trivy", "vendor": "Aqua Security", "version": "0.70.0" },
            "summary": { "criticalCount": 0, "highCount": 1, "mediumCount": 0, "lowCount": 0 },
            "checks": [
              { "category": "Security", "checkID": "KSV-0001", "description": "description", "severity": "HIGH",
                "remediation": "remediation", "success": false, "title": "title" },
              { "category": "Security", "checkID": "KSV-0002", "severity": "LOW", "success": true, "title": "passed" }
            ]
          }
        }
        """;

    // the passed ones are most of the report and no page shows them
    [Fact]
    public void Only_the_failed_checks_are_kept()
    {
        ConfigAuditReport report = Map(Json, null);

        Assert.Equal(
            new Check(
                new Category("Security"),
                new CheckId("KSV-0001"),
                new Description("description"),
                new Remediation("remediation"),
                Severities.High,
                new Title("title")
            ),
            Assert.Single(report.Checks)
        );
        Assert.Equal(1, report.SeverityCounters.HighCount);
        Assert.Equal("team-a", report.Metadata.NamespaceName.Value);
    }

    [Theory]
    [InlineData(-1, "KSV-0001")]
    [InlineData(1, "KNOWN")]
    public void Newest_scan_wins(int knownDay, string expected)
    {
        ConfigAuditReport known = TestReports.Assessment<ConfigAuditReport>(
            "team-a",
            lastSeenAt: TestSnapshots.Day(knownDay),
            checks: TestReports.Check("KNOWN")
        );

        ConfigAuditReport merged = Map(Json, known);

        Assert.Equal(expected, Assert.Single(merged.Checks).CheckId.Value);
        Assert.Equal(TestSnapshots.Day(Math.Max(0, knownDay)), merged.LastSeenAt);
    }

    // optional in the CRD
    [Fact]
    public void Report_without_a_time_uses_the_one_of_the_object()
    {
        ConfigAuditReport report = Map(Json.Replace("\"updateTimestamp\": \"2026-01-15T12:00:00Z\",", ""), null);

        Assert.Equal(new Timestamp(new DateTime(2026, 1, 14, 8, 0, 0, DateTimeKind.Utc)), report.LastSeenAt);
    }

    private static ConfigAuditReport Map(string json, ConfigAuditReport? existing) =>
        KubernetesJson.Deserialize<ConfigAuditReportCr>(json)
            .ToSecurityAssessmentReport<ConfigAuditReportCr, ConfigAuditReport, Uid>(existing);
}