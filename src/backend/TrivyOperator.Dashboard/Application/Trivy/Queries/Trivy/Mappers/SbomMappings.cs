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
        IReadOnlyDictionary<Purl, SeverityCounters> severities)
    {
        return new SbomReportDto(
            Uid: occurrence.Metadata.Uid.Value,
            NamespaceName: occurrence.Metadata.NamespaceName.Value,
            Digest: report.ImageDigest.Value,
            ImageName: occurrence.ImageMeta.Repo.Value,
            ImageTag: occurrence.ImageMeta.Tag.Value,
            ImageRegistry: occurrence.ImageMeta.Registry.Value,
            UpdateTimestamp: report.LastSeenAt.Value,
            RootNodeBomRef: report.RootNodeBomRef.ToDtoBomRef(),
            Details:
            [
                .. report.Components.Select(x =>
                {
                    SeverityCounters? counters =
                        x.Purl is { } purl && severities.TryGetValue(purl, out SeverityCounters value)
                            ? value
                            : null;
                    return x.ToDto(counters, report.Layers, x.Id == report.RootNodeBomRef);
                }),
            ]
        );
    }

    public static SbomReportImageDto ToImageDto(
        this SbomReport report,
        SeverityCounters? severityCounters,
        IReadOnlyDictionary<Purl, SeverityCounters> severities)
    {
        TrivyReportImageInfoDto? lastImageInfoDto =
            report.Occurrences.MaxBy(x => x.Metadata.CreationTimestamp)?.ToImageInfoDto();
        
        return new SbomReportImageDto(
            Uid: DeterministicId.Create(report.ImageDigest.Value).ToString(),
            NamespaceNames:
            [
                .. report.Occurrences.Select(static x => x.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static x => x),
            ],
            
            Digest: report.ImageDigest.Value,
            
            ImageInfos:
            [
                .. report.Occurrences.Select(static x => x.ToImageInfoDto()).Distinct(),
            ],
            LastImageNameAndTag: lastImageInfoDto is null ? "N/A" : lastImageInfoDto.NameAndTag,
            LastImageRegistry: lastImageInfoDto is null ? "N/A" : lastImageInfoDto.Registry,
            
            Resources:
            [
                .. report.Occurrences.Select(static x => x.ToResourceInfoDto()),
            ],
            
            ComponentsCount: report.Summary.ComponentsCount,
            DependenciesCount: report.Summary.DependenciesCount,
            BomFormat: report.SbomMetadata.BomFormat,
            SpecVersion: report.SbomMetadata.SpecVersion,
            SerialNumber: report.SbomMetadata.SerialNumber.Value,
            Version: report.SbomMetadata.Version,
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
                        x.Purl is { } purl && severities.TryGetValue(purl, out SeverityCounters value)
                            ? value
                            : null;
                    return x.ToDto(counters, report.Layers, x.Id == report.RootNodeBomRef);
                }),
            ]
        );
    }

    public static SbomReportImageMinimalDto ToMinimalDto(
        this SbomReport report,
        SeverityCounters? severityCounters)
    {
        ReportImageOccurrence? latestOccurrence =
            report.Occurrences.MaxBy(x => x.Metadata.CreationTimestamp.Value);
        
        // the uid is the one of the image dto (the digest), so a selected minimal dto and its fetched image dto match
        return new SbomReportImageMinimalDto(
            Uid: DeterministicId.Create(report.ImageDigest.Value).ToString(),
            NamespaceNames:
            [
                .. report.Occurrences.Select(static x => x.Metadata.NamespaceName.Value)
                    .Distinct()
                    .OrderBy(static x => x),
            ],
            HasVulnerabilityReport: severityCounters is not null,
            Digest: report.ImageDigest.Value,
            ImageName: latestOccurrence?.ImageMeta.Repo.Value ?? "N/A",
            ImageTag: latestOccurrence?.ImageMeta.Tag.Value ?? "N/A",
            ImageRegistry: latestOccurrence?.ImageMeta.Registry.Value ?? "N/A",
            CriticalCount: severityCounters?.CriticalCount ?? 0,
            HighCount: severityCounters?.HighCount ?? 0,
            MediumCount: severityCounters?.MediumCount ?? 0,
            LowCount: severityCounters?.LowCount ?? 0,
            UnknownCount: severityCounters?.UnknownCount ?? 0
        );
    }
}
