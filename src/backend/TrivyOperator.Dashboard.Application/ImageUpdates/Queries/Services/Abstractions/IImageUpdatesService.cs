using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;

public interface IImageUpdatesService : IQueryService
{
    // the subjects of the current context with their results; a subject with no result yet is Pending
    Task<IReadOnlyList<ImageUpdateInfoDto>> GetAll(CancellationToken ctx = default);

    // the subjects of one running digest (one per tag)
    Task<IReadOnlyList<ImageUpdateInfoDto>> GetByDigest(string digest, CancellationToken ctx = default);

    // the builds of one tag (its history), as far as the digest lifetimes keep them
    Task<ImageTagBuildsDto> GetTagBuilds(
        string registry,
        string repository,
        string tag,
        CancellationToken ctx = default
    );

    // marks every tag digest and tag list as due and wakes up the processing
    void RequestRebuild();
}
