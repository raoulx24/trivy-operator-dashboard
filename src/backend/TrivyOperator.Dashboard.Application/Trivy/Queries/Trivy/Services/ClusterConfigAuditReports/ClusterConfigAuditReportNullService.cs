using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterConfigAuditReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterConfigAuditReports;

public class ClusterConfigAuditReportNullService : QueryNullService, IClusterConfigAuditReportService
{
    public Task<IEnumerable<ClusterConfigAuditReportDto>> GetClusterConfigAuditReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<ClusterConfigAuditReportDto>>([]);

    public Task<ClusterConfigAuditReportDto?> GetClusterConfigAuditReportDtoByUid(
        string uid,
        CancellationToken ctx = default
    ) => Task.FromResult<ClusterConfigAuditReportDto?>(null);

    public Task<IEnumerable<ClusterConfigAuditReportDenormalizedDto>> GetClusterConfigAuditReportDenormalizedDtos(
        CancellationToken ctx = default
    ) => Task.FromResult<IEnumerable<ClusterConfigAuditReportDenormalizedDto>>([]);
}
