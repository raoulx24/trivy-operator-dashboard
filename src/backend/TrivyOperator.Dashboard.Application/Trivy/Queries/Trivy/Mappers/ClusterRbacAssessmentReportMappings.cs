using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ClusterRbacAssessmentReportMappings
{
    public static ClusterRbacAssessmentReportDto ToDto(this ClusterRbacAssessmentReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the details of its severities (see TrivyReportFilter)
    public static ClusterRbacAssessmentReportDto
        ToDto(this ClusterRbacAssessmentReport report, TrivyReportFilter filter) => new(
        report.Metadata.Uid.ToString(),
        report.Metadata.GetResourceName().Value,
        filter.Count(0, report.SeverityCounters.CriticalCount),
        filter.Count(1, report.SeverityCounters.HighCount),
        filter.Count(2, report.SeverityCounters.MediumCount),
        filter.Count(3, report.SeverityCounters.LowCount),
        report.LastSeenAt.Value,
        [.. report.Checks.ToDetailDtos().Where(x => filter.IncludesSeverity(x.SeverityId)),]
    );

    public static IEnumerable<ClusterRbacAssessmentReportDenormalizedDto>
        ToDenormalizedDtos(this ClusterRbacAssessmentReport report) => report.Checks.ToDetailDtos()
        .Select(detail => new ClusterRbacAssessmentReportDenormalizedDto(
                report.Metadata.Uid.ToString(),
                report.Metadata.GetResourceName().Value,
                report.SeverityCounters.CriticalCount,
                report.SeverityCounters.HighCount,
                report.SeverityCounters.MediumCount,
                report.SeverityCounters.LowCount,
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
