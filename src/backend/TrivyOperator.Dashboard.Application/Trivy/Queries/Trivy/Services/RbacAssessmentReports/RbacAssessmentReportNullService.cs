using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.RbacAssessmentReports.Abstractions;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.RbacAssessmentReports;

public class RbacAssessmentReportNullService : QueryNullService, IRbacAssessmentReportService
{
    public Task<IEnumerable<RbacAssessmentReportDenormalizedDto>> GetRbacAssessmentReportDenormalizedDtos(
        string? namespaceName = null,
        CancellationToken ctx = default)
        => Task.FromResult<IEnumerable<RbacAssessmentReportDenormalizedDto>>([]);

    public Task<IEnumerable<RbacAssessmentReportDto>> GetRbacAssessmentReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default)
        => Task.FromResult<IEnumerable<RbacAssessmentReportDto>>([]);
    
    public Task<RbacAssessmentReportDto?> GetRbacAssessmentReportDtoByUid(
        string uid,
        CancellationToken ctx = default) 
        => Task.FromResult<RbacAssessmentReportDto?>(null);
    
    public Task<string[]> GetActiveNamespaces(CancellationToken ctx = default) => Task.FromResult<string[]>([]);
}
