using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Details;
using TrivyOperator.Dashboard.Domain.Shared.Details.Abstractions;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the details stores; when an id is given twice, the first one is kept
internal sealed class InMemoryDetailProvider<TDetail, TId>(params IEnumerable<TDetail> details)
    : IDetailProvider<TDetail, TId>
    where TDetail : IDetail<TId>
    where TId : notnull
{
    private readonly Dictionary<TId, TDetail> details = details.DistinctBy(x => x.Id).ToDictionary(x => x.Id);

    public Task<IReadOnlyDictionary<TId, TDetail>> GetDetails(IEnumerable<TId> ids, CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyDictionary<TId, TDetail>>(
            ids.Distinct().Where(details.ContainsKey).ToDictionary(x => x, x => details[x])
        );

    public Task<IReadOnlyDictionary<ContextName, IReadOnlyDictionary<TId, DetailEntry<TDetail>>>> GetEntries(
        CancellationToken ctx = default
    ) => throw new NotSupportedException();
}