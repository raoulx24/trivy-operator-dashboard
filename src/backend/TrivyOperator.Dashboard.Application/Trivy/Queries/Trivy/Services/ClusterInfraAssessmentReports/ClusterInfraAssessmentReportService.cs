using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterInfraAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterInfraAssessmentReports;

public sealed class ClusterInfraAssessmentReportService(
    IResourceProvider<ClusterInfraAssessmentReport, Uid> resourceProvider
) : QueryService, IClusterInfraAssessmentReportService
{
    // the full reports: the summaries have no checks
    public async Task<IEnumerable<ClusterInfraAssessmentReportDto>> GetClusterInfraAssessmentReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default)
    {
        IReadOnlyList<ClusterInfraAssessmentReport> reports =
            await TrivyQuerySupport.GetResources(resourceProvider, filter, ctx);

        return reports.Select(x => x.ToDto(filter));
    }

    public async Task<ClusterInfraAssessmentReportDto?> GetClusterInfraAssessmentReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
    {
        ClusterInfraAssessmentReport? report = await resourceProvider.GetResource(new Uid(uid), ctx);

        return report?.ToDto();
    }

    public async Task<IEnumerable<ClusterInfraAssessmentReportDenormalizedDto>>
        GetClusterInfraAssessmentReportDenormalizedDtos(CancellationToken ctx = default)
    {
        IReadOnlyList<ClusterInfraAssessmentReport> reports = await resourceProvider.GetResourceSummaries(ctx);

        return reports.SelectMany(static x => x.ToDenormalizedDtos());
    }
}
