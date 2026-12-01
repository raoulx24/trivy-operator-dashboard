using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports.Abstractions;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports;

public class ExposedSecretReportNullService : QueryNullService, IExposedSecretReportService
{
    public Task<IEnumerable<ExposedSecretReportDto>> GetExposedSecretReportDtos(
        string? namespaceName = null,
        CancellationToken ctx = default)
        => Task.FromResult<IEnumerable<ExposedSecretReportDto>>([]);

    public Task<ExposedSecretReportDto?> GetExposedSecretReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
        => Task.FromResult<ExposedSecretReportDto?>(null);

    public Task<IEnumerable<ExposedSecretReportDenormalizedDto>>
        GetExposedSecretReportDenormalizedDtos(
            string? namespaceName = null,
            CancellationToken ctx = default)
        => Task.FromResult<IEnumerable<ExposedSecretReportDenormalizedDto>>([]);

    public Task<QueryResponse<IEnumerable<ExposedSecretReportImageDto>>>
        GetExposedSecretReportImageDtos(
            string? namespaceName = null,
            string? excludedSeverities = null,
            CancellationToken ctx = default)
        => Task.FromResult(new QueryResponse<IEnumerable<ExposedSecretReportImageDto>>([], null));

    public Task<IEnumerable<ExposedSecretReportImageMinimalDto>> GetExposedSecretReportImageMinimalDtos(
        CancellationToken ctx = default)
        => Task.FromResult<IEnumerable<ExposedSecretReportImageMinimalDto>>([]);

    public Task<ExposedSecretReportImageDto?> GetExposedSecretReportImageDtoByDigest(
        string digest,
        CancellationToken ctx = default)
        => Task.FromResult<ExposedSecretReportImageDto?>(null);

    public Task<string[]> GetActiveNamespaces(CancellationToken ctx = default) => Task.FromResult<string[]>([]);
}
