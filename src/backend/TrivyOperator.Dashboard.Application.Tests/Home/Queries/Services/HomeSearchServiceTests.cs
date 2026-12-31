using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Home.Queries.Services;

// every total is worked out by hand from the tables of TestCluster
public sealed class HomeSearchServiceTests
{
    private static readonly HomeFilter All = new(DateTime.MinValue, null, null, 100);
    private static readonly HomeFilter TeamB = All with { Namespaces = ["team-b",], };

    private readonly TestCluster cluster = new();

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Vulnerability_is_found_with_its_packages_and_reach()
    {
        HomeWhereIsVulnerabilityDto dto = await Service().FindVulnerability(" cve-2026-0001 ", All, Ctx);

        HomeWhereIsVulnerabilityItemDto item = Assert.Single(dto.Items);
        Assert.Equal((0, true, 2, 1), (item.SeverityId, item.IsKnownExploited, item.Packages, item.FixablePackages));
        Assert.Equal((2, 2, 4), (item.Images, item.Namespaces, item.Workloads));
        Assert.Equal(
            [new HomeWhereIsVulnerabilitySeverityDto(0, 1), new HomeWhereIsVulnerabilitySeverityDto(1, 1),],
            item.PackagesBySeverity
        );
        Assert.Null(dto.Note);
    }

    // all the severities are searched
    [Fact]
    public async Task Beginning_of_an_id_finds_all_and_the_limit_cuts_only_the_list()
    {
        HomeWhereIsVulnerabilityDto dto =
            await Service().FindVulnerability("CVE-2026", All with { Limit = 4, }, Ctx);

        Assert.Equal(5, dto.TotalMatches);
        Assert.Equal(["0001", "0002", "0003", "0004",], dto.Items.Select(x => x.VulnerabilityId[^4..]));
    }

