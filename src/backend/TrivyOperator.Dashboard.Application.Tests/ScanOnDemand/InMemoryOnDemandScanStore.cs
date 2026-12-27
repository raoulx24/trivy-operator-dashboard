using TrivyOperator.Dashboard.Domain.ScanOnDemand.Entities;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Tests.ScanOnDemand;

// as the real store: deleting a scan deletes the result too, when no later scan has replaced it
internal sealed class InMemoryOnDemandScanStore : IOnDemandScanStore
{
    private readonly Dictionary<Digest, OnDemandScanResult> results = [];
    private readonly Dictionary<ScanId, OnDemandScan> scans = [];

    // the next save of a scan fails
    public bool FailNextSave { get; set; }

    public Task SaveScanAsync(OnDemandScan scan, CancellationToken ctx = default)
    {
        if (FailNextSave)
        {
            FailNextSave = false;

            throw new IOException("made-up failure");
        }

        scans[scan.Id] = scan;

        return Task.CompletedTask;
    }

    public Task<OnDemandScan?> GetScanAsync(ScanId id, CancellationToken ctx = default) =>
        Task.FromResult(scans.GetValueOrDefault(id));

    public Task<IReadOnlyList<OnDemandScan>> GetScansAsync(CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<OnDemandScan>>([.. scans.Values,]);

    public Task DeleteScanAsync(OnDemandScan scan, CancellationToken ctx = default)
    {
        scans.Remove(scan.Id);
        if (results.TryGetValue(scan.ImageDigest, out OnDemandScanResult? result) && result.LastScanId == scan.Id)
        {
            results.Remove(scan.ImageDigest);
        }

        return Task.CompletedTask;
    }

    public Task SaveResultAsync(OnDemandScanResult result, CancellationToken ctx = default)
    {
        results[result.ImageDigest] = result;

        return Task.CompletedTask;
    }

    public Task<OnDemandScanResult?> GetResultAsync(Digest digest, CancellationToken ctx = default) =>
        Task.FromResult(results.GetValueOrDefault(digest));

    public Task DeleteResultAsync(Digest digest, CancellationToken ctx = default)
    {
        results.Remove(digest);

        return Task.CompletedTask;
    }
}