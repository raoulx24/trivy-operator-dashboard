using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services;

// an inner join: the subjects of the current context's namespaced vulnerability reports (the provider resolves the
// context) with their results; a subject with no result yet is Pending; the subjects the hosted service keeps only
// for their grace period are not in the reports, so they are not returned
public class ImageUpdatesService(
    IResourceProvider<VulnerabilityReportSlim, Digest> vulnerabilityReports,
    ICache<ImageUpdateSubject, ImageUpdateInfo> results,
    IImageUpdatesRefreshTrigger trigger) : QueryService, IImageUpdatesService
{
    public async Task<IReadOnlyList<ImageUpdateInfoDto>> GetAll(CancellationToken ctx = default) =>
        ToDtos(await vulnerabilityReports.GetResources(ctx));

    public async Task<IReadOnlyList<ImageUpdateInfoDto>> GetByDigest(string digest, CancellationToken ctx = default)
    {
        VulnerabilityReportSlim? report = await vulnerabilityReports.GetResource(new Digest(digest), ctx);

        return report is null ? [] : ToDtos([report,]);
    }

    public void RequestRebuild() => trigger.RequestRebuild();

    private IReadOnlyList<ImageUpdateInfoDto> ToDtos(IEnumerable<VulnerabilityReportSlim> reports)
    {
        Dictionary<ImageUpdateSubject, (HashSet<NamespaceName> Namespaces, HashSet<Uid> Workloads)> subjects = [];

        foreach (VulnerabilityReportSlim report in reports)
        {
            foreach (ReportImageOccurrence occurrence in report.Occurrences)
            {
                if (!ImageUpdateSubject.TryFrom(occurrence.ImageMeta, report.ImageDigest, out ImageUpdateSubject subject))
                {
                    continue;
                }

                if (!subjects.TryGetValue(subject, out (HashSet<NamespaceName> Namespaces, HashSet<Uid> Workloads) reach))
                {
                    reach = ([], []);
                    subjects[subject] = reach;
                }

                reach.Namespaces.Add(occurrence.Metadata.NamespaceName);
                reach.Workloads.Add(occurrence.Metadata.Uid);
            }
        }

        return
        [
            .. subjects
                .OrderBy(static x => x.Key.Repository.Registry.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Repository.Repo.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Tag?.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Digest.Value, StringComparer.Ordinal)
                .Select(x => GetInfo(x.Key)
                    .ToImageUpdateInfoDto(
                        [.. x.Value.Namespaces.Select(static n => n.Value).Order(StringComparer.Ordinal),],
                        x.Value.Workloads.Count)),
        ];
    }

    private ImageUpdateInfo GetInfo(ImageUpdateSubject subject) =>
        results.TryGetValue(subject, out ImageUpdateInfo? info) ? info : ImageUpdateInfo.Pending(subject);
}
