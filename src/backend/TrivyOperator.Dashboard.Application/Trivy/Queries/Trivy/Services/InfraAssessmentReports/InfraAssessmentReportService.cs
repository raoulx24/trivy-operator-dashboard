using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.InfraAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.InfraAssessmentReports;

public sealed class InfraAssessmentReportService(
    IResourceProvider<InfraAssessmentReport, Uid> resourceProvider
) : QueryService, IInfraAssessmentReportService
{
    public async Task<IEnumerable<InfraAssessmentReportDto>> GetInfraAssessmentReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default)
    {
        IReadOnlyList<InfraAssessmentReport> reports = await TrivyQuerySupport.GetResources(resourceProvider, filter, ctx);

        return reports.Select(x => x.ToDto(filter));
    }

    public async Task<InfraAssessmentReportDto?> GetInfraAssessmentReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
    {
        InfraAssessmentReport? report =
            await resourceProvider.GetResource(new Uid(uid), ctx);

        return report?.ToDto();
    }

    public async Task<IEnumerable<InfraAssessmentReportDenormalizedDto>>
        GetInfraAssessmentReportDenormalizedDtos(
            string? namespaceName = null,
            CancellationToken ctx = default)
    {
        IReadOnlyList<InfraAssessmentReport> result = 
            await TrivyQuerySupport.GetResources(resourceProvider, namespaceName, ctx);
        
        return result.SelectMany(static report => report.ToDenormalizedDtos());
    }
    
    public async Task<string[]> GetActiveNamespaces(CancellationToken ctx = default)
    {
        IReadOnlySet<string> result = await TrivyQuerySupport.GetActiveNamespaces(resourceProvider, ctx);

        return [.. result,];
    }
}
