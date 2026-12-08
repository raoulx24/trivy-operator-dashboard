using TrivyOperator.Dashboard.Application.Shared.Queries.Identity;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class SbomReportMappings
{
    public static SbomReportDto ToDto(
        this SbomReport report,
        ReportImageOccurrence occurrence,
        IReadOnlyDictionary<Purl, SeverityCounters> severities
    ) => new(
        occurrence.Metadata.Uid.Value,
        occurrence.Metadata.NamespaceName.Value,
        report.ImageDigest.Value,
        occurrence.ImageMeta.Repo.Value,
        occurrence.ImageMeta.Tag.Value,
        occurrence.ImageMeta.Registry.Value,
        report.LastSeenAt.Value,
        report.RootNodeBomRef.ToDtoBomRef(),
        [
            .. report.Components.Select(x =>
                {
                    SeverityCounters? counters =
                        x.Purl is { } purl && severities.TryGetValue(purl, out SeverityCounters value) ? value : null;
                    return x.ToDto(counters, report.Layers, x.Id == report.RootNodeBomRef);
                }
            ),
        ]
    );

    public static SbomReportImageDto ToImageDto(
        this SbomReport report,
        SeverityCounters? severityCounters,
        IReadOnlyDictionary<Purl, SeverityCounters> severities
    )
    {
        TrivyReportImageInfoDto? lastImageInfoDto =
            report.Occurrences.MaxBy(x => x.Metadata.CreationTimestamp)?.ToImageInfoDto();

        return new SbomReportImageDto(
            DeterministicId.Create(report.ImageDigest.Value).ToString(),
            [
                .. report.Occurrences.Select(static x => x.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static x => x),
            ],
            report.ImageDigest.Value,
            [
                .. report.Occurrences.Select(static x => x.ToImageInfoDto()).Distinct(),
            ],
            lastImageInfoDto is null ? "N/A" : lastImageInfoDto.NameAndTag,
            lastImageInfoDto is null ? "N/A" : lastImageInfoDto.Registry,
            [
                .. report.Occurrences.Select(static x => x.ToResourceInfoDto()),
            ],
            report.Summary.ComponentsCount,
            report.Summary.DependenciesCount,
            report.SbomMetadata.BomFormat,
            report.SbomMetadata.SpecVersion,
            report.SbomMetadata.SerialNumber.Value,
            report.SbomMetadata.Version,
            UpdateTimestamp: report.LastSeenAt.Value,
            RootNodeBomRef: report.RootNodeBomRef.ToDtoBomRef(),
            CriticalCount: severityCounters?.CriticalCount ?? 0,
            HighCount: severityCounters?.HighCount ?? 0,
            MediumCount: severityCounters?.MediumCount ?? 0,
            LowCount: severityCounters?.LowCount ?? 0,
            UnknownCount: severityCounters?.UnknownCount ?? 0,
            Details:
            [
                .. report.Components.Select(x =>
                    {
                        SeverityCounters? counters =
                            x.Purl is { } purl && severities.TryGetValue(purl, out SeverityCounters value) ? value
                                : null;
                        return x.ToDto(counters, report.Layers, x.Id == report.RootNodeBomRef);
                    }
                ),
            ]
        );
    }

    public static SbomReportImageMinimalDto ToMinimalDto(this SbomReport report, SeverityCounters? severityCounters)
    {
        ReportImageOccurrence? latestOccurrence = report.Occurrences.MaxBy(x => x.Metadata.CreationTimestamp.Value);

        // the uid is the one of the image dto (the digest), so a selected minimal dto and its fetched image dto match
        return new SbomReportImageMinimalDto(
            DeterministicId.Create(report.ImageDigest.Value).ToString(),
            [
                .. report.Occurrences.Select(static x => x.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static x => x),
            ],
            severityCounters is not null,
            report.ImageDigest.Value,
            latestOccurrence?.ImageMeta.Repo.Value ?? "N/A",
            latestOccurrence?.ImageMeta.Tag.Value ?? "N/A",
            latestOccurrence?.ImageMeta.Registry.Value ?? "N/A",
            severityCounters?.CriticalCount ?? 0,
            severityCounters?.HighCount ?? 0,
            severityCounters?.MediumCount ?? 0,
            severityCounters?.LowCount ?? 0,
            severityCounters?.UnknownCount ?? 0
        );
    }
}
