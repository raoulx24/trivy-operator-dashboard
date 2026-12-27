using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Details;
using TrivyOperator.Dashboard.Domain.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the details that were stored, in order; the moments are the ones of the reports
internal sealed class RecordedDetailStore<TDetail, TId> : IDetailRepository<TDetail, TId>
    where TDetail : IDetail<TId>
    where TId : notnull
{
    public List<TDetail> Stored { get; } = [];

    public List<Timestamp> Moments { get; } = [];

    public Task Upsert(TDetail detail, Timestamp lastSeenAt, CancellationToken ctx = default)
    {
        Stored.Add(detail);
        Moments.Add(lastSeenAt);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<TId, TDetail>> GetDetails(IEnumerable<TId> ids, CancellationToken ctx = default)
    {
        HashSet<TId> wanted = [.. ids,];

        return Task.FromResult<IReadOnlyDictionary<TId, TDetail>>(
            Stored.Where(x => wanted.Contains(x.Id)).ToDictionary(x => x.Id)
        );
    }

    public Task<bool> RemoveIf(
        ContextName contextName,
        TId id,
        DetailEntry<TDetail> expected,
        CancellationToken ctx = default
    ) => throw new NotSupportedException();

    public Task<IReadOnlyDictionary<ContextName, IReadOnlyDictionary<TId, DetailEntry<TDetail>>>> GetEntries(
        CancellationToken ctx = default
    ) => throw new NotSupportedException();
}