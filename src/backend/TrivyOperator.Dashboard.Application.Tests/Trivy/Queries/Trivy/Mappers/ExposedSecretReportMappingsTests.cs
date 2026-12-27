using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Mappers;

public sealed class ExposedSecretReportMappingsTests
{
    private static readonly ExposedSecretReport Report = TestReports.ExposedSecretReport(
        occurrences:
        [
            TestReports.Occurrence(TestReports.Image(tag: "2.0.0"), createdAt: TestSnapshots.Day(2)),
            TestReports.Occurrence(TestReports.Image(tag: "1.0.0"), "team-b", createdAt: TestSnapshots.Day(1)),
        ],
        secrets:
        [
            TestReports.Secret("token", Severities.Critical),
            TestReports.Secret("password", Severities.Medium),
        ]
    );

    [Fact]
    public void Image_has_the_name_of_its_newest_workload()
    {
        Assert.Equal("team/app:2.0.0", Report.ToDto().LastImageNameAndTag);
        Assert.Equal("2.0.0", Report.ToMinimalDto().ImageTag);
    }

    [Fact]
    public void Severity_filter_hides_the_secrets_and_their_count()
    {
        ExposedSecretReportImageDto dto = Report.ToDto(TrivyReportFilter.Create(null, "0").Payload);

        Assert.Equal((-1, 1), (dto.CriticalCount, dto.MediumCount));
        Assert.Equal("password", Assert.Single(dto.Details).RuleId);
    }

    [Fact]
    public void Namespace_filter_hides_the_workloads_of_the_others()
    {
        ExposedSecretReportImageDto dto = Report.ToDto(TrivyReportFilter.Create(["team-b",], null).Payload);

        Assert.Equal(["team-b",], dto.NamespaceNames);
        Assert.Equal("team/app:1.0.0", dto.LastImageNameAndTag);
        Assert.Single(dto.Resources);
    }

    // the id is the key of the row in the table, the match key the one of the comparison
    [Fact]
    public void Matches_of_one_rule_in_a_file_have_their_own_ids()
    {
        ExposedSecretReport report = TestReports.ExposedSecretReport(
            secrets:
            [
                TestReports.Secret("token"), TestReports.Secret("other", Severities.Low), TestReports.Secret("token"),
                TestReports.Secret("token"),
            ]
        );

        IReadOnlyList<ExposedSecretReportDetailDto> details = report.ToDto().Details;

        Assert.Equal(4, details.Select(x => x.Id).Distinct().Count());
        Assert.Equal(2, details.Select(x => x.MatchKey).Distinct().Count());
        // the same after a refresh, for another severity filter and for each workload
        Assert.Equal(details, report.ToDto().Details);
        Assert.Equal(
            details.Where(x => x.RuleId == "token"),
            report.ToDto(TrivyReportFilter.Create(null, "3").Payload).Details
        );
        Assert.Equal(details, Assert.Single(report.ToDtos()).Details);
    }

    [Fact]
    public void Export_has_a_row_for_each_workload_and_secret()
    {
        Assert.Equal(4, Report.ToDenormalizedDtos().Count);
        Assert.Equal(
            ["team-a", "team-b",],
            Report.ToDenormalizedDtos(new HashSet<int> { 0, }).Select(x => x.ResourceNamespace)
        );
    }
}