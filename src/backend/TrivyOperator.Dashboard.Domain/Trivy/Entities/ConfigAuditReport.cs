using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Trivy.Entities;

public sealed record ConfigAuditReport(
    ReportMetadata Metadata,
    Scanner Scanner,
    SeverityCounters SeverityCounters,
    Timestamp LastSeenAt,
    IReadOnlyList<Check> Checks
) : IResourceReport<ConfigAuditReport>, ISecurityAssessmentReport<ConfigAuditReport, Uid>,
    ISlimmable<ConfigAuditReportSlim>, IHasSeverityCounters, INamespacedTrivyReport
{
    public Uid Id => Metadata.Uid;
    public bool HasNamespaceName(NamespaceName namespaceName) => Metadata.NamespaceName == namespaceName;

    public ConfigAuditReport MergeFrom(ConfigAuditReport other)
    {
        bool otherIsNewer = IsOtherNewer(other);

        return this with
        {
            Metadata = other.Metadata,
            Scanner = otherIsNewer ? other.Scanner : Scanner,
            SeverityCounters = otherIsNewer ? other.SeverityCounters : SeverityCounters,
            LastSeenAt = otherIsNewer ? other.LastSeenAt : LastSeenAt,
            Checks = otherIsNewer ? other.Checks : Checks,
        };
    }

    public bool IsOtherNewer(ConfigAuditReport other) => other.LastSeenAt >= LastSeenAt;

    public ConfigAuditReport WithChecks(IReadOnlyList<Check> checks) => this with
    {
        Checks = checks,
    };

    public ConfigAuditReportSlim ToSlim() => new(
        Metadata,
        Scanner,
        SeverityCounters,
        LastSeenAt,
        [.. Checks.Select(static x => x.CheckId),]
    );
}
