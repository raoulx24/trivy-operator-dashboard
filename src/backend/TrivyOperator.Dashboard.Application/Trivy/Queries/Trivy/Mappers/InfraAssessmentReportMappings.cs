using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class InfraAssessmentReportMappings
{
    public static InfraAssessmentReportDto ToDto(this InfraAssessmentReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the details of its severities (see TrivyReportFilter)
    public static InfraAssessmentReportDto ToDto(this InfraAssessmentReport report, TrivyReportFilter filter) => new(
        report.Metadata.Uid.Value,
        report.Metadata.GetResourceName().Value,
        report.Metadata.NamespaceName.Value,
        report.Metadata.GetResourceKind().Value,
        filter.Count(0, report.SeverityCounters.CriticalCount),
        filter.Count(1, report.SeverityCounters.HighCount),
        filter.Count(2, report.SeverityCounters.MediumCount),
        filter.Count(3, report.SeverityCounters.LowCount),
        report.LastSeenAt.Value,
        [.. report.Checks.ToDetailDtos().Where(x => filter.IncludesSeverity(x.SeverityId)),]
    );

    public static IEnumerable<InfraAssessmentReportDenormalizedDto>
        ToDenormalizedDtos(this InfraAssessmentReport report) => report.Checks.ToDetailDtos()
        .Select(detail => new InfraAssessmentReportDenormalizedDto(
                report.Metadata.Uid.Value,
                report.Metadata.GetResourceName().Value,
                report.Metadata.NamespaceName.Value,
                report.Metadata.GetResourceKind().Value,
                report.LastSeenAt.Value,
                detail.Category,
                detail.CheckId,
                detail.Description,
                detail.Remediation,
                detail.SeverityId,
                detail.Title,
                detail.Count
            )
        );
}
