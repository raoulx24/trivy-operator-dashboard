namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;

public sealed record ExposedSecretReportDto(
    string Uid,
    string NamespaceName,

    string Digest,
    string ImageNameAndTag,
    string ImageRegistry,

    string ResourceName,
    string ResourceKind,
    string ResourceContainerName,

    int CriticalCount,
    int HighCount,
    int MediumCount,
    int LowCount,
    int UnknownCount,

    DateTime UpdateTimestamp,

    IReadOnlyList<ExposedSecretReportDetailDto> Details
);

// one image (by digest), for the selectors: what to fetch with grouped-by-image/{digest}; the namespaces of all its
// occurrences, the image name from its latest occurrence
public sealed record ExposedSecretReportImageMinimalDto(
    string Uid,
    IReadOnlyList<string> NamespaceNames,
    string Digest,
    string ImageName,
    string ImageTag,
    string ImageRegistry,
    int CriticalCount,
    int HighCount,
    int MediumCount,
    int LowCount,
    int UnknownCount
);

public sealed record ExposedSecretReportImageDto(
    string Uid,
    IReadOnlyList<string> NamespaceNames,

    string Digest,
    IReadOnlyList<TrivyReportImageInfoDto> ImageInfos,
    string LastImageNameAndTag,
    string LastImageRegistry,

    IReadOnlyList<TrivyReportResourceInfoDto> Resources,

    int CriticalCount,
    int HighCount,
    int MediumCount,
    int LowCount,
    int UnknownCount,

    DateTime UpdateTimestamp,

    IReadOnlyList<ExposedSecretReportDetailDto> Details
);

public sealed record ExposedSecretReportDetailDto(
    string Id,
    string MatchKey,
    string Category,
    string Match,
    string RuleId,
    int SeverityId,
    string Target,
    string Title
);

public sealed record ExposedSecretReportDenormalizedDto(
    string Uid,
    string ResourceName,
    string ResourceNamespace,
    string ResourceKind,
    string ResourceContainerName,

    string ImageName,
    string ImageTag,
    string ImageDigest,
    string ImageRegistry,

    DateTime UpdateTimestamp,

    int CriticalCount,
    int HighCount,
    int MediumCount,
    int LowCount,
    int UnknownCount,

    string Category,
    string Match,
    string RuleId,
    int SeverityId,
    string Target,
    string Title
);
