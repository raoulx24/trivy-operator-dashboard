using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services.Abstractions;

public interface IAdvisoryDetailsService : IQueryService
{
    // see AdvisoryDetailsLookupOutcome; the dto is set only when Found
    Task<AdvisoryDetailsResult> GetById(string id, CancellationToken ctx = default);
}
