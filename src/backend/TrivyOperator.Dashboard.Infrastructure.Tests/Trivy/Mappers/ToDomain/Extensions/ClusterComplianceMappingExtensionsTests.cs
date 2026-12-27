using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Models;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ClusterComplianceReports;
using TrivyOperator.Dashboard.Testing;
using k8s;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToDomain.Extensions;

public sealed class ClusterComplianceMappingExtensionsTests
{
    private const string Status = """
        "status": {
          "updateTimestamp": "2026-01-15T12:00:00Z",
          "summary": { "failCount": 3, "passCount": 97 },
          "summaryReport": { "id": "made-up-1.0", "title": "Made-up", "controlCheck": [
            { "id": "1.2", "name": "second", "severity": "LOW", "totalFail": 3 },
            { "id": "1.1", "name": "first", "severity": "HIGH" }
          ] }
        }
        """;

    [Fact]
    public void Specification_is_mapped()
    {
        ClusterComplianceReport report = Map(Status, null);

        ComplianceMetadata metadata = report.ComplianceMetadata;
        Assert.Equal(("made-up-1.0", "Made-up"), (metadata.Id.Value, metadata.Title.Value));
        Assert.Equal(("cis", "k8s"), (metadata.Type.Value, metadata.CompliancePlatform.Value));
        Assert.Equal("1.0", metadata.Version.Value);
        Assert.Equal([new ResourceUrl("https://example.com/1"),], metadata.RelatedResources);
        Assert.Equal("0 */6 * * *", report.Schedule.Value);
        Control[] controls = [.. metadata.Controls,];
        Assert.Equal(["1.1", "1.2",], controls.Select(x => x.Id.Value));
        Assert.Equal(Severities.High, controls[0].Severity);
        Assert.Equal([new ControlCheckId("AVD-KSV-0001"),], controls[0].Checks);
        Assert.Equal([new ControlCommandId("CMD-0001"),], controls[0].Commands);
        Assert.Empty(controls[1].Checks);
        Assert.Empty(controls[1].Commands);
    }

    [Fact]
    public void Result_is_joined_with_its_control()
    {
        ClusterComplianceReport report = Map(Status, null);

        Assert.Equal(new ComplianceSummary(3, 97), report.Summary);
        Assert.Equal(["1.2", "1.1",], report.ControlChecks.Select(x => x.Control.Id.Value));
        Assert.Equal([3, 0,], report.ControlChecks.Select(x => x.TotalFail.Value));
        Assert.Equal(new ControlDescription("the first one"), report.ControlChecks[1].Control.Description);
    }

    // the specification changed (an upgrade of the operator), and the status follows at the next run
    [Fact]
    public void Result_without_its_control_describes_itself()
    {
        ClusterComplianceReport report = Map(Status.Replace("\"1.1\"", "\"9.9\""), null);

        ControlResult result = report.ControlChecks[1];
        Assert.Equal(("9.9", "first"), (result.Control.Id.Value, result.Control.ControlName.Value));
        Assert.Equal(Severities.High, result.Control.Severity);
        Assert.False(result.Control.Description.IsValid);
        Assert.Empty(result.Control.Checks);
        Assert.Equal(["1.1", "1.2",], report.ComplianceMetadata.Controls.Select(x => x.Id.Value));
    }

    [Fact]
    public void Control_that_is_twice_in_the_specification_is_no_problem()
    {
        ClusterComplianceReport report = Map(Status, null, "1.1");

        Assert.Equal("first", report.ControlChecks[1].Control.ControlName.Value);
    }

    // the operator fills in the status only at the first run of the schedule
    [Theory]
    [InlineData("\"kind\": \"ClusterComplianceReport\"")]
    [InlineData("\"status\": { \"updateTimestamp\": \"2026-01-15T12:00:00Z\" }")]
    public void Report_that_did_not_run_yet_has_no_results(string status)
    {
        ClusterComplianceReport report = Map(status, null);

        Assert.Empty(report.ControlChecks);
        Assert.Equal(new ComplianceSummary(0, 0), report.Summary);
        Assert.Equal(2, report.ComplianceMetadata.Controls.Count);
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(1, 1)]
    public void Newest_run_wins(int knownDay, int expected)
    {
        ClusterComplianceReport known = TestReports.ClusterComplianceReport(
            "known",
            1,
            1,
            ("9.9", Severities.Low, 1)
        ) with
        {
            LastSeenAt = TestSnapshots.Day(knownDay),
        };

        ClusterComplianceReport merged = Map(Status, known);

        Assert.Equal(expected, merged.ControlChecks.Count);
        Assert.Equal(TestSnapshots.Day(Math.Max(0, knownDay)), merged.LastSeenAt);
    }

    private static ClusterComplianceReport Map(
        string status,
        ClusterComplianceReport? existing,
        string secondControlId = "1.2"
    ) =>
        KubernetesJson.Deserialize<ClusterComplianceReportCr>(
                $$"""
                {
                  "metadata": {
                    "name": "made-up-1.0", "uid": "00000000-0000-0000-0000-000000000001",
                    "creationTimestamp": "2026-01-14T08:00:00Z"
                  },
                  "spec": { "cron": "0 */6 * * *", "reportType": "summary", "compliance": {
                    "id": "made-up-1.0", "title": "Made-up", "description": "description", "type": "cis",
                    "platform": "k8s", "version": "1.0", "relatedResources": ["https://example.com/1"],
                    "controls": [
                      { "id": "1.1", "name": "first", "description": "the first one", "severity": "HIGH",
                        "checks": [ { "id": "AVD-KSV-0001" } ], "commands": [ { "id": "CMD-0001" } ] },
                      { "id": "{{secondControlId}}", "name": "second", "severity": "LOW" }
                    ]
                  } },
                  {{status}}
                }
                """
            )
            .ToClusterComplianceReport(existing);
}