using System.Text.Json;
using System.Xml.Linq;
using System.Xml.Serialization;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Mappers;

// the exports are read by other tools
public sealed class CycloneDxBomMappingsTests
{
    private static readonly SbomReport Report = TestReports.SbomReport(
        components:
        [
            TestReports.Component("image", dependsOn: ["openssl", "made-up",]),
            TestReports.Component(
                "openssl",
                "pkg:deb/debian/openssl@3.0.0",
                [License.FromIdOrName("OpenSSL", null, null)!,],
                "zlib"
            ),
            TestReports.Component(
                "zlib",
                "pkg:deb/debian/zlib@1.0.0",
                [License.FromIdOrName("Zlib", null, null)!, License.FromExpression("MIT OR BSD-3-Clause")!,]
            ),
            TestReports.Component("made-up"),
        ]
    );

    private readonly CycloneDxBom bom = Report.ToCycloneDx();

    [Fact]
    public void Image_is_the_subject_and_not_one_of_its_components()
    {
        Assert.Equal("image", bom.Metadata?.Component?.Name);
        Assert.Equal(["openssl", "zlib", "made-up",], bom.Components.Select(x => x.Name));
        Assert.Equal(("CycloneDX", "1.6", 1), (bom.BomFormat, bom.SpecVersion, bom.Version));
    }

    // a reference to nothing makes the document invalid
    [Fact]
    public void Every_dependency_points_to_a_component()
    {
        string[] refs = [bom.Metadata!.Component!.BomRef, .. bom.Components.Select(x => x.BomRef),];

        Assert.Equal(refs.Length, refs.Distinct().Count());
        Assert.Equal([refs[0], refs[1],], bom.Dependencies.Select(x => x.Ref));
        Assert.Equal([refs[1], refs[3],], bom.Dependencies[0].DependsOnJson);
        Assert.Equal([refs[2],], bom.Dependencies[1].DependsOnJson);
    }

    // the format takes a list of licenses, or a single expression
    [Fact]
    public void Licenses_are_a_list_or_one_expression()
    {
        Assert.Equal("OpenSSL", Assert.Single(bom.Components[0].LicensesJson!).License?.Id);

        CycloneDxLicenseContainer expression = Assert.Single(bom.Components[1].LicensesJson!);
        Assert.Equal("Zlib AND (MIT OR BSD-3-Clause)", expression.Expression);
        Assert.Null(expression.License);

        Assert.Null(bom.Components[2].LicensesJson);
    }

    // the format takes one of the two, and as id only one of the SPDX list, in its case
    [Theory]
    [InlineData("MIT", "MIT License", "MIT", null)]
    [InlineData(null, "MIT License", null, "MIT License")]
    [InlineData("mit", null, "MIT", null)]
    [InlineData("Artistic-dist", null, null, "Artistic-dist")]
    [InlineData("made-up", "Made-up License", null, "Made-up License")]
    public void License_has_an_id_or_a_name(string? id, string? name, string? expectedId, string? expectedName)
    {
        SbomReport report = TestReports.SbomReport(
            components:
            [
                TestReports.Component("image"),
                TestReports.Component("openssl", licenses: [License.FromIdOrName(id, name, null)!,]),
            ]
        );

        CycloneDxLicense license = Assert.Single(report.ToCycloneDx().Components[0].LicensesJson!).License!;

        Assert.Equal((expectedId, expectedName), (license.Id, license.Name));
    }

    // an empty one is not valid
    [Fact]
    public void Missing_image_component_is_left_out()
    {
        CycloneDxBom result = TestReports.SbomReport().ToCycloneDx();

        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(result));

        Assert.False(json.RootElement.GetProperty("metadata").TryGetProperty("component", out _));
    }

    [Fact]
    public void Layer_of_a_component_is_written_as_trivy_writes_it()
    {
        ImageLayer layer = new(new Digest("sha256:diff"), new Digest("sha256:layer"));
        SbomReport report = TestReports.SbomReport(
            components:
            [
                TestReports.Component("image"),
                TestReports.Component("openssl") with { LayerIndex = 0, },
            ]
        ) with { Layers = [layer,], };

        CycloneDxBom result = report.ToCycloneDx();

        Assert.Equal(["DiffID=sha256:diff",], Properties(result.Metadata!.Component!));
        Assert.Equal(["LayerDiffID=sha256:diff", "LayerDigest=sha256:layer",], Properties(result.Components[0]));
    }

    [Fact]
    public void Document_is_written_as_xml_and_json()
    {
        XNamespace ns = "http://cyclonedx.org/schema/bom/1.6";
        using StringWriter writer = new();
        new XmlSerializer(typeof(CycloneDxBom)).Serialize(writer, bom);
        XElement xml = XDocument.Parse(writer.ToString()).Root!;
        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(bom));

        Assert.Equal(ns + "bom", xml.Name);
        Assert.Equal(
            ["openssl", "zlib", "made-up",],
            xml.Element(ns + "components")!.Elements(ns + "component").Select(x => x.Element(ns + "name")!.Value)
        );
        Assert.Equal(3, json.RootElement.GetProperty("components").GetArrayLength());
        Assert.False(json.RootElement.GetProperty("components")[2].TryGetProperty("licenses", out _));
        // no empty package URL
        Assert.Equal(
            [true, true, false,],
            json.RootElement.GetProperty("components").EnumerateArray().Select(x => x.TryGetProperty("purl", out _))
        );
        Assert.Equal(2, xml.Descendants(ns + "purl").Count());
    }

    private static string[] Properties(CycloneDxComponent component) =>
        [.. component.Properties.Select(x => $"{x.Name}={x.Value}"),];
}