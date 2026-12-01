using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterRbacAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterRbacAssessmentReports;

public class ClusterRbacAssessmentReportService(
    IResourceProvider<ClusterRbacAssessmentReport, Uid> resourceProvider
) : QueryService, IClusterRbacAssessmentReportService
{
    public async Task<ClusterRbacAssessmentReportDto?> GetClusterRbacAssessmentReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
    {
        ClusterRbacAssessmentReport? report = await resourceProvider.GetResource(new Uid(uid), ctx);
        
        return report?.ToDto();
    }

    public async Task<IEnumerable<ClusterRbacAssessmentReportDto>> GetClusterRbacAssessmentReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default)
    {
        IReadOnlyList<ClusterRbacAssessmentReport> reports =
            await TrivyQuerySupport.GetResources(resourceProvider, filter, ctx);

        return reports.Select(x => x.ToDto(filter));
    }

    public async Task<IEnumerable<ClusterRbacAssessmentReportDenormalizedDto>>
        GetClusterRbacAssessmentReportDenormalizedDtos(
            CancellationToken ctx = default)
    {
        IReadOnlyList<ClusterRbacAssessmentReport> reports =
            await resourceProvider.GetResources(ctx);

        return reports.SelectMany(x => x.ToDenormalizedDtos());
    }
}
