using TrivyOperator.Dashboard.Application.CveDetails.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.VulnerabilitySubjects.Services;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.CveDetails.Services;

// multi-context and file repository: the CVEs are looked for in the slim reports of the current context
public sealed class ReportEntriesCveDetailsSubjects(ReportEntriesVulnerabilityLookup lookup) : ICveDetailsSubjects
{
    public Task<bool> Contains(CveId id, CancellationToken ctx = default) =>
        id.IsValid ? lookup.Contains(new VulnerabilityId(id.Value), ctx) : Task.FromResult(false);
}
