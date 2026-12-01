using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ConfigAuditReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ConfigAuditReports;

public class ConfigAuditReportService(
    IResourceProvider<ConfigAuditReport, Uid> resourceProvider
) : QueryService, IConfigAuditReportService
{
    public async Task<IEnumerable<ConfigAuditReportDto>> GetConfigAuditReportDtos(
        TrivyReportFilter filter,
        CancellationToken ctx = default)
    {
        IReadOnlyList<ConfigAuditReport> reports = await TrivyQuerySupport.GetResources(resourceProvider, filter, ctx);

        return reports.Select(x => x.ToDto(filter));
    }

    public async Task<ConfigAuditReportDto?> GetConfigAuditReportDtoByUid(
        string uid,
        CancellationToken ctx = default)
    {
        ConfigAuditReport? report =
            await resourceProvider.GetResource(new Uid(uid), ctx);

        return report?.ToDto();
    }

    public async Task<IEnumerable<ConfigAuditReportDenormalizedDto>> GetConfigAuditReportDenormalizedDtos(
            string? namespaceName = null,
            CancellationToken ctx = default)
    {
        IReadOnlyList<ConfigAuditReport> result =
            await TrivyQuerySupport.GetResources(resourceProvider, namespaceName, ctx);

        return result.SelectMany(report => report.ToDenormalizedDtos());
    }

    public async Task<string[]> GetActiveNamespaces(CancellationToken ctx = default)
    {
        IReadOnlySet<string> result = await TrivyQuerySupport.GetActiveNamespaces(resourceProvider, ctx);

        return [.. result,];
    }
}
