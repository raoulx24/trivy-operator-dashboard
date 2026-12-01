using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterConfigAuditReports.Abstractions;

public interface IClusterConfigAuditReportService : IQueryService
{
    Task<IEnumerable<ClusterConfigAuditReportDto>> GetClusterConfigAuditReportDtos(
            TrivyReportFilter filter,
            CancellationToken ctx = default);

    Task<ClusterConfigAuditReportDto?> GetClusterConfigAuditReportDtoByUid(
        string uid,
        CancellationToken ctx = default);

    Task<IEnumerable<ClusterConfigAuditReportDenormalizedDto>> GetClusterConfigAuditReportDenormalizedDtos(
            CancellationToken ctx = default);

}
