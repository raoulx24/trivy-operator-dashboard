using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Mappers.Abstract;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.SbomReports;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain;

public class ClusterSbomReportMapper : IResourceMapper<ClusterSbomReportCr, ClusterSbomReport>,
    IResourceKeyProvider<ClusterSbomReportCr, Uid>
{
    public Uid GetKey(ClusterSbomReportCr kubernetesResource) => kubernetesResource.ToUidKey();

    public ClusterSbomReport MapToDomain(ClusterSbomReportCr cr, ClusterSbomReport? existing) =>
        cr.ToClusterSbom(existing);
}
