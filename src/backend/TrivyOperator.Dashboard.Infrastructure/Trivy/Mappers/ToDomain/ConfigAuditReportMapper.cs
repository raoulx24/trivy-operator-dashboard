using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Mappers.Abstract;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ConfigAuditReports;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain;

public class ConfigAuditReportMapper : IResourceMapper<ConfigAuditReportCr, ConfigAuditReport>,
    IResourceKeyProvider<ConfigAuditReportCr, Uid>
{
    public Uid GetKey(ConfigAuditReportCr kubernetesResource) => kubernetesResource.ToUidKey();

    public ConfigAuditReport MapToDomain(ConfigAuditReportCr cr, ConfigAuditReport? existing) =>
        cr.ToSecurityAssessmentReport<ConfigAuditReportCr, ConfigAuditReport, Uid>(existing);
}
