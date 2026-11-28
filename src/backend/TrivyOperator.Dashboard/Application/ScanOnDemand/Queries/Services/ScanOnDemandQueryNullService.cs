using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Queries.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;

namespace TrivyOperator.Dashboard.Application.ScanOnDemand.Queries.Services;

// the feature is not composed; unavailableReason: set when it is configured but cannot be composed (e.g. multi-context)
public sealed class ScanOnDemandQueryNullService(string? unavailableReason) : IScanOnDemandQueryService
{
    private const string NotEnabled = "Scan on demand is not enabled.";

    public bool IsEnabled => false;

    public string? UnavailableReason => unavailableReason;

    public IReadOnlyList<string> AllowedReportTypes => [];

    public Task<ScanSubmitResult> SubmitAsync(
        ScanSubmitRequestDto request,
        string? requestedBy,
        CancellationToken ctx = default)
        => Task.FromResult(new ScanSubmitResult(null, [unavailableReason ?? NotEnabled,]));

    public Task<IReadOnlyList<OnDemandScanDto>> GetScansAsync(CancellationToken ctx = default)
        => Task.FromResult<IReadOnlyList<OnDemandScanDto>>([]);

    public Task<OnDemandScanDto?> GetScanAsync(string id, CancellationToken ctx = default)
        => Task.FromResult<OnDemandScanDto?>(null);

    public Task<ScanCancelResult> CancelScanAsync(string id, CancellationToken ctx = default)
        => Task.FromResult(ScanCancelResult.NotFound);

    public Task<ScanDeleteResult> DeleteScanAsync(string id, CancellationToken ctx = default)
        => Task.FromResult(ScanDeleteResult.NotFound);

    public Task<OnDemandScanResultDto?> GetResultAsync(string digest, CancellationToken ctx = default)
        => Task.FromResult<OnDemandScanResultDto?>(null);

    public Task<CycloneDxBom?> GetResultCycloneDxAsync(string digest, CancellationToken ctx = default)
        => Task.FromResult<CycloneDxBom?>(null);

    public Task<SpdxBom?> GetResultSpdxAsync(string digest, CancellationToken ctx = default)
        => Task.FromResult<SpdxBom?>(null);

    public Task DeleteResultAsync(string digest, CancellationToken ctx = default)
        => Task.CompletedTask;
}
