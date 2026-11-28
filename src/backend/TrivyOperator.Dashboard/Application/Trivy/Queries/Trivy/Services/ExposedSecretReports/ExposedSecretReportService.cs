using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports;

public class ExposedSecretReportService(
    IResourceProvider<ExposedSecretReport, Digest> resourceProvider)
    : QueryService, IExposedSecretReportService
{
    public async Task<IEnumerable<ExposedSecretReportDto>> GetExposedSecretReportDtos(
        string? namespaceName = null,
        CancellationToken ctx = default)
    {
        IReadOnlyList<ExposedSecretReport> result = 
            await TrivyQuerySupport.GetResources(resourceProvider, namespaceName, ctx);
        
        return result.SelectMany(static x => x.ToDtos());
    }

    public async Task<ExposedSecretReportDto?> GetExposedSecretReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
    {
        ExposedSecretReport? report = 
            await TrivyQuerySupport.GetImageDigestReportDtoByUid(resourceProvider, uid, ctx);

        return report?.ToDtos().FirstOrDefault(x => x.Uid == uid.ToLowerInvariant());
    }

    public async Task<IEnumerable<ExposedSecretReportDenormalizedDto>>
        GetExposedSecretReportDenormalizedDtos(
            string? namespaceName = null,
            CancellationToken ctx = default)
    {
        IReadOnlyList<ExposedSecretReport> reports =
            await TrivyQuerySupport.GetResources(resourceProvider, namespaceName, ctx);

        return reports.SelectMany(static x => x.ToDenormalizedDtos());
    }

    public async Task<QueryResponse<IEnumerable<ExposedSecretReportImageDto>>>
        GetExposedSecretReportImageDtos(
            string? namespaceName = null,
            string? excludedSeverities = null,
            CancellationToken ctx = default)
    {
        QueryResponse<IReadOnlyList<ExposedSecretReport>> result = 
            await TrivyQuerySupport.GetResources(resourceProvider, namespaceName, excludedSeverities, ctx);
        
        return new QueryResponse<IEnumerable<ExposedSecretReportImageDto>>(
            result.Payload.Select(static x => x.ToDto()),
            result.Error);
    }

    public async Task<IEnumerable<ExposedSecretReportImageMinimalDto>> GetExposedSecretReportImageMinimalDtos(
        CancellationToken ctx = default)
    {
        IReadOnlyList<ExposedSecretReport> summaries = await resourceProvider.GetResourceSummaries(ctx);

        return summaries.Select(static x => x.ToMinimalDto());
    }

    public async Task<ExposedSecretReportImageDto?> GetExposedSecretReportImageDtoByDigest(
        string digest,
        CancellationToken ctx = default)
    {
        ExposedSecretReport? report = await resourceProvider.GetResource(new Digest(digest), ctx);

        return report?.ToDto();
    }

    public async Task<string[]> GetActiveNamespaces(CancellationToken ctx = default)
    {
        IReadOnlySet<string> result = await TrivyQuerySupport.GetActiveNamespaces(resourceProvider, ctx);

        return [.. result,];
    }
}