    [Fact]
    public async Task Exact_id_is_first()
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(vulnerabilities: TestReports.Vulnerability("CVE-2026-10001")),
            TestReports.VulnerabilityReport(
                TestCluster.App2,
                vulnerabilities:
                [
                    TestReports.Vulnerability("CVE-2026-10001"),
                    TestReports.Vulnerability("CVE-2026-1000", Severities.Low),
                ]
            ),
        ];

        HomeWhereIsVulnerabilityDto dto = await Service().FindVulnerability("cve-2026-1000", All, Ctx);

        Assert.Equal(["CVE-2026-1000", "CVE-2026-10001",], dto.Items.Select(x => x.VulnerabilityId));
    }

    [Theory]
    [InlineData("CVE")]
    [InlineData(" CVE ")]
    [InlineData("CVE-2026-9999")]
    // inside an id is no match
    [InlineData("2026-0001")]
    public async Task Too_short_or_unknown_vulnerability_has_a_note(string query)
    {
        HomeWhereIsVulnerabilityDto dto = await Service().FindVulnerability(query, All, Ctx);

        Assert.Equal((true, 0), (dto.IsAvailable, dto.TotalMatches));
        Assert.NotNull(dto.Note);
    }

    [Fact]
    public async Task Vulnerability_of_a_namespace()
    {
        HomeWhereIsVulnerabilityItemDto item =
            Assert.Single((await Service().FindVulnerability("CVE-2026-0001", TeamB, Ctx)).Items);

        Assert.Equal((1, 1, 1), (item.Images, item.Namespaces, item.Workloads));
        Assert.Empty((await Service().FindVulnerability("CVE-2026-0004", TeamB, Ctx)).Items);
    }

    [Fact]
    public async Task Vulnerability_detail_has_the_images_of_each_package()
    {
        HomeWhereIsVulnerabilityDetailItemDto item =
            (await Service().FindVulnerabilityDetailed("cve-2026-0001", All, Ctx)).Item!;

        Assert.Equal(["openssl", "libssl",], item.Packages.Select(x => x.PackageName));
        Assert.Equal([[0, 1,], [0,],], item.Packages.Select(x => x.ImageIndexes));
        Assert.Equal([[0, 1,], [0,],], item.ImageNamespaceIndexes);
        // the detail is of exactly one id
        Assert.Null((await Service().FindVulnerabilityDetailed("CVE-2026", All, Ctx)).Item);
    }

    // without the SBOMs only what the vulnerability reports name is known: the note says it
    [Fact]
    public async Task Package_without_sboms_is_searched_in_the_vulnerable_ones()
    {
        HomeWhereIsPackageDto dto = await Service().FindPackage("ZLIB", All, Ctx);

        Assert.Equal("VulnerabilityReports", dto.Source);
        Assert.NotNull(dto.Note);
        Assert.Equal(
            [("1.1.0", 1, 2, (int?)1), ("1.2.0", 1, 1, 1),],
            dto.Items.Select(x => (x.Version, x.Images, x.VulnerabilityIds, x.MaxSeverityId))
        );
        Assert.Equal(0, (await Service().FindPackage("bash", All, Ctx)).TotalMatches);
    }

    [Fact]
    public async Task Package_with_sboms_is_found_also_without_vulnerabilities()
    {
        cluster.AddSboms();

        HomeWhereIsPackageDto dto = await Service().FindPackage("bash", All, Ctx);

        Assert.Equal("Sbom", dto.Source);
        // app2 has none
        Assert.StartsWith("1 running image has no SBOM", dto.Note);
        HomeWhereIsPackageItemDto item = Assert.Single(dto.Items);
        Assert.Equal((0, null), (item.VulnerabilityIds, item.MaxSeverityId));
        Assert.Equal((1, 2, 3), (item.Images, item.Namespaces, item.Workloads));
        Assert.Equal(("pkg:deb/debian/bash@5.2.0", "deb"), (item.Purl, item.Type));
    }

    // the node has only a cluster report; in a namespace it is not expected
    [Fact]
    public async Task Search_in_the_sboms_says_that_cluster_reports_are_not_searched()
    {
        cluster.AddSboms();

        Assert.Equal(
            "1 running image has no SBOM report yet, it is not searched. " +
            "1 cluster-scoped report (e.g. of a node) is not searched.",
            (await Service().FindPackage("bash", All, Ctx)).Note
        );
        Assert.EndsWith("is not searched.", (await Service().FindLicense("zlib", All, Ctx)).Note);
        Assert.Contains("cluster-scoped", (await Service().FindLicense("zlib", All, Ctx)).Note);
        Assert.DoesNotContain("cluster-scoped", (await Service().FindPackage("bash", TeamB, Ctx)).Note ?? "");
    }

    [Theory]
    [InlineData("pkg:deb/debian/zlib", "1.1.0 1.2.0")]
    [InlineData("pkg:deb/debian/zlib@1.2.0", "1.2.0")]
    // e.g. all the patches of a minor version
    [InlineData("pkg:deb/debian/zlib@1.2", "1.2.0")]
    [InlineData("pkg:deb/debian/zlib@", "1.1.0 1.2.0")]
    [InlineData("pkg:deb/debian/zlib@9", "")]
    [InlineData("pkg:npm/zlib", "")]
    // the version is only read in a package URL
    [InlineData("zlib@1.2.0", "")]
    public async Task Package_url_can_have_a_version(string query, string expected)
    {
        cluster.AddSboms();

        HomeWhereIsPackageDto dto = await Service().FindPackage(query, All, Ctx);

        Assert.Equal(expected, string.Join(' ', dto.Items.Select(x => x.Version)));
    }

    [Fact]
    public async Task Package_with_exactly_the_name_is_first()
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(
                TestCluster.App1,
                vulnerabilities: TestCluster.Vulnerability(1, "openssl-dev", Severities.High, "3.0.0")
            ),
            TestReports.VulnerabilityReport(
                TestCluster.App2,
                vulnerabilities:
                [
                    TestCluster.Vulnerability(1, "openssl-dev", Severities.High, "3.0.0"),
                    TestCluster.Vulnerability(1, "openssl", Severities.High, "3.0.0"),
                ]
            ),
        ];

        Assert.Equal(
            ["openssl", "openssl-dev",],
            (await Service().FindPackage("openssl", All, Ctx)).Items.Select(x => x.Name)
        );
    }

    [Fact]
    public async Task Package_of_a_namespace()
    {
        cluster.AddSboms();

        Assert.Equal(
            [("1.1.0", 1), ("1.2.0", 1),],
            (await Service().FindPackage("zlib", TeamB, Ctx)).Items.Select(x => (x.Version, x.Workloads))
        );
        HomeWhereIsPackageDto teamA =
            await Service().FindPackage("zlib", All with { Namespaces = ["team-a",], }, Ctx);
        Assert.Equal(("1.2.0", 2), (Assert.Single(teamA.Items).Version, teamA.Items[0].Workloads));
    }

    [Fact]
    public async Task Package_detail_has_its_licenses_and_vulnerabilities()
    {
        cluster.AddSboms();

        HomeWhereIsPackageDetailItemDto item =
            (await Service().FindPackageDetailed("pkg:deb/debian/zlib", "1.1.0", All, Ctx)).Item!;

        Assert.Equal(["Zlib",], item.Licenses);
        Assert.Equal(["team/web:1.0.0",], item.ImageNames);
        Assert.Equal(
            [("CVE-2026-0002", 1, "1.2.1"), ("CVE-2026-0005", 2, null),],
            item.Vulnerabilities.Select(x => (x.VulnerabilityId, x.SeverityId, x.FixedVersion))
        );
        HomeWhereIsPackageDetailDto other =
            await Service().FindPackageDetailed("pkg:deb/debian/zlib", "9.9.9", All, Ctx);
        Assert.Null(other.Item);
        Assert.NotNull(other.Note);
    }

    [Fact]
    public async Task License_is_found_with_its_packages()
    {
        cluster.AddSboms();

        HomeWhereIsLicenseItemDto item = Assert.Single((await Service().FindLicense("zlib", All, Ctx)).Items);

        // two versions of the package, in two images
        Assert.Equal(("Zlib", 2, 2), (item.License, item.Packages, item.Images));
        Assert.Equal(
            "GPL-3.0-only",
            Assert.Single((await Service().FindLicense("gp", All, Ctx)).Items).License
        );
    }

    [Fact]
    public async Task License_detail_has_the_versions_of_the_packages()
    {
        cluster.AddSboms();

        HomeWhereIsLicenseDetailItemDto item = (await Service().FindLicenseDetailed("Zlib", All, Ctx)).Item!;

        Assert.Equal(["1.1.0", "1.2.0",], item.PackageVersions.Select(x => x.Version));
        Assert.Equal([[1,], [0,],], item.PackageVersions.Select(x => x.ImageIndexes));
        Assert.Null((await Service().FindLicenseDetailed("MIT", All, Ctx)).Item);
    }

    // the check is written in several ways, in Trivy and in its documentation
    [Theory]
    [InlineData("KSV014")]
    [InlineData("AVD-KSV-0014")]
    [InlineData("ksv-0014")]
    [InlineData("KSV-14")]
    [InlineData("root file")]
    public async Task Check_is_found_by_any_form_of_its_id_and_by_its_title(string query)
    {
        cluster.AddAssessments();

        HomeWhereIsCheckItemDto item = Assert.Single((await Service().FindCheck(query, All, Ctx)).Items);

        Assert.Equal(("ConfigAudit", "KSV-0014", 2, 2), (item.Family, item.CheckId, item.Resources, item.Namespaces));
    }

    [Fact]
    public async Task Checks_are_listed_from_the_worst()
    {
        cluster.AddAssessments();

        HomeWhereIsCheckDto dto = await Service().FindCheck("KSV", All with { Limit = 3, }, Ctx);

        Assert.Equal(4, dto.TotalMatches);
        Assert.Equal(["KSV-0041", "KSV-0014", "KSV-0100",], dto.Items.Select(x => x.CheckId));
    }

    [Fact]
    public async Task Check_of_a_namespace()
    {
        cluster.AddAssessments();

        Assert.Equal(1, Assert.Single((await Service().FindCheck("KSV014", TeamB, Ctx)).Items).Resources);
        // it fails only in a cluster role
        Assert.Empty((await Service().FindCheck("KSV041", TeamB, Ctx)).Items);
    }

    [Fact]
    public async Task Check_detail_has_the_resources()
    {
        cluster.AddAssessments();

        HomeWhereIsCheckDetailItemDto item =
            (await Service().FindCheckDetailed("RbacAssessment", "KSV-0041", All, Ctx)).Item!;

        HomeWhereIsCheckResourceDto resource = Assert.Single(item.Rows);
        Assert.Equal(("ClusterRole", "admin"), (resource.ResourceKind, resource.ResourceName));
        Assert.Null(resource.NamespaceName);
        Assert.Equal("KSV-0041: made-up remediation", item.Remediation);
        Assert.Null((await Service().FindCheckDetailed("ConfigAudit", "KSV-0041", All, Ctx)).Item);
    }

    [Fact]
    public async Task Short_text_is_not_searched()
    {
        cluster.AddAssessments();
        cluster.AddSboms();
        HomeSearchService service = Service();

        Assert.Equal((0, true), Note(await service.FindPackage("zl", All, Ctx), x => (x.TotalMatches, x.Note)));
        Assert.Equal((0, true), Note(await service.FindCheck("KS", All, Ctx), x => (x.TotalMatches, x.Note)));
        Assert.Equal((0, true), Note(await service.FindLicense("G", All, Ctx), x => (x.TotalMatches, x.Note)));

        static (int, bool) Note<T>(T dto, Func<T, (int, string?)> select) =>
            (select(dto).Item1, select(dto).Item2?.StartsWith("Type at least") == true);
    }

    [Fact]
    public async Task Search_says_when_its_reports_are_not_enabled()
    {
        // no SBOM and no assessment reports are in the cluster yet
        Assert.Contains("SBOM", (await Service().FindLicense("Zlib", All, Ctx)).UnavailableReason);
        Assert.False((await Service().FindCheck("KSV014", All, Ctx)).IsAvailable);

        cluster.VulnerabilityReports = null;
        cluster.ClusterVulnerabilityReports = null;

        Assert.False((await Service().FindVulnerability("CVE-2026-0001", All, Ctx)).IsAvailable);
        Assert.False((await Service().FindPackage("zlib", All, Ctx)).IsAvailable);
    }

    private HomeSearchService Service()
    {
        HomeReportSources sources = cluster.Sources();

        return new HomeSearchService(
            sources,
            new ActiveVulnerabilityTableCache(),
            cluster.TableBuilder(),
            new HomeAssessmentReportsLoader(sources)
        );
    }
}