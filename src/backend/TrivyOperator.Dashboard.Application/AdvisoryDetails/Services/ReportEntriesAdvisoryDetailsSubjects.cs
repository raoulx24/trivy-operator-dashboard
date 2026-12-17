using TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.VulnerabilitySubjects.Services;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Services;

// multi-context and file repository: the advisories are looked for in the slim reports of the current context
public sealed class ReportEntriesAdvisoryDetailsSubjects(ReportEntriesVulnerabilityLookup lookup)
    : IAdvisoryDetailsSubjects
{
    public Task<bool> Contains(VulnerabilityId id, CancellationToken ctx = default) => lookup.Contains(id, ctx);
}
