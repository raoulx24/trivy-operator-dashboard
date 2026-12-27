using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ClusterComplianceReports;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ReportSchemas.ClusterComplianceReports;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;

public static class ClusterComplianceMappingExtensions
{
    public static ClusterComplianceReport ToClusterComplianceReport(
        this ClusterComplianceReportCr cr,
        ClusterComplianceReport? existing
    )
    {
        Timestamp lastSeenAt = TrivySharedMappingExtensions.ResolveTimestamp(
            cr.StatusCr.UpdateTimestamp,
            cr.Metadata.CreationTimestamp,
            DateTime.UtcNow
        );

        ReportMetadata metadata = cr.Metadata.ToReportMetadata();

        // Existing report wins: preserve expensive compliance details.
        if (existing is not null && existing.LastSeenAt > lastSeenAt)
        {
            ClusterComplianceReport incomingHeader = existing with
            {
                Metadata = metadata,
                LastSeenAt = lastSeenAt,
                ControlChecks = [],
            };

            return existing.MergeFrom(incomingHeader);
        }

        ComplianceCr complianceCr = cr.SpecCr.ComplianceCr;

        List<Control> controls = [.. complianceCr.Controls.Select(ToControl),];

        ComplianceMetadata complianceMetadata = new(
            new ComplianceId(complianceCr.Id),
            new ComplianceTitle(complianceCr.Title),
            new ComplianceDescription(complianceCr.Description),
            new ComplianceType(complianceCr.Type),
            new CompliancePlatform(complianceCr.Platform),
            new ComplianceVersion(complianceCr.Version),
            [.. complianceCr.RelatedResources.Select(x => new ResourceUrl(x)),],
            controls
        );

        CronSchedule cronSchedule = new(cr.SpecCr.Cron);

        List<ControlResult> controlResults =
            [.. cr.StatusCr.SummaryReportCr?.ControlCheck.Select(x => x.ToControlResult(controls)) ?? [],];

        ClusterComplianceReport incoming = new(
            metadata,
            complianceMetadata,
            cr.StatusCr.SummaryCr.ToComplianceSummary(),
            cronSchedule,
            lastSeenAt,
            controlResults
        );

        return existing is null ? incoming : incoming.MergeFrom(existing);
    }

    private static Control ToControl(ControlCr cr) => new(
        new ControlId(cr.Id),
        new ControlName(cr.Name),
        new ControlDescription(cr.Description),
        new Severity(cr.SeverityCr.ToString()),
        [.. cr.Checks?.Select(x => new ControlCheckId(x.Id)) ?? [],],
        [.. cr.Commands?.Select(x => new ControlCommandId(x.Id)) ?? [],]
    );

    // the status follows the specification only at the next run of the schedule, so a result can be about a control
    // that the specification no longer has: then it is described by what the result itself says
    private static ControlResult ToControlResult(this ControlCheck cr, IReadOnlyCollection<Control> controls)
    {
        ControlId id = new(cr.Id);
        Control control = controls.FirstOrDefault(x => x.Id == id) ??
                          new Control(
                              id,
                              new ControlName(cr.Name),
                              new ControlDescription(null),
                              new Severity(cr.SeverityCr.ToString()),
                              [],
                              []
                          );

        return new ControlResult(control, new CheckResultTotalFail(cr.TotalFail));
    }

    private static ComplianceSummary ToComplianceSummary(this SummaryCr? cr) => new(
        cr?.FailCount ?? 0,
        cr?.PassCount ?? 0
    );
}
