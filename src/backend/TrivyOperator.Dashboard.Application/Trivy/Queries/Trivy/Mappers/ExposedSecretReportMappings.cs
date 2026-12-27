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
    public static ExposedSecretReportImageDto ToDto(this ExposedSecretReport report) =>
        report.ToDto(TrivyReportFilter.None);

    // filter: only the occurrences in its namespaces and the details of its severities (see TrivyReportFilter)
    public static ExposedSecretReportImageDto ToDto(this ExposedSecretReport report, TrivyReportFilter filter)
    {
        IReadOnlyList<ReportImageOccurrence> occurrences = filter.HasNamespaceFilter
            ? [.. report.Occurrences.Where(x => filter.IncludesNamespace(x.Metadata.NamespaceName.Value)),]
            : report.Occurrences;

        TrivyReportImageInfoDto? lastImageInfoDto =
            occurrences.MaxBy(x => x.Metadata.CreationTimestamp)?.ToImageInfoDto();

        return new ExposedSecretReportImageDto(
            DeterministicId.Create(report.ImageDigest.Value).ToString(),
            [
                .. occurrences.Select(static occurrence => occurrence.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static namespaceName => namespaceName),
            ],
            report.ImageDigest.Value,
            [.. occurrences.Select(static occurrence => occurrence.ToImageInfoDto()),],
            lastImageInfoDto is null ? "N/A" : lastImageInfoDto.NameAndTag,
            lastImageInfoDto is null ? "N/A" : lastImageInfoDto.Registry,
            [.. occurrences.Select(static occurrence => occurrence.ToResourceInfoDto()),],
            filter.Count(0, report.SeverityCounters.CriticalCount),
            filter.Count(1, report.SeverityCounters.HighCount),
            filter.Count(2, report.SeverityCounters.MediumCount),
            filter.Count(3, report.SeverityCounters.LowCount),
            filter.Count(4, report.SeverityCounters.UnknownCount),
            report.LastSeenAt.Value,
            [
                .. report.Secrets.ToDetailDtos().Where(x => filter.IncludesSeverity(x.SeverityId)),
            ]
        );
    }

    // the uid is the one of the image dto (the digest), so a selected minimal dto and its fetched image dto match
    public static ExposedSecretReportImageMinimalDto ToMinimalDto(this ExposedSecretReport report)
    {
        ReportImageOccurrence? latestOccurrence =
            report.Occurrences.MaxBy(static x => x.Metadata.CreationTimestamp.Value);

        return new ExposedSecretReportImageMinimalDto(
            DeterministicId.Create(report.ImageDigest.Value).ToString(),
            [
                .. report.Occurrences.Select(static occurrence => occurrence.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static namespaceName => namespaceName),
            ],
            report.ImageDigest.Value,
            latestOccurrence?.ImageMeta.Repo.Value ?? "N/A",
            latestOccurrence?.ImageMeta.Tag.Value ?? "N/A",
            latestOccurrence?.ImageMeta.Registry.Value ?? "N/A",
            report.SeverityCounters.CriticalCount,
            report.SeverityCounters.HighCount,
            report.SeverityCounters.MediumCount,
            report.SeverityCounters.LowCount,
            report.SeverityCounters.UnknownCount
        );
    }

    public static IReadOnlyList<ExposedSecretReportDto> ToDtos(this ExposedSecretReport report) =>
        [.. report.Occurrences.Select(occurrence => occurrence.ToDto(report)),];

    public static IReadOnlyList<ExposedSecretReportDenormalizedDto> ToDenormalizedDtos(
        this ExposedSecretReport report,
        IReadOnlySet<int>? excludedSeverityIds = null
    ) =>
    [
        .. report.Occurrences.SelectMany(
                _ => report.Secrets,
                (occurrence, secret) => new
                {
                    occurrence,
                    secret,
                }
            )
            .Where(x => excludedSeverityIds is null || !excludedSeverityIds.Contains(x.secret.Rule.Severity.Rank))
            .Select(x => x.secret.ToDenormalizedDto(report, x.occurrence)),
    ];

    private static ExposedSecretReportDto ToDto(this ReportImageOccurrence occurrence, ExposedSecretReport report) =>
        new(
            occurrence.Metadata.Uid.Value,
            occurrence.Metadata.NamespaceName.Value,
            report.ImageDigest.Value,
            $"{occurrence.ImageMeta.Repo.Value}:{occurrence.ImageMeta.Tag.Value}",
            occurrence.ImageMeta.Registry.Value,
            occurrence.Metadata.GetResourceName().Value,
            occurrence.Metadata.GetResourceKind().Value,
            occurrence.Container.Value ?? string.Empty,
            report.SeverityCounters.CriticalCount,
            report.SeverityCounters.HighCount,
            report.SeverityCounters.MediumCount,
            report.SeverityCounters.LowCount,
            report.SeverityCounters.UnknownCount,
            report.LastSeenAt.Value,
            report.Secrets.ToDetailDtos()
        );

    // one rule can match several times in a file, and the matched text is masked, so it does not tell them apart: they
    // share the MatchKey (the comparison counts them), and the Id of the next ones also has their number
    private static IReadOnlyList<ExposedSecretReportDetailDto> ToDetailDtos(this IReadOnlyList<Secret> secrets)
    {
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        List<ExposedSecretReportDetailDto> details = new(secrets.Count);

        foreach (Secret secret in secrets)
        {
            ExposedSecretReportDetailDto detail = secret.ToDto();
            int previous = counts.GetValueOrDefault(detail.MatchKey);

            counts[detail.MatchKey] = previous + 1;
            details.Add(
                previous == 0 ? detail : detail with
                {
                    Id = DeterministicId.Create(detail.MatchKey, previous).ToString(),
                }
            );
        }

        return details;
    }

    private static ExposedSecretReportDetailDto ToDto(this Secret secret)
    {
        Uid key = new(
            DeterministicId.Create(
                secret.Rule.Severity.Rank,
                secret.Rule.Category.Value,
                secret.Rule.RuleId.Value,
                secret.Target.Value
            )
        );

        return new ExposedSecretReportDetailDto(
            key.Value,
            key.Value,
            secret.Rule.Category.Value,
            secret.Match.Value,
            secret.Rule.RuleId.Value,
            secret.Rule.Severity.Rank,
            secret.Target.Value,
            secret.Rule.Title.Value
        );
    }

    private static ExposedSecretReportDenormalizedDto
        ToDenormalizedDto(this Secret secret, ExposedSecretReport report, ReportImageOccurrence occurrence) => new(
        occurrence.Metadata.Uid.Value,
        occurrence.Metadata.GetResourceName().Value,
        occurrence.Metadata.NamespaceName.Value,
        occurrence.Metadata.GetResourceKind().Value,
        occurrence.Container.Value ?? string.Empty,
        occurrence.ImageMeta.Repo.Value,
        occurrence.ImageMeta.Tag.Value,
        report.ImageDigest.Value,
        occurrence.ImageMeta.Registry.Value,
        report.LastSeenAt.Value,
        report.SeverityCounters.CriticalCount,
        report.SeverityCounters.HighCount,
        report.SeverityCounters.MediumCount,
        report.SeverityCounters.LowCount,
        report.SeverityCounters.UnknownCount,
        secret.Rule.Category.Value,
        secret.Match.Value,
        secret.Rule.RuleId.Value,
        secret.Rule.Severity.Rank,
        secret.Target.Value,
        secret.Rule.Title.Value
    );
}
