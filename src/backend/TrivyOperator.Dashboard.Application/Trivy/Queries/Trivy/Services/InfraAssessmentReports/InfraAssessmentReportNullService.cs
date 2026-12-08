using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.InfraAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.InfraAssessmentReports;

public class InfraAssessmentReportNullService : QueryNullService, IInfraAssessmentReportService
{
    public Task<IEnumerable<InfraAssessmentReportDto>> GetInfraAssessmentReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<InfraAssessmentReportDto>>([]);

    public Task<InfraAssessmentReportDto?> GetInfraAssessmentReportDtoByUid(
        string uid,
        CancellationToken ctx = default
    ) =>
        Task.FromResult<InfraAssessmentReportDto?>(null);

    public Task<IEnumerable<InfraAssessmentReportDenormalizedDto>> GetInfraAssessmentReportDenormalizedDtos(
        string? namespaceName = null,
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<InfraAssessmentReportDenormalizedDto>>([]);

    public Task<string[]> GetActiveNamespaces(CancellationToken ctx = default) => Task.FromResult<string[]>([]);
}
