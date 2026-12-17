using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;

// the advisories the provider may be asked about: the ids of the vulnerability reports of the current context
// (the dashboard is not an open proxy to the provider, unless AdvisoryDetails:AllowAnyId)
public interface IAdvisoryDetailsSubjects
{
    Task<bool> Contains(VulnerabilityId id, CancellationToken ctx = default);
}
