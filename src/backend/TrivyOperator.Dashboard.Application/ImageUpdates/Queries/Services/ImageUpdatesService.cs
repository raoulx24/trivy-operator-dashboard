using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Queries.Models;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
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
// the rebuilds of the tags come from the tag timelines (digest lifetimes), with every digest of the reports running
public class ImageUpdatesService(
    IResourceProvider<VulnerabilityReportSlim, Digest> vulnerabilityReports,
    ICache<ImageUpdateSubject, ImageUpdateInfo> results,
    IImageUpdatesRefreshTrigger trigger,
    ITagTimelineReader tagTimelineReader
) : QueryService, IImageUpdatesService
{
    public async Task<IReadOnlyList<ImageUpdateInfoDto>> GetAll(CancellationToken ctx = default)
    {
        IReadOnlyList<VulnerabilityReportSlim> reports = [.. await vulnerabilityReports.GetResources(ctx),];

        return ToDtos(reports, await ReadTimelines(reports, ctx));
    }

    public async Task<IReadOnlyList<ImageUpdateInfoDto>> GetByDigest(string digest, CancellationToken ctx = default)
    {
        // all the reports: whether a build of the tag awaits a rescan depends on the other digests that run
        IReadOnlyList<VulnerabilityReportSlim> reports = [.. await vulnerabilityReports.GetResources(ctx),];
        VulnerabilityReportSlim? report = reports.FirstOrDefault(x => x.ImageDigest.Value == digest);

        return report is null ? [] : ToDtos([report,], await ReadTimelines(reports, ctx));
    }

    public async Task<ImageTagBuildsDto> GetTagBuilds(
        string registry,
        string repository,
        string tag,
        CancellationToken ctx = default
    )
    {
        if (!tagTimelineReader.IsEnabled)
        {
            return new ImageTagBuildsDto(false, DateOnly.FromDateTime(DateTime.UtcNow), false, false, false, false, []);
        }

        IReadOnlyList<VulnerabilityReportSlim> reports = [.. await vulnerabilityReports.GetResources(ctx),];
        TagTimelines timelines = await ReadTimelines(reports, ctx);
        TagTimeline? timeline = timelines.ByTag.Values.FirstOrDefault(x =>
            x.Tag.Repository.Registry.Value == registry &&
            x.Tag.Repository.Repo.Value == repository &&
            x.Tag.Tag.Value == tag
        );

        return timeline is null ? new ImageTagBuildsDto(true, timelines.From, false, false, false, false, [])
            : new ImageTagBuildsDto(
                true,
                timelines.From,
                timeline.IsFloating,
                timeline.UpstreamAhead,
                timeline.MixedRunning,
                timeline.AwaitingRescan,
                [.. timeline.Builds.Select(static x => x.ToTagBuildDto()),]
            );
    }

    public void RequestRebuild() => trigger.RequestRebuild();

    private Task<TagTimelines> ReadTimelines(IReadOnlyList<VulnerabilityReportSlim> reports, CancellationToken ctx) =>
        tagTimelineReader.Read(reports.Select(static x => x.ImageDigest).ToHashSet(), ctx);

    private IReadOnlyList<ImageUpdateInfoDto> ToDtos(
        IEnumerable<VulnerabilityReportSlim> reports,
        TagTimelines timelines
    )
    {
        Dictionary<ImageUpdateSubject, (HashSet<NamespaceName> Namespaces, HashSet<Uid> Workloads)> subjects = [];

        foreach (VulnerabilityReportSlim report in reports)
        {
            foreach (ReportImageOccurrence occurrence in report.Occurrences)
            {
                if (!ImageUpdateSubject.TryFrom(
                        occurrence.ImageMeta,
                        report.ImageDigest,
                        out ImageUpdateSubject subject
                    ))
                {
                    continue;
                }

                if (!subjects.TryGetValue(
                        subject,
                        out (HashSet<NamespaceName> Namespaces, HashSet<Uid> Workloads) reach
                    ))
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
            .. subjects.OrderBy(static x => x.Key.Repository.Registry.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Repository.Repo.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Tag?.Value, StringComparer.Ordinal)
                .ThenBy(static x => x.Key.Digest.Value, StringComparer.Ordinal)
                .Select(x => GetInfo(x.Key)
                    .ToImageUpdateInfoDto(
                        [.. x.Value.Namespaces.Select(static n => n.Value).Order(StringComparer.Ordinal),],
                        x.Value.Workloads.Count,
                        timelines
                    )
                ),
        ];
    }

    private ImageUpdateInfo GetInfo(ImageUpdateSubject subject) =>
        results.TryGetValue(subject, out ImageUpdateInfo? info) ? info : ImageUpdateInfo.Pending(subject);
}
