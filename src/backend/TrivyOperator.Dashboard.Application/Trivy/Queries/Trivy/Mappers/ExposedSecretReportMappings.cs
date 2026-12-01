using TrivyOperator.Dashboard.Application.Shared.Queries.Identity;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ExposedSecretReportMappings
{
    public static ExposedSecretReportImageDto ToDto(
        this ExposedSecretReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the occurrences in its namespaces and the details of its severities (see TrivyReportFilter)
    public static ExposedSecretReportImageDto ToDto(
        this ExposedSecretReport report,
        TrivyReportFilter filter)
    {
        IReadOnlyList<ReportImageOccurrence> occurrences = filter.HasNamespaceFilter
            ? [.. report.Occurrences.Where(x => filter.IncludesNamespace(x.Metadata.NamespaceName.Value)),]
            : report.Occurrences;

        TrivyReportImageInfoDto? lastImageInfoDto =
            occurrences.MaxBy(x => x.Metadata.CreationTimestamp)?.ToImageInfoDto();

        return new ExposedSecretReportImageDto(
            Uid: DeterministicId.Create(report.ImageDigest.Value).ToString(),

            NamespaceNames:
            [
                .. occurrences
                    .Select(static occurrence => occurrence.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static namespaceName => namespaceName),
            ],

            Digest: report.ImageDigest.Value,
            ImageInfos: [.. occurrences.Select(static occurrence => occurrence.ToImageInfoDto()),],
            LastImageNameAndTag: lastImageInfoDto is null ? "N/A" : lastImageInfoDto.NameAndTag,
            LastImageRegistry: lastImageInfoDto is null ? "N/A" : lastImageInfoDto.Registry,

            Resources: [.. occurrences.Select(static occurrence => occurrence.ToResourceInfoDto()),],

            CriticalCount: filter.Count(0, report.SeverityCounters.CriticalCount),
            HighCount: filter.Count(1, report.SeverityCounters.HighCount),
            MediumCount: filter.Count(2, report.SeverityCounters.MediumCount),
            LowCount: filter.Count(3, report.SeverityCounters.LowCount),
            UnknownCount: filter.Count(4, report.SeverityCounters.UnknownCount),

            UpdateTimestamp: report.LastSeenAt.Value,

            Details:
            [
                .. report.Secrets
                    .Select(static secret => secret.ToDto())
                    .Where(x => filter.IncludesSeverity(x.SeverityId)),
            ]
        );
    }

    // the uid is the one of the image dto (the digest), so a selected minimal dto and its fetched image dto match
    public static ExposedSecretReportImageMinimalDto ToMinimalDto(this ExposedSecretReport report)
    {
        ReportImageOccurrence? latestOccurrence =
            report.Occurrences.MaxBy(static x => x.Metadata.CreationTimestamp.Value);

        return new ExposedSecretReportImageMinimalDto(
            Uid: DeterministicId.Create(report.ImageDigest.Value).ToString(),
            NamespaceNames:
            [
                .. report.Occurrences.Select(static occurrence => occurrence.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static namespaceName => namespaceName),
            ],
            Digest: report.ImageDigest.Value,
            ImageName: latestOccurrence?.ImageMeta.Repo.Value ?? "N/A",
            ImageTag: latestOccurrence?.ImageMeta.Tag.Value ?? "N/A",
            ImageRegistry: latestOccurrence?.ImageMeta.Registry.Value ?? "N/A",
            CriticalCount: report.SeverityCounters.CriticalCount,
            HighCount: report.SeverityCounters.HighCount,
            MediumCount: report.SeverityCounters.MediumCount,
            LowCount: report.SeverityCounters.LowCount,
            UnknownCount: report.SeverityCounters.UnknownCount
        );
    }

    public static IReadOnlyList<ExposedSecretReportDto> ToDtos(
        this ExposedSecretReport report)
    {
        return [.. report.Occurrences.Select(occurrence => occurrence.ToDto(report)),];
    }

    public static IReadOnlyList<ExposedSecretReportDenormalizedDto> ToDenormalizedDtos(
        this ExposedSecretReport report,
        IReadOnlySet<int>? excludedSeverityIds = null)
    {
        return
        [
            .. report.Occurrences.SelectMany(
                    _ => report.Secrets,
                    (occurrence, secret) => new
                    {
                        occurrence,
                        secret,
                    }
                )
                .Where(x =>
                    excludedSeverityIds is null ||
                    !excludedSeverityIds.Contains(x.secret.Rule.Severity.Rank)
                )
                .Select(x => x.secret.ToDenormalizedDto(report, x.occurrence)),
        ];
    }

    private static ExposedSecretReportDto ToDto(
        this ReportImageOccurrence occurrence,
        ExposedSecretReport report)
    {
        return new ExposedSecretReportDto(
            Uid: occurrence.Metadata.Uid.Value,

            NamespaceName: occurrence.Metadata.NamespaceName.Value,

            Digest: report.ImageDigest.Value,

            ImageNameAndTag: $"{occurrence.ImageMeta.Repo.Value}:{occurrence.ImageMeta.Tag.Value}",

            ImageRegistry: occurrence.ImageMeta.Registry.Value,

            ResourceName: occurrence.Metadata.GetResourceName().Value,
            ResourceKind: occurrence.Metadata.GetResourceKind().Value,
            ResourceContainerName: occurrence.Container.Value ?? string.Empty,

            CriticalCount: report.SeverityCounters.CriticalCount,
            HighCount: report.SeverityCounters.HighCount,
            MediumCount: report.SeverityCounters.MediumCount,
            LowCount: report.SeverityCounters.LowCount,
            UnknownCount: report.SeverityCounters.UnknownCount,

            UpdateTimestamp: report.LastSeenAt.Value,

            Details: [.. report.Secrets.Select(static secret => secret.ToDto()),]
        );
    }

    private static ExposedSecretReportDetailDto ToDto(
        this Secret secret)
    {
        Uid key = new(DeterministicId.Create(
            secret.Rule.Severity.Rank,
            secret.Rule.Category.Value,
            secret.Rule.RuleId.Value,
            secret.Target.Value));

        return new ExposedSecretReportDetailDto(
            Id: key.Value,
            MatchKey: key.Value,

            Category: secret.Rule.Category.Value,
            Match: secret.Match.Value,
            RuleId: secret.Rule.RuleId.Value,
            SeverityId: secret.Rule.Severity.Rank,
            Target: secret.Target.Value,
            Title: secret.Rule.Title.Value
        );
    }

    private static ExposedSecretReportDenormalizedDto ToDenormalizedDto(
        this Secret secret,
        ExposedSecretReport report,
        ReportImageOccurrence occurrence)
    {
        return new ExposedSecretReportDenormalizedDto(
            Uid: occurrence.Metadata.Uid.Value,

            ResourceName: occurrence.Metadata.GetResourceName().Value,
            ResourceNamespace: occurrence.Metadata.NamespaceName.Value,
            ResourceKind: occurrence.Metadata.GetResourceKind().Value,
            ResourceContainerName: occurrence.Container.Value ?? string.Empty,

            ImageName: occurrence.ImageMeta.Repo.Value,
            ImageTag: occurrence.ImageMeta.Tag.Value,
            ImageDigest: report.ImageDigest.Value,
            ImageRegistry: occurrence.ImageMeta.Registry.Value,

            UpdateTimestamp: report.LastSeenAt.Value,

            CriticalCount: report.SeverityCounters.CriticalCount,
            HighCount: report.SeverityCounters.HighCount,
            MediumCount: report.SeverityCounters.MediumCount,
            LowCount: report.SeverityCounters.LowCount,
            UnknownCount: report.SeverityCounters.UnknownCount,

            Category: secret.Rule.Category.Value,
            Match: secret.Match.Value,
            RuleId: secret.Rule.RuleId.Value,
            SeverityId: secret.Rule.Severity.Rank,
            Target: secret.Target.Value,
            Title: secret.Rule.Title.Value
        );
    }
}
