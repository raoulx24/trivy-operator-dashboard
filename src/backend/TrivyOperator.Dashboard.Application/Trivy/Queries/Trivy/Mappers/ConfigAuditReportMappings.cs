using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ConfigAuditReportExtensions
{
    public static ConfigAuditReportDto ToDto(
        this ConfigAuditReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the details of its severities (see TrivyReportFilter)
    public static ConfigAuditReportDto ToDto(
        this ConfigAuditReport report,
        TrivyReportFilter filter)
    {
        return new ConfigAuditReportDto(
            Uid: report.Metadata.Uid.Value,
            ResourceName: report.Metadata.GetResourceName().Value,
            ResourceNamespace: report.Metadata.NamespaceName.Value,
            ResourceKind: report.Metadata.GetResourceKind().Value,
            CriticalCount: filter.Count(0, report.SeverityCounters.CriticalCount),
            HighCount: filter.Count(1, report.SeverityCounters.HighCount),
            MediumCount: filter.Count(2, report.SeverityCounters.MediumCount),
            LowCount: filter.Count(3, report.SeverityCounters.LowCount),
            UpdateTimestamp: report.LastSeenAt.Value,
            Details: [.. report.Checks.ToDetailDtos().Where(x => filter.IncludesSeverity(x.SeverityId)),]
        );
    }

    public static IEnumerable<ConfigAuditReportDenormalizedDto> ToDenormalizedDtos(
        this ConfigAuditReport report)
    {
        string uid = report.Metadata.Uid.Value;
        string resourceName = report.Metadata.GetResourceName().Value;
        string resourceNamespace = report.Metadata.NamespaceName.Value;
        string resourceKind = report.Metadata.GetResourceKind().Value;

        return report.Checks.ToDetailDtos().Select(detail =>
            new ConfigAuditReportDenormalizedDto(
                Uid: uid,
                ResourceName: resourceName,
                ResourceNamespace: resourceNamespace,
                ResourceKind: resourceKind,
                UpdateTimestamp: report.LastSeenAt.Value,
                Category: detail.Category,
                CheckId: detail.CheckId,
                Description: detail.Description,
                Remediation: detail.Remediation,
                SeverityId: detail.SeverityId,
                Title: detail.Title,
                Count: detail.Count
            )
        );
    }
}
