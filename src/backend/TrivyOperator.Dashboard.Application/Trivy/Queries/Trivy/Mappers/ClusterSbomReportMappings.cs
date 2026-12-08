using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class ClusterSbomReportMappings
{
    public static ClusterSbomReportDto ToDto(
        this ClusterSbomReport report,
        SeverityCounters? severityCounters,
        IReadOnlyDictionary<Purl, SeverityCounters> severities
    )
    {
        ReportImageOccurrence occurrence = report.Occurrence;

        return new ClusterSbomReportDto(
            occurrence.Metadata.Uid.Value,
            report.LastSeenAt.Value,
            occurrence.ImageMeta.Repo.Value,
            occurrence.ImageMeta.Tag.Value,
            occurrence.ImageMeta.Registry.Value,
            severityCounters?.CriticalCount ?? 0,
            severityCounters?.HighCount ?? 0,
            severityCounters?.MediumCount ?? 0,
            severityCounters?.LowCount ?? 0,
            severityCounters?.UnknownCount ?? 0,
            report.RootNodeBomRef.ToDtoBomRef(),
            [
                .. report.Components.Select(x =>
                    {
                        SeverityCounters? counters =
                            x.Purl is { } purl && severities.TryGetValue(purl, out SeverityCounters value) ? value
                                : null;

                        return x.ToDto(counters, [], false);
                    }
                ),
            ]
        );
    }

    public static IEnumerable<ClusterSbomReportDenormalizedDto> ToDenormalizedDtos(this ClusterSbomReport report)
    {
        ReportImageOccurrence occurrence = report.Occurrence;

        return report.Components.Select(component => new ClusterSbomReportDenormalizedDto(
                report.LastSeenAt.Value,
                occurrence.ImageMeta.Repo.Value,
                occurrence.ImageMeta.Tag.Value,
                occurrence.ImageMeta.Registry.Value,
                report.RootNodeBomRef.ToDtoBomRef(),
                component.Id.ToDtoBomRef(),
                component.Name.Value,
                component.Purl?.Value ?? string.Empty,
                component.Version.Value,
                component.DependsOnIds.Length,
                component.Properties.Count
            )
        );
    }

    public static SbomReportImageMinimalDto ToMinimalDto(
        this ClusterSbomReport report,
        SeverityCounters? severityCounters
    ) => new(
        report.Occurrence.Metadata.Uid.Value,
        // cluster scoped: no namespace
        ["N/A",],
        severityCounters is not null,
        new Digest().Value,
        report.Occurrence.ImageMeta.Repo.Value,
        report.Occurrence.ImageMeta.Tag.Value,
        report.Occurrence.ImageMeta.Registry.Value,
        severityCounters?.CriticalCount ?? 0,
        severityCounters?.HighCount ?? 0,
        severityCounters?.MediumCount ?? 0,
        severityCounters?.LowCount ?? 0,
        severityCounters?.UnknownCount ?? 0
    );
}
