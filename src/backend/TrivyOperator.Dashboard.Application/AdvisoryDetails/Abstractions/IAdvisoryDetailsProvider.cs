using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;

public interface IAdvisoryDetailsProvider
{
    // one advisory (not a CVE) from OSV.dev
    // Ok - found (also when withdrawn); NotListed - unknown to the provider; Error - failed or rate limited (the
    // message says when to retry)
    // url and timeout come from the provider's options
    Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>> GetAdvisory(
        VulnerabilityId id,
        CancellationToken ctx = default
    );
}
