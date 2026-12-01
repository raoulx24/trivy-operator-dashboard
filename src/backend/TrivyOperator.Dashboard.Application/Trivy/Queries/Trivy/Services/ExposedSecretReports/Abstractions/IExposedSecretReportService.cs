using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports.Abstractions;

public interface IExposedSecretReportService : IQueryService
{
    Task<IEnumerable<ExposedSecretReportDto>> GetExposedSecretReportDtos(
        string? namespaceName = null,
        CancellationToken ctx = default);

    Task<ExposedSecretReportDto?> GetExposedSecretReportDtoByUid(
        string uid,
        CancellationToken ctx = default);

    Task<IEnumerable<ExposedSecretReportDenormalizedDto>>
        GetExposedSecretReportDenormalizedDtos(
            string? namespaceName = null,
            CancellationToken ctx = default);

    Task<IEnumerable<ExposedSecretReportImageDto>>
        GetExposedSecretReportImageDtos(
            TrivyReportFilter filter,
            CancellationToken ctx = default);

    Task<IEnumerable<ExposedSecretReportImageMinimalDto>> GetExposedSecretReportImageMinimalDtos(
        CancellationToken ctx = default);

    Task<ExposedSecretReportImageDto?> GetExposedSecretReportImageDtoByDigest(
        string digest,
        CancellationToken ctx = default);

    Task<string[]> GetActiveNamespaces(CancellationToken ctx = default);
}
