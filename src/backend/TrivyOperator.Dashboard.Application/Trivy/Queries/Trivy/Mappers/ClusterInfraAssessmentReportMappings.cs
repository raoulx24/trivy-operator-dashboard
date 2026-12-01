using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ClusterInfraAssessmentReportMappings
{
    public static ClusterInfraAssessmentReportDto ToDto(
        this ClusterInfraAssessmentReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the details of its severities (see TrivyReportFilter)
    public static ClusterInfraAssessmentReportDto ToDto(
        this ClusterInfraAssessmentReport report,
        TrivyReportFilter filter)
    {
        return new ClusterInfraAssessmentReportDto(
            Uid: report.Metadata.Uid.Value,
            ResourceName: report.Metadata.GetResourceName().Value,
            ResourceKind: report.Metadata.GetResourceKind().Value,
            CriticalCount: filter.Count(0, report.SeverityCounters.CriticalCount),
            HighCount: filter.Count(1, report.SeverityCounters.HighCount),
            MediumCount: filter.Count(2, report.SeverityCounters.MediumCount),
            LowCount: filter.Count(3, report.SeverityCounters.LowCount),
            UpdateTimestamp: report.LastSeenAt.Value,
            Details: [.. report.Checks.ToDetailDtos().Where(x => filter.IncludesSeverity(x.SeverityId)),]
        );
    }

    public static IEnumerable<ClusterInfraAssessmentReportDenormalizedDto> ToDenormalizedDtos(
        this ClusterInfraAssessmentReport report)
    {
        return report.Checks.ToDetailDtos().Select(detail => new ClusterInfraAssessmentReportDenormalizedDto(
            Uid: report.Metadata.Uid.Value,
            ResourceName: report.Metadata.GetResourceName().Value,
            ResourceKind: report.Metadata.GetResourceKind().Value,
            UpdateTimestamp: report.LastSeenAt.Value,
            Category: detail.Category,
            CheckId: detail.CheckId,
            Description: detail.Description,
            Remediation: detail.Remediation,
            SeverityId: detail.SeverityId,
            Title: detail.Title,
            Count: detail.Count
        ));
    }
}
