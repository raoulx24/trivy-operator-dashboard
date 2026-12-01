using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services;

public class EndOfLifeNullService : QueryNullService, IEndOfLifeService
{
    public Task<IReadOnlyList<EolInfoDto>> GetAll(EolSubjectKindModel kind, CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<EolInfoDto>>([]);

    public Task<IReadOnlyList<EolInfoDto>> GetByName(EolSubjectKindModel kind, string name, CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<EolInfoDto>>([]);

    public Task<EolInfoDto?> GetByNameAndVersion(
        EolSubjectKindModel kind,
        string name,
        string version,
        CancellationToken ctx = default) => Task.FromResult<EolInfoDto?>(null);

    public void RequestRebuild() { }
}
