using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services;

public class ImageUpdatesNullService : QueryNullService, IImageUpdatesService
{
    public Task<IReadOnlyList<ImageUpdateInfoDto>> GetAll(CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<ImageUpdateInfoDto>>([]);

    public Task<IReadOnlyList<ImageUpdateInfoDto>> GetByDigest(string digest, CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<ImageUpdateInfoDto>>([]);

    public Task<ImageTagBuildsDto> GetTagBuilds(
        string registry,
        string repository,
        string tag,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(
            new ImageTagBuildsDto(false, DateOnly.FromDateTime(DateTime.UtcNow), false, false, false, false, [])
        );

    public void RequestRebuild() { }
}
