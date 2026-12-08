using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Trivy.Entities;

public sealed record RbacAssessmentReport(
    ReportMetadata Metadata,
    Scanner Scanner,
    SeverityCounters SeverityCounters,
    Timestamp LastSeenAt,
    IReadOnlyList<Check> Checks
) : IResourceReport<RbacAssessmentReport>, ISecurityAssessmentReport<RbacAssessmentReport, Uid>,
    ISlimmable<RbacAssessmentReportSlim>, IHasSeverityCounters, INamespacedTrivyReport
{
    public Uid Id => Metadata.Uid;
    public bool HasNamespaceName(NamespaceName namespaceName) => Metadata.NamespaceName == namespaceName;

    public RbacAssessmentReport MergeFrom(RbacAssessmentReport other)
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

    public bool IsOtherNewer(RbacAssessmentReport other) => other.LastSeenAt >= LastSeenAt;

    public RbacAssessmentReport WithChecks(IReadOnlyList<Check> checks) => this with
    {
        Checks = checks,
    };

    public RbacAssessmentReportSlim ToSlim() => new(
        Metadata,
        Scanner,
        SeverityCounters,
        LastSeenAt,
        [.. Checks.Select(static x => x.CheckId),]
    );
}
