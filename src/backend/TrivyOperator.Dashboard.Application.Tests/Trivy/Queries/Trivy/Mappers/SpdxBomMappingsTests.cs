using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Mappers;

public sealed class SpdxBomMappingsTests
{
    private readonly SpdxBom bom = TestReports.SbomReport(
        components:
        [
            TestReports.Component("image", dependsOn: "openssl"),
            TestReports.Component(
                "openssl",
                "pkg:deb/debian/openssl@3.0.0",
                [License.FromIdOrName("OpenSSL", null, null)!, License.FromIdOrName("MIT", null, null)!,]
            ),
        ]
    ).ToSpdx();

    [Fact]
    public void Document_has_the_name_of_the_image_unless_another_is_given()
    {
        Assert.Equal("team/app", bom.Name);
        Assert.Equal("example", TestReports.SbomReport().ToSpdx("example").Name);
    }

    // the same digest can be in two repositories
    [Fact]
    public void Document_has_the_name_of_the_newest_workload() => Assert.Equal(
        "team/new",
        TestReports.SbomReport(
                occurrences:
                [
                    TestReports.Occurrence(TestReports.Image("team/old"), createdAt: TestSnapshots.Day(1)),
                    TestReports.Occurrence(TestReports.Image("team/new"), createdAt: TestSnapshots.Day(2)),
                ]
            )
            .ToSpdx()
            .Name
    );

    // SPDX 2.3: "SPDXRef-" and then only letters, digits, dots and hyphens
    [Fact]
    public void Ids_are_valid_and_every_relationship_points_to_a_package()
    {
        string[] ids = [.. bom.Packages.Select(x => x.SPDXID),];

        Assert.All(ids, x => Assert.Matches("^SPDXRef-[A-Za-z0-9.-]+$", x));
        Assert.Equal(
            [("SPDXRef-DOCUMENT", "DESCRIBES", ids[0]), (ids[0], "DEPENDS_ON", ids[1]),],
            bom.Relationships.Select(x => (x.SpdxElementId, x.RelationshipType, x.RelatedSpdxElement))
        );
        Assert.Equal("SPDXRef-DOCUMENT", bom.SPDXID);
    }

    [Fact]
    public void License_is_an_expression_or_no_assertion() =>
        Assert.Equal(["NOASSERTION", "OpenSSL AND MIT",], bom.Packages.Select(x => x.LicenseDeclared));

    [Fact]
    public void License_outside_the_spdx_list_is_a_reference_declared_once()
    {
        License license = License.FromIdOrName("Artistic-dist", null, null)!;

        SpdxBom result = TestReports.SbomReport(
            components:
            [
                TestReports.Component("image"),
                TestReports.Component("perl", licenses: [license, License.FromIdOrName("MIT", null, null)!,]),
                TestReports.Component("perl-base", licenses: [license,]),
            ]
        ).ToSpdx();

        Assert.Equal(
            ["NOASSERTION", "LicenseRef-Artistic-dist AND MIT", "LicenseRef-Artistic-dist",],
            result.Packages.Select(x => x.LicenseDeclared)
        );
        SpdxExtractedLicensingInfo info = Assert.Single(result.HasExtractedLicensingInfos);
        Assert.Equal(("LicenseRef-Artistic-dist", "Artistic-dist"), (info.LicenseId, info.Name));
        Assert.NotEmpty(info.ExtractedText);
        Assert.Empty(bom.HasExtractedLicensingInfos);
    }
}