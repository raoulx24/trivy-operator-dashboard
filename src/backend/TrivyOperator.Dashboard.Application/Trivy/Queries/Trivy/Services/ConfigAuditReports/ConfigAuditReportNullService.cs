using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ConfigAuditReports.Abstractions;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ConfigAuditReports;

public class ConfigAuditReportNullService : QueryNullService, IConfigAuditReportService
{
    public Task<IEnumerable<ConfigAuditReportDto>> GetConfigAuditReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<ConfigAuditReportDto>>([]);

    public Task<ConfigAuditReportDto?> GetConfigAuditReportDtoByUid(string uid, CancellationToken ctx = default) =>
        Task.FromResult<ConfigAuditReportDto?>(null);

    public Task<IEnumerable<ConfigAuditReportDenormalizedDto>> GetConfigAuditReportDenormalizedDtos(
        string? namespaceName = null,
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<ConfigAuditReportDenormalizedDto>>([]);
    
    public Task<string[]> GetActiveNamespaces(CancellationToken ctx = default) => Task.FromResult<string[]>([]);
}
