using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services;

public class AdvisoryDetailsNullService : QueryNullService, IAdvisoryDetailsService
{
    public Task<AdvisoryDetailsResult> GetById(string id, CancellationToken ctx = default) =>
        Task.FromResult(AdvisoryDetailsResult.Of(AdvisoryDetailsLookupOutcomes.Disabled));
}
