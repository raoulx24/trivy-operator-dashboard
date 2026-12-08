using TrivyOperator.Dashboard.Application.Shared.Queries.Identity;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ClusterComplianceReportMappings
{
    public static ClusterComplianceReportDto ToDto(this ClusterComplianceReport report)
    {
        ClusterComplianceReportDetailDto[] details =
        [
            .. report.ControlChecks.Select(ToDto),
        ];

        return new ClusterComplianceReportDto(
            report.Metadata.Name.Value,
            report.Metadata.Uid.Value,
            report.ComplianceMetadata.Description.Value,
            report.ComplianceMetadata.CompliancePlatform.Value,
            [
                .. report.ComplianceMetadata.RelatedResources.Select(x => x.InitialValue),
            ],
            report.ComplianceMetadata.Title.Value,
            report.ComplianceMetadata.Type.Value,
            report.ComplianceMetadata.Version.Value,
            report.Schedule.Value,
            report.ComplianceMetadata.Id.Value,
            report.Summary.PassCount,
            report.Summary.FailCount,
            CountFailed(details, 0),
            CountFailed(details, 1),
            CountFailed(details, 2),
            CountFailed(details, 3),
            report.LastSeenAt.Value,
            details
        );
    }

    public static IEnumerable<ClusterComplianceReportDenormalizedDto> ToDenormalizedDtos(
        this ClusterComplianceReport report
    ) => report.ControlChecks.Select(controlCheck => new ClusterComplianceReportDenormalizedDto(
            report.Metadata.Name.Value,
            report.Metadata.Uid.Value,
            report.ComplianceMetadata.Description.Value,
            report.ComplianceMetadata.CompliancePlatform.Value,
            [
                .. report.ComplianceMetadata.RelatedResources.Select(x => x.InitialValue),
            ],
            report.ComplianceMetadata.Title.Value,
            report.ComplianceMetadata.Type.Value,
            report.ComplianceMetadata.Version.Value,
            report.Schedule.Value,
            report.ComplianceMetadata.Id.Value,
            report.Summary.PassCount,
            report.Summary.FailCount,
            report.LastSeenAt.Value,
            controlCheck.Control.Id.Value,
            controlCheck.Control.ControlName.Value,
            controlCheck.Control.Description.Value,
            controlCheck.Control.Severity.Rank,
            [.. controlCheck.Control.Checks.Select(x => x.Value),],
            [.. controlCheck.Control.Commands.Select(x => x.Value),],
            controlCheck.TotalFail.Value
        )
    );

    private static ClusterComplianceReportDetailDto ToDto(ControlResult controlCheck)
    {
        string matchKey = DeterministicId.Create(controlCheck.Control.Id.Value).ToString();

        return new ClusterComplianceReportDetailDto(
            controlCheck.Control.Id.Value,
            matchKey,
            controlCheck.Control.ControlName.Value,
            controlCheck.Control.Description.Value,
            controlCheck.Control.Severity.Rank,
            [.. controlCheck.Control.Checks.Select(x => x.Value),],
            [.. controlCheck.Control.Commands.Select(x => x.Value),],
            controlCheck.TotalFail.Value
        );
    }

    private static int CountFailed(IEnumerable<ClusterComplianceReportDetailDto> details, int severityRank) =>
        details.Count(x => x.SeverityId == severityRank && x.TotalFail > 0);
}
