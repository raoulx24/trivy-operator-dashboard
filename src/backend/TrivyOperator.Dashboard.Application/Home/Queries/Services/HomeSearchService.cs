using System.Text.RegularExpressions;
using TrivyOperator.Dashboard.Application.Home.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using static TrivyOperator.Dashboard.Application.Home.Services.HomeNames;

namespace TrivyOperator.Dashboard.Application.Home.Queries.Services;

public partial class HomeSearchService(
    HomeReportSources sources,
    ActiveVulnerabilityTableCache tableCache,
    ActiveVulnerabilityTableBuilder tableBuilder,
    HomeAssessmentReportsLoader assessmentReportsLoader
) : QueryService, IHomeSearchService
{
    private const string NoVulnerabilityReports = "Vulnerability reports are not enabled";
    private const string NoSbom = "SBOM reports are not enabled";

    private const string NoSecurityAssessments =
        "No security assessment reports (config audit, RBAC, infra) are enabled";

    // "CVE-" alone would match almost everything
    private const int MinVulnerabilityQueryLength = 4;
    private const int MinQueryLength = 3;
    private const int MinLicenseQueryLength = 2;

    // ------------------------------------------------------------------------
    // helpers
    // ------------------------------------------------------------------------

    private static readonly ActiveVulnerabilityTable EmptyTable = new()
    {
        Rows = [],
        Images = new Dictionary<string, ActiveImage>(),
    };


    // ------------------------------------------------------------------------
    // vulnerability
    // ------------------------------------------------------------------------

    public async Task<HomeWhereIsVulnerabilityDto> FindVulnerability(
        string query,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string q = query.Trim();

        if (!sources.HasVulnerabilityReports)
        {
            return new HomeWhereIsVulnerabilityDto(false, NoVulnerabilityReports, q, null, 0, []);
        }

        if (q.Length < MinVulnerabilityQueryLength)
        {
            return new HomeWhereIsVulnerabilityDto(true, null, q, TooShort(MinVulnerabilityQueryLength), 0, []);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);

        List<HomeWhereIsVulnerabilityItemDto> items =
        [
            .. VulnerabilityGroups(table, scope, id => id.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .Select(group =>
                    {
                        ActiveVulnerability first = group.First();
                        HomeReach reach = scope.GetReach(group.SelectMany(x => x.ImageKeys));

                        return new HomeWhereIsVulnerabilityItemDto(
                            group.Key.Value,
                            first.Title,
                            group.Min(x => x.Severity.Rank),
                            first.IsKnownExploited,
                            [
                                .. group.GroupBy(x => x.Severity.Rank)
                                    .OrderBy(x => x.Key)
                                    .Select(x => new HomeWhereIsVulnerabilitySeverityDto(x.Key, x.Count())),
                            ],
                            group.Count(),
                            group.Count(x => x.HasFix),
                            reach.ImageKeys.Count,
                            reach.Namespaces.Count,
                            reach.Workloads.Count
                        );
                    }
                )
                .OrderByDescending(x => string.Equals(x.VulnerabilityId, q, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(x => x.Images)
                .ThenBy(x => x.SeverityId)
                .ThenBy(x => x.VulnerabilityId, StringComparer.Ordinal),
        ];

        // the reports do not carry the aliases, so a CVE reported under another id is not found by its CVE
        string? note = items.Count == 0
            ? "Not found. Trivy may report it under another id (e.g. a GHSA or a distro advisory); aliases are not known here."
            : null;

        return new HomeWhereIsVulnerabilityDto(true, null, q, note, items.Count, [.. items.Take(filter.Limit),]);
    }

    // everything about one id (exact, case-insensitive), with all its images and namespaces
    public async Task<HomeWhereIsVulnerabilityDetailDto> FindVulnerabilityDetailed(
        string vulnerabilityId,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string id = vulnerabilityId.Trim();

        if (!sources.HasVulnerabilityReports)
        {
            return new HomeWhereIsVulnerabilityDetailDto(false, NoVulnerabilityReports, id, null, null);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);

        IGrouping<VulnerabilityId, ActiveVulnerability>? group = VulnerabilityGroups(
                table,
                scope,
                x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)
            )
            .FirstOrDefault();

        if (group is null)
        {
            return new HomeWhereIsVulnerabilityDetailDto(
                true,
                null,
                id,
                "Not found. Trivy may report it under another id (e.g. a GHSA or a distro advisory); aliases are not known here.",
                null
            );
        }

        ActiveVulnerability first = group.First();
        HomeReach reach = scope.GetReach(group.SelectMany(x => x.ImageKeys));

        HomeImageRelations relations = HomeImageRelations.Build(reach, scope, table);

        HomeWhereIsVulnerabilityDetailItemDto item = new(
            group.Key.Value,
            first.Title,
            group.Min(x => x.Severity.Rank),
            first.IsKnownExploited,
            first.KevDateAdded,
            first.EpssPercentile,
            [
                .. group.Select(row => new HomeWhereIsVulnerabilityPackageDto(
                            row.Key.PackageKey.Value,
                            row.PackageName.Value,
                            HomeImageRelations.InstalledVersionsInScope(row, scope, table),
                            row.HasFix ? row.FixedVersion!.Value.Value : null,
                            row.Severity.Rank,
                            scope.GetReach(row).ImageKeys.Count,
                            [
                                .. scope.GetReach(row)
                                    .ImageKeys.Select(key => relations.ImageIndexes[ToImageName(key, table)])
                                    .Distinct()
                                    .Order(),
                            ]
                        )
                    )
                    .OrderBy(x => x.SeverityId)
                    .ThenByDescending(x => x.Images),
            ],
            reach.ImageKeys.Count,
            reach.Namespaces.Count,
            reach.Workloads.Count,
            relations.NamespaceNames,
            relations.ImageNames,
            relations.ImageNamespaceIndexes,
            relations.ImageDigests
        );

        return new HomeWhereIsVulnerabilityDetailDto(true, null, id, null, item);
    }

    // ------------------------------------------------------------------------
    // package
    // ------------------------------------------------------------------------

    // one item per package version: the packages of the sbom (or, without it, the vulnerable ones) that match
    public async Task<HomeWhereIsPackageDto> FindPackage(
        string query,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string q = query.Trim();
        string source = sources.HasSbom ? "Sbom" : "VulnerabilityReports";

        // the images and namespaces come from the vulnerability reports, also when the packages come from the sbom
        if (!sources.HasVulnerabilityReports)
        {
            return new HomeWhereIsPackageDto(false, NoVulnerabilityReports, q, null, source, 0, []);
        }

        if (q.Length < MinQueryLength)
        {
            return new HomeWhereIsPackageDto(true, null, q, TooShort(MinQueryLength), source, 0, []);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);
        PackageMatcher matcher = PackageMatcher.Parse(q);

        (Dictionary<(string Key, string Version), PackageVersionMatch> matches, string? note) =
            await CollectPackageVersions(table, scope, matcher.Matches, ctx);

        // the active vulnerabilities of a version of a package: the rows of the package found in that version
        ILookup<string, ActiveVulnerability> rowsByPackageKey = table.Rows.ToLookup(
            x => x.Key.PackageKey.Value,
            StringComparer.Ordinal
        );

        List<HomeWhereIsPackageItemDto> items =
        [
            .. matches.Values.Select(match =>
                    {
                        HomeReach reach = scope.GetReach(match.ImageKeys);
                        ActiveVulnerability[] vulnerable = VulnerabilitiesOf(match, rowsByPackageKey[match.PackageKey]);

                        return new HomeWhereIsPackageItemDto(
                            match.PackageKey,
                            match.Version,
                            ToPurl(match.PackageKey, match.Version),
                            match.Name,
                            match.Type,
                            reach.ImageKeys.Count,
                            reach.Namespaces.Count,
                            reach.Workloads.Count,
                            vulnerable.Length,
                            vulnerable.Length == 0 ? null : vulnerable.Min(x => x.Severity.Rank)
                        );
                    }
                )
                .OrderByDescending(x => string.Equals(x.Name, q, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(x => x.Images)
                .ThenBy(x => x.PackageKey, StringComparer.Ordinal)
                .ThenBy(x => x.Version, StringComparer.Ordinal),
        ];

        return new HomeWhereIsPackageDto(true, null, q, note, source, items.Count, [.. items.Take(filter.Limit),]);
    }

    // one version of a package (exact match on the package key and the version) with all its images and namespaces, its
    // licenses and its vulnerabilities
    public async Task<HomeWhereIsPackageDetailDto> FindPackageDetailed(
        string packageKey,
        string version,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string key = packageKey.Trim();
        string versionValue = version.Trim();

        if (!sources.HasVulnerabilityReports)
        {
            return new HomeWhereIsPackageDetailDto(false, NoVulnerabilityReports, key, versionValue, null, null);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);

        (Dictionary<(string Key, string Version), PackageVersionMatch> matches, string? note) =
            await CollectPackageVersions(
                table,
                scope,
                (matchKey, _, matchVersion) => string.Equals(matchKey, key, StringComparison.Ordinal) &&
                                               string.Equals(matchVersion, versionValue, StringComparison.Ordinal),
                ctx
            );

        if (!matches.TryGetValue((key, versionValue), out PackageVersionMatch? match))
        {
            return new HomeWhereIsPackageDetailDto(
                true,
                null,
                key,
                versionValue,
                "Not found: this version of the package does not run now.",
                null
            );
        }

        HomeReach reach = scope.GetReach(match.ImageKeys);
        HomeImageRelations relations = HomeImageRelations.Build(reach, scope, table);

        HomeWhereIsPackageVulnerabilityDto[] vulnerabilities =
        [
            .. VulnerabilitiesOf(match, table.Rows.Where(x => x.Key.PackageKey.Value == key))
                .Select(row => new HomeWhereIsPackageVulnerabilityDto(
                        row.Key.VulnerabilityId.Value,
                        row.Title,
                        row.Severity.Rank,
                        row.HasFix ? row.FixedVersion!.Value.Value : null,
                        row.IsKnownExploited,
                        [
                            .. row.ImageKeysByInstalledVersion[versionValue]
                                .Where(reach.ImageKeys.Contains)
                                .Select(imageKey => relations.ImageIndexes[ToImageName(imageKey, table)])
                                .Distinct()
                                .Order(),
                        ]
                    )
                )
                .OrderBy(x => x.SeverityId)
                .ThenByDescending(x => x.ImageIndexes.Count)
                .ThenBy(x => x.VulnerabilityId, StringComparer.Ordinal),
        ];

        // only the sbom knows the licenses
        IReadOnlyList<string> licenses = [];

        if (sources.HasSbom)
        {
            IReadOnlyDictionary<Purl, PurlDetail> purlDetails = await sources.PurlDetails!.GetDetails(match.Purls, ctx);

            licenses =
            [
                .. match.Purls.Select(x => purlDetails.GetValueOrDefault(x))
                    .OfType<PurlDetail>()
                    .SelectMany(x => x.Licenses)
                    .SelectMany(LicenseLabels.ToLabels)
                    .Distinct()
                    .Order(StringComparer.Ordinal),
            ];
        }

        HomeWhereIsPackageDetailItemDto item = new(
            key,
            versionValue,
            ToPurl(key, versionValue),
            match.Name,
            match.Type,
            licenses,
            reach.ImageKeys.Count,
            reach.Namespaces.Count,
            reach.Workloads.Count,
            vulnerabilities.Length == 0 ? null : vulnerabilities.Min(x => x.SeverityId),
            relations.NamespaceNames,
            relations.ImageNames,
            relations.ImageNamespaceIndexes,
            relations.ImageDigests,
            vulnerabilities
        );

        return new HomeWhereIsPackageDetailDto(true, null, key, versionValue, note, item);
    }

    // ------------------------------------------------------------------------
    // license
    // ------------------------------------------------------------------------

    // one item per license: the licenses of the sbom packages that match (substring)
    public async Task<HomeWhereIsLicenseDto> FindLicense(
        string query,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string q = query.Trim();

        string? reason = LicenseUnavailableReason();

        if (reason is not null)
        {
            return new HomeWhereIsLicenseDto(false, reason, q, null, 0, []);
        }

        if (q.Length < MinLicenseQueryLength)
        {
            return new HomeWhereIsLicenseDto(true, null, q, TooShort(MinLicenseQueryLength), 0, []);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);

        (Dictionary<string, Dictionary<(string Key, string Version), PackageVersionMatch>> byLicense, string? note) =
            await CollectLicenses(
                table,
                scope,
                license => license.Contains(q, StringComparison.OrdinalIgnoreCase),
                ctx
            );

        List<HomeWhereIsLicenseItemDto> items =
        [
            .. byLicense.Select(license =>
                    {
                        HomeReach reach = scope.GetReach(license.Value.Values.SelectMany(x => x.ImageKeys));

                        return new HomeWhereIsLicenseItemDto(
                            license.Key,
                            license.Value.Count,
                            reach.ImageKeys.Count,
                            reach.Namespaces.Count,
                            reach.Workloads.Count
                        );
                    }
                )
                .OrderByDescending(x => string.Equals(x.License, q, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(x => x.Images)
                .ThenBy(x => x.License, StringComparer.Ordinal),
        ];

        return new HomeWhereIsLicenseDto(true, null, q, note, items.Count, [.. items.Take(filter.Limit),]);
    }

    // one license (exact match on its label) with all its package versions, images and namespaces
    public async Task<HomeWhereIsLicenseDetailDto> FindLicenseDetailed(
        string license,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string label = license.Trim();

        string? reason = LicenseUnavailableReason();

        if (reason is not null)
        {
            return new HomeWhereIsLicenseDetailDto(false, reason, label, null, null);
        }

        ActiveVulnerabilityTable table = await GetTable(ctx);
        HomeScope scope = new(table, filter.Namespaces);

        (Dictionary<string, Dictionary<(string Key, string Version), PackageVersionMatch>> byLicense, string? note) =
            await CollectLicenses(table, scope, x => string.Equals(x, label, StringComparison.Ordinal), ctx);

        if (!byLicense.TryGetValue(label, out Dictionary<(string Key, string Version), PackageVersionMatch>? packages))
        {
            return new HomeWhereIsLicenseDetailDto(
                true,
                null,
                label,
                "Not found: this license does not run now.",
                null
            );
        }

        HomeReach reach = scope.GetReach(packages.Values.SelectMany(x => x.ImageKeys));
        HomeImageRelations relations = HomeImageRelations.Build(reach, scope, table);

        HomeWhereIsLicensePackageDto[] versions =
        [
            .. packages.Values.Select(match =>
                    {
                        int[] imageIndexes =
                        [
                            .. match.ImageKeys.Where(reach.ImageKeys.Contains)
                                .Select(imageKey => relations.ImageIndexes[ToImageName(imageKey, table)])
                                .Distinct()
                                .Order(),
                        ];

                        return new HomeWhereIsLicensePackageDto(
                            match.PackageKey,
                            match.Version,
                            ToPurl(match.PackageKey, match.Version),
                            match.Name,
                            match.Type,
                            imageIndexes.Length,
                            imageIndexes
                        );
                    }
                )
                .OrderByDescending(x => x.Images)
                .ThenBy(x => x.PackageKey, StringComparer.Ordinal)
                .ThenBy(x => x.Version, StringComparer.Ordinal),
        ];

        HomeWhereIsLicenseDetailItemDto item = new(
            label,
            versions.Length,
            reach.ImageKeys.Count,
            reach.Namespaces.Count,
            reach.Workloads.Count,
            relations.NamespaceNames,
            relations.ImageNames,
            relations.ImageNamespaceIndexes,
            relations.ImageDigests,
            versions
        );

        return new HomeWhereIsLicenseDetailDto(true, null, label, note, item);
    }

    // ------------------------------------------------------------------------
    // check
    // ------------------------------------------------------------------------

    public async Task<HomeWhereIsCheckDto> FindCheck(string query, HomeFilter filter, CancellationToken ctx = default)
    {
        string q = query.Trim();

        if (!sources.HasSecurityAssessmentReports)
        {
            return new HomeWhereIsCheckDto(false, NoSecurityAssessments, q, null, 0, []);
        }

        if (q.Length < MinQueryLength)
        {
            return new HomeWhereIsCheckDto(true, null, q, TooShort(MinQueryLength), 0, []);
        }

        // the scope works on the reports here, the table is not needed
        HomeScope scope = new(EmptyTable, filter.Namespaces);
        string normalizedQuery = NormalizeCheckId(q);

        List<(HomeWhereIsCheckItemDto Item, bool IsIdMatch)> matches =
        [
            .. CheckGroups(
                    await assessmentReportsLoader.Load(ctx),
                    scope,
                    (check, _) => IsCheckMatch(check, q, normalizedQuery)
                )
                .Select(group =>
                    {
                        Check check = group.First().Check;
                        HomeAssessmentReport[] reports = DistinctReports(group);

                        HomeWhereIsCheckItemDto item = new(
                            group.Key.Family,
                            group.Key.CheckId.Value,
                            check.Title.Value,
                            check.Severity.Rank,
                            reports.Length,
                            CountNamespaces(reports)
                        );

                        return (item, NormalizeCheckId(group.Key.CheckId.Value) == normalizedQuery);
                    }
                ),
        ];

        List<HomeWhereIsCheckItemDto> items =
        [
            .. matches.OrderByDescending(x => x.IsIdMatch)
                .ThenBy(x => x.Item.SeverityId)
                .ThenByDescending(x => x.Item.Resources)
                .ThenBy(x => x.Item.CheckId, StringComparer.Ordinal)
                .Select(x => x.Item),
        ];

        return new HomeWhereIsCheckDto(true, null, q, null, items.Count, [.. items.Take(filter.Limit),]);
    }

    // one check (family and id, exact), one row per failing resource
    public async Task<HomeWhereIsCheckDetailDto> FindCheckDetailed(
        string family,
        string checkId,
        HomeFilter filter,
        CancellationToken ctx = default
    )
    {
        string familyValue = family.Trim();
        string id = checkId.Trim();

        if (!sources.HasSecurityAssessmentReports)
        {
            return new HomeWhereIsCheckDetailDto(false, NoSecurityAssessments, familyValue, id, null, null);
        }

        HomeScope scope = new(EmptyTable, filter.Namespaces);

        IGrouping<(string Family, CheckId CheckId), (HomeAssessmentReport Report, Check Check)>? group = CheckGroups(
                await assessmentReportsLoader.Load(ctx),
                scope,
                (check, report) => string.Equals(report.Family, familyValue, StringComparison.Ordinal) &&
                                   string.Equals(check.CheckId.Value, id, StringComparison.Ordinal)
            )
            .FirstOrDefault();

        if (group is null)
        {
            return new HomeWhereIsCheckDetailDto(
                true,
                null,
                familyValue,
                id,
                "Not found: this check does not fail now.",
                null
            );
        }

        Check first = group.First().Check;
        HomeAssessmentReport[] reports = DistinctReports(group);

        HomeWhereIsCheckDetailItemDto item = new(
            group.Key.Family,
            group.Key.CheckId.Value,
            first.Title.Value,
            first.Severity.Rank,
            first.Category.Value,
            first.Description.Value,
            first.Remediation.Value,
            reports.Length,
            CountNamespaces(reports),
            [
                .. reports.Select(ToResource)
                    .OrderBy(x => x.NamespaceName is null)
                    .ThenBy(x => x.NamespaceName, StringComparer.Ordinal)
                    .ThenBy(x => x.ResourceKind, StringComparer.Ordinal)
                    .ThenBy(x => x.ResourceName, StringComparer.Ordinal),
            ]
        );

        return new HomeWhereIsCheckDetailDto(true, null, familyValue, id, null, item);
    }

    // the rows in scope whose id is accepted, by id
    private static IEnumerable<IGrouping<VulnerabilityId, ActiveVulnerability>> VulnerabilityGroups(
        ActiveVulnerabilityTable table,
        HomeScope scope,
        Func<string, bool> acceptsId
    ) =>
        table.Rows.Where(x => acceptsId(x.Key.VulnerabilityId.Value) && scope.Contains(x))
            .GroupBy(x => x.Key.VulnerabilityId);

    // the (package key, version) pairs in scope that the filter accepts, with their images (and purls, from the sbom):
    // the sbom when there is one (all the packages, and how many running images have none yet is in the note), else the
    // vulnerability reports (only the vulnerable packages)
    private async Task<(Dictionary<(string Key, string Version), PackageVersionMatch> Matches, string? Note)>
        CollectPackageVersions(
            ActiveVulnerabilityTable table,
            HomeScope scope,
            Func<string, string, string, bool> accepts,
            CancellationToken ctx
        )
    {
        Dictionary<(string Key, string Version), PackageVersionMatch> matches = [];

        if (sources.HasSbom)
        {
            (IReadOnlyDictionary<Digest, ImagePurls> imagePurls, int imagesWithoutSbom) =
                await GetImagePurls(table, scope, ctx);

            foreach ((Digest digest, ImagePurls purls) in imagePurls)
            {
                foreach (Purl purl in purls.Purls)
                {
                    Purl.Components components = purl.Parse();
                    string packageKey = PackageKey.FromPurl(purl)?.Value ?? purl.Value;
                    string name = components.Name ?? purl.Value;
                    string version = components.Version ?? string.Empty;

                    if (accepts(packageKey, name, version))
                    {
                        GetVersionMatch(matches, packageKey, name, components.Type, version).Add(digest.Value, purl);
                    }
                }
            }

            return (matches, NotSearchedNote(imagesWithoutSbom, table, scope));
        }

        foreach (ActiveVulnerability row in table.Rows)
        {
            foreach ((string version, HashSet<string> imageKeys) in row.ImageKeysByInstalledVersion)
            {
                if (!accepts(row.Key.PackageKey.Value, row.PackageName.Value, version))
                {
                    continue;
                }

                foreach (string imageKey in imageKeys.Where(key => scope.Contains(table.Images[key])))
                {
                    GetVersionMatch(
                            matches,
                            row.Key.PackageKey.Value,
                            row.PackageName.Value,
                            new Purl(row.Key.PackageKey.Value).Type,
                            version
                        )
                        .Add(imageKey, null);
                }
            }
        }

        return (matches, "Only the vulnerable packages are searched (SBOM reports are not enabled).");
    }

    private static PackageVersionMatch GetVersionMatch(
        Dictionary<(string Key, string Version), PackageVersionMatch> matches,
        string packageKey,
        string name,
        string? type,
        string version
    )
    {
        if (!matches.TryGetValue((packageKey, version), out PackageVersionMatch? match))
        {
            match = new PackageVersionMatch(packageKey, name, type, version);
            matches[(packageKey, version)] = match;
        }

        return match;
    }

    // the rows of the package that were found in this version, in the images of the match
    private static ActiveVulnerability[] VulnerabilitiesOf(
        PackageVersionMatch match,
        IEnumerable<ActiveVulnerability> rowsOfPackage
    ) =>
    [
        .. rowsOfPackage.Where(row =>
            row.ImageKeysByInstalledVersion.TryGetValue(match.Version, out HashSet<string>? imageKeys) &&
            imageKeys.Any(match.ImageKeys.Contains)
        ),
    ];

    // the package key with the version before the qualifiers: pkg:deb/ubuntu/libc6?distro=ubuntu-22.04 + 2.35-1
    // -> pkg:deb/ubuntu/libc6@2.35-1?distro=ubuntu-22.04 (what the reports give, not percent-encoded)
    private static string ToPurl(string packageKey, string version)
    {
        if (version.Length == 0)
        {
            return packageKey;
        }

        int qualifiers = packageKey.IndexOf('?', StringComparison.Ordinal);

        return qualifiers < 0 ? $"{packageKey}@{version}"
            : $"{packageKey[..qualifiers]}@{version}{packageKey[qualifiers..]}";
    }

    // the licenses need the sbom, and the images and namespaces come from the vulnerability reports
    private string? LicenseUnavailableReason() =>
        !sources.HasVulnerabilityReports ? NoVulnerabilityReports : !sources.HasSbom ? NoSbom : null;

    // license label -> its package versions (with images and purls) in scope, for the licenses that the filter accepts
    private async
        Task<(Dictionary<string, Dictionary<(string Key, string Version), PackageVersionMatch>> ByLicense, string? Note
            )> CollectLicenses(
            ActiveVulnerabilityTable table,
            HomeScope scope,
            Func<string, bool> accepts,
            CancellationToken ctx
        )
    {
        (IReadOnlyDictionary<Digest, ImagePurls> imagePurls, int imagesWithoutSbom) =
            await GetImagePurls(table, scope, ctx);

        Dictionary<Purl, HashSet<string>> imageKeysByPurl = [];

        foreach ((Digest digest, ImagePurls purls) in imagePurls)
        {
            foreach (Purl purl in purls.Purls)
            {
                if (!imageKeysByPurl.TryGetValue(purl, out HashSet<string>? imageKeys))
                {
                    imageKeys = [];
                    imageKeysByPurl[purl] = imageKeys;
                }

                imageKeys.Add(digest.Value);
            }
        }

        IReadOnlyDictionary<Purl, PurlDetail> purlDetails =
            await sources.PurlDetails!.GetDetails(imageKeysByPurl.Keys, ctx);

        Dictionary<string, Dictionary<(string Key, string Version), PackageVersionMatch>> byLicense =
            new(StringComparer.Ordinal);

        foreach ((Purl purl, PurlDetail detail) in purlDetails)
        {
            foreach (string license in detail.Licenses.ToLabels())
            {
                if (!accepts(license))
                {
                    continue;
                }

                if (!byLicense.TryGetValue(
                        license,
                        out Dictionary<(string Key, string Version), PackageVersionMatch>? packages
                    ))
                {
                    packages = [];
                    byLicense[license] = packages;
                }

                Purl.Components components = purl.Parse();

                PackageVersionMatch match = GetVersionMatch(
                    packages,
                    PackageKey.FromPurl(purl)?.Value ?? purl.Value,
                    components.Name ?? purl.Value,
                    components.Type,
                    components.Version ?? string.Empty
                );

                foreach (string imageKey in imageKeysByPurl[purl])
                {
                    match.Add(imageKey, purl);
                }
            }
        }

        return (byLicense, NotSearchedNote(imagesWithoutSbom, table, scope));
    }

    // the sbom purls of the running images in scope, and how many of them have no sbom yet
    private async Task<(IReadOnlyDictionary<Digest, ImagePurls> ImagePurls, int ImagesWithoutSbom)> GetImagePurls(
        ActiveVulnerabilityTable table,
        HomeScope scope,
        CancellationToken ctx
    )
    {
        Digest[] digests =
        [
            .. table.Images.Values.Where(x => x.Digest is not null && scope.Contains(x)).Select(x => x.Digest!.Value),
        ];

        IReadOnlyDictionary<Digest, ImagePurls> imagePurls = await sources.ImagePurls!.GetDetails(digests, ctx);

        return (imagePurls, digests.Length - imagePurls.Count);
    }

    // the failing checks of the reports in scope that are accepted, by (family, check id)
    private static IEnumerable<IGrouping<(string Family, CheckId CheckId), (HomeAssessmentReport Report, Check Check)>>
        CheckGroups(
            IEnumerable<HomeAssessmentReport> reports,
            HomeScope scope,
            Func<Check, HomeAssessmentReport, bool> accepts
        ) =>
        reports.Where(report => scope.Contains(report.NamespaceName, report.IsClusterScoped))
            .SelectMany(report => report.Checks.Select(check => (Report: report, Check: check)))
            .Where(x => accepts(x.Check, x.Report))
            .GroupBy(x => (x.Report.Family, x.Check.CheckId));

    private static HomeAssessmentReport[] DistinctReports(
        IEnumerable<(HomeAssessmentReport Report, Check Check)> group
    ) =>
        [.. group.Select(x => x.Report).DistinctBy(x => x.Uid),];

    private static int CountNamespaces(IEnumerable<HomeAssessmentReport> reports) =>
        reports.Where(x => !x.IsClusterScoped).Select(x => x.NamespaceName).Distinct().Count();

    private static bool IsCheckMatch(Check check, string query, string normalizedQuery) =>
        NormalizeCheckId(check.CheckId.Value) == normalizedQuery ||
        check.CheckId.Value.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        check.Title.Value.Contains(query, StringComparison.OrdinalIgnoreCase);

    // KSV014, KSV-0014, AVD-KSV-0014 -> KSV14: Trivy reports the same check with different id formats
    private static string NormalizeCheckId(string checkId)
    {
        string value = checkId.Trim().ToUpperInvariant();

        if (value.StartsWith("AVD-", StringComparison.Ordinal))
        {
            value = value[4..];
        }

        value = value.Replace("-", string.Empty, StringComparison.Ordinal);

        Match match = CheckIdRegex().Match(value);

        return match.Success && int.TryParse(match.Groups[2].Value, out int number) ? $"{match.Groups[1].Value}{number}"
            : value;
    }

    [GeneratedRegex("^([A-Z]+)([0-9]+)$")]
    private static partial Regex CheckIdRegex();

    // the assessed resource: the owner of the report when there is one, else the report
    private static HomeWhereIsCheckResourceDto ToResource(HomeAssessmentReport report)
    {
        OwnerReference? owner = report.Metadata.OwnerReferences.Count > 0 ? report.Metadata.OwnerReferences[0] : null;

        return new HomeWhereIsCheckResourceDto(
            report.Kind,
            report.IsClusterScoped ? null : report.NamespaceName.Value,
            owner?.Kind.Value ?? report.Kind,
            owner?.Name.Value ?? report.Metadata.Name.Value
        );
    }

    private Task<ActiveVulnerabilityTable> GetTable(CancellationToken ctx) =>
        tableCache.GetOrBuild(tableBuilder.Build, ctx);

    private static string TooShort(int minLength) => $"Type at least {minLength} characters.";

    // which images a search in the sboms does not see: the ones without an sbom yet, and the cluster-scoped ones (they
    // have no digest, so no purls; with a namespace filter they are out of scope anyway)
    private static string? NotSearchedNote(int imagesWithoutSbom, ActiveVulnerabilityTable table, HomeScope scope)
    {
        string?[] notes =
        [
            WithoutSbomNote(imagesWithoutSbom),
            ClusterScopedNote(table.Images.Values.Count(x => x.Digest is null && scope.Contains(x))),
        ];

        return notes.Any(static x => x is not null) ? string.Join(' ', notes.OfType<string>()) : null;
    }

    private static string? ClusterScopedNote(int clusterScopedImages) =>
        clusterScopedImages switch
        {
            0 => null,
            1 => "1 cluster-scoped report (e.g. of a node) is not searched.",
            _ => $"{clusterScopedImages} cluster-scoped reports (e.g. of the nodes) are not searched.",
        };

    private static string? WithoutSbomNote(int imagesWithoutSbom) =>
        imagesWithoutSbom switch
        {
            0 => null,
            1 => "1 running image has no SBOM report yet, it is not searched.",
            _ => $"{imagesWithoutSbom} running images have no SBOM report yet, they are not searched.",
        };

    private sealed class PackageVersionMatch(string packageKey, string name, string? type, string version)
    {
        public string PackageKey { get; } = packageKey;
        public string Name { get; } = name;
        public string? Type { get; } = type;
        public string Version { get; } = version;
        public HashSet<string> ImageKeys { get; } = new(StringComparer.Ordinal);
        public HashSet<Purl> Purls { get; } = [];

        public void Add(string imageKey, Purl? purl)
        {
            ImageKeys.Add(imageKey);

            if (purl is { } value)
            {
                Purls.Add(value);
            }
        }
    }

    // "pkg:..." = purl prefix, matched on the package key (purl without version) and, after an "@", on the version;
    // anything else = name substring; all case-insensitive
    private sealed record PackageMatcher(string? KeyPrefix, string? VersionPrefix, string? NameSubstring)
    {
        public static PackageMatcher Parse(string query)
        {
            if (!query.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase))
            {
                return new PackageMatcher(null, null, query);
            }

            int at = query.IndexOf('@');

            return at < 0 ? new PackageMatcher(query, null, null)
                : new PackageMatcher(query[..at], query[(at + 1)..], null);
        }

        public bool Matches(string packageKey, string name, string version) =>
            NameSubstring is not null ? name.Contains(NameSubstring, StringComparison.OrdinalIgnoreCase)
                : packageKey.StartsWith(KeyPrefix!, StringComparison.OrdinalIgnoreCase) &&
                  (string.IsNullOrEmpty(VersionPrefix) ||
                   version.StartsWith(VersionPrefix, StringComparison.OrdinalIgnoreCase));
    }
}
