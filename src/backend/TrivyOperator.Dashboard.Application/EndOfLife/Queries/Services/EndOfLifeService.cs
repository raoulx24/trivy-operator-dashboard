using TrivyOperator.Dashboard.Application.EndOfLife.Abstractions;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services;

// the subjects (Trivy side) drive the result; subjects not processed yet are returned as Pending
public class EndOfLifeService(
    ICache<EolSubject, Timestamp> subjects,
    ICache<EolSubject, EolInfo> eolInfos,
    IEndOfLifeRefreshTrigger trigger) : QueryService, IEndOfLifeService
{
    public Task<IReadOnlyList<EolInfoDto>> GetAll(EolSubjectKindModel kind, CancellationToken ctx = default)
    {
        EolSubjectKind domainKind = kind.ToEolSubjectKind();

        return Task.FromResult(GetDtos(subject => subject.Kind == domainKind));
    }

    public Task<IReadOnlyList<EolInfoDto>> GetByName(EolSubjectKindModel kind, string name, CancellationToken ctx = default)
    {
        EolSubject probe = new(kind.ToEolSubjectKind(), name, null);

        return Task.FromResult(GetDtos(subject => subject.Kind == probe.Kind && subject.Name == probe.Name));
    }

    public Task<EolInfoDto?> GetByNameAndVersion(
        EolSubjectKindModel kind,
        string name,
        string version,
        CancellationToken ctx = default)
    {
        EolSubject subject = new(kind.ToEolSubjectKind(), name, version);

        EolInfoDto? result = subjects.ContainsKey(subject)
            ? GetEolInfo(subject).ToEolInfoDto()
            : null;

        return Task.FromResult(result);
    }

    public void RequestRebuild() => trigger.RequestRebuild();

    private IReadOnlyList<EolInfoDto> GetDtos(Func<EolSubject, bool> predicate) =>
    [
        .. subjects.Keys
            .Where(predicate)
            .OrderBy(static subject => subject.Name, StringComparer.Ordinal)
            .ThenBy(static subject => subject.Version, StringComparer.Ordinal)
            .Select(subject => GetEolInfo(subject).ToEolInfoDto()),
    ];

    private EolInfo GetEolInfo(EolSubject subject) =>
        eolInfos.TryGetValue(subject, out EolInfo? eolInfo) ? eolInfo : EolInfo.Pending(subject);
}
