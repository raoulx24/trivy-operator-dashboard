using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Mappers.Abstract;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ExposedSecretReports;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain;

public class ExposedSecretReportMapper : IResourceMapper<ExposedSecretReportCr, ExposedSecretReport>,
    IResourceKeyProvider<ExposedSecretReportCr, Digest>
{
    public Digest GetKey(ExposedSecretReportCr kubernetesResource) => kubernetesResource.ToDigestKey();

    public ExposedSecretReport MapToDomain(ExposedSecretReportCr cr, ExposedSecretReport? existing) =>
        cr.ToVExposedSecretReport(existing);
}
