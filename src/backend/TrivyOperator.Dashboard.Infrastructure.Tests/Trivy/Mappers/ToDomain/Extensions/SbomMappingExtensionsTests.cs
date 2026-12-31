using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.SbomReports;
using TrivyOperator.Dashboard.Testing;
using k8s;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToDomain.Extensions;

public sealed class SbomMappingExtensionsTests
{
    private const string Root = "00000000-0000-0000-0000-00000000000a";
    private const string Debian = "00000000-0000-0000-0000-00000000000b";
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    // two layers; the package is of the second one, the operating system of none
    private const string Full = """
        "metadata": { "component": {
          "bom-ref": "00000000-0000-0000-0000-00000000000a", "type": "container", "name": "team/app",
          "properties": [
            { "name": "aquasecurity:trivy:DiffID", "value": "sha256:d1" },
            { "name": "aquasecurity:trivy:DiffID", "value": "sha256:d2" },
            { "name": "aquasecurity:trivy:ImageID", "value": "sha256:id" }
          ]
        } },
        "components": [
          { "bom-ref": "00000000-0000-0000-0000-00000000000b", "type": "operating-system", "name": "debian",
            "version": "12", "supplier": { "name": "Debian", "email": "mail@example.com" } },
          { "bom-ref": "pkg:npm/left@1.0.0", "type": "library", "name": "left", "version": "1.0.0",
            "purl": "pkg:npm/left@1.0.0",
            "licenses": [
              { "license": { "id": "MIT", "url": "https://example.com/mit" } },
              { "license": { "name": "Made-up License", "url": "not an address" } },
              { "expression": "MIT OR Apache-2.0" },
              { }
            ],
            "properties": [
              { "name": "aquasecurity:trivy:PkgType", "value": "npm" },
              { "name": "aquasecurity:trivy:LayerDiffID", "value": "sha256:d2" },
              { "name": "aquasecurity:trivy:LayerDigest", "value": "sha256:l2" },
              { "name": "other", "value": "kept" }
            ] },
          { "type": "library", "name": "without a reference" }
        ],
        "dependencies": [
          { "ref": "00000000-0000-0000-0000-00000000000a",
            "dependsOn": ["00000000-0000-0000-0000-00000000000b", "pkg:npm/left@1.0.0", "unknown",
              "00000000-0000-0000-0000-00000000000b"] },
          { "ref": "unknown", "dependsOn": ["00000000-0000-0000-0000-00000000000b"] },
          { "ref": "00000000-0000-0000-0000-00000000000b" }
        ]
        """;

    [Fact]
    public void Head_of_the_report_is_mapped()
    {
        SbomReport report = Map(Full);

        Assert.Equal(new Digest(Digest), report.ImageDigest);
        Assert.Equal(new Timestamp(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc)), report.LastSeenAt);
        Assert.Equal(new SbomSummary(3, 2), report.Summary);
        SbomMetadata metadata = report.SbomMetadata;
        Assert.Equal(("CycloneDX", "1.6", 1), (metadata.BomFormat, metadata.SpecVersion, metadata.Version));
        ReportImageOccurrence occurrence = Assert.Single(report.Occurrences);
        Assert.Equal(TestReports.Image(), occurrence.ImageMeta);
        Assert.Equal(("team-a", "app"), (occurrence.Metadata.NamespaceName.Value, occurrence.Container.Value));
    }

    // the moment of the report is 2026-01-15T12:00:00Z
    [Theory]
    [InlineData("{ \"timestamp\": \"2026-01-15T13:30:00+02:00\" }", "2026-01-15T11:30:00.0000000Z")]
    [InlineData("{ \"timestamp\": \"\" }", "2026-01-15T12:00:00.0000000Z")]
    [InlineData("{ }", "2026-01-15T12:00:00.0000000Z")]
    [InlineData("null", "2026-01-15T12:00:00.0000000Z")]
    public void Creation_date_is_the_one_of_the_sbom_or_of_the_report(string metadata, string expected)
    {
        string components = $"\"metadata\": {metadata}";

        Assert.Equal(expected, Map(components).SbomMetadata.GeneratedAt.ToString());
        Assert.Equal(
            expected,
            Read<ClusterSbomReportCr>(components).ToClusterSbom(null).SbomMetadata.GeneratedAt.ToString()
        );
    }

    [Fact]
    public void Dependencies_point_to_known_components()
    {
        SbomReport report = Map(Full);

        Component root = report.Components.Single(x => x.Name.Value == "team/app");
        Component debian = report.Components.Single(x => x.Name.Value == "debian");
        Component left = report.Components.Single(x => x.Name.Value == "left");
        Assert.Equal(3, report.Components.Count);
        Assert.Equal((new ComponentId(Root), new ComponentId(Debian)), (report.RootNodeBomRef, debian.Id));
        Assert.Equal(root.Id, report.RootNodeBomRef);
        Assert.Equal([debian.Id, left.Id,], root.DependsOnIds);
        Assert.Empty(debian.DependsOnIds);
        Assert.Empty(left.DependsOnIds);
    }

    [Fact]
    public void Component_has_its_values()
    {
        SbomReport report = Map(Full);

        Component debian = report.Components.Single(x => x.Name.Value == "debian");
        Component left = report.Components.Single(x => x.Name.Value == "left");
        Assert.Null(debian.Purl);
        Assert.Equal(new Supplier("Debian", "mail@example.com", null), debian.Supplier);
        Assert.Equal("operating-system", debian.Type.Value);
        Assert.Equal(new Purl("pkg:npm/left@1.0.0"), left.Purl);
        Assert.Null(left.Supplier);
        Assert.Equal(
            [
                License.FromIdOrName("MIT", null, new Uri("https://example.com/mit"))!,
                License.FromIdOrName(null, "Made-up License", null)!,
                License.FromExpression("MIT OR Apache-2.0")!,
            ],
            left.Licenses
        );
    }

    // the layers are in one table, so their long digests are not repeated in every component
    [Fact]
    public void Layers_move_out_of_the_properties()
    {
        SbomReport report = Map(Full);

        Component root = report.Components.Single(x => x.Id == report.RootNodeBomRef);
        Component left = report.Components.Single(x => x.Name.Value == "left");
        Assert.Equal(
            [
                new ImageLayer(new Digest("sha256:d1"), new Digest(null)),
                new ImageLayer(new Digest("sha256:d2"), new Digest("sha256:l2")),
            ],
            report.Layers
        );
        Assert.Equal(1, left.LayerIndex);
        Assert.Null(root.LayerIndex);
        Assert.Null(report.Components.Single(x => x.Name.Value == "debian").LayerIndex);
        Assert.Equal([new ComponentProperty("ImageID", "sha256:id"),], root.Properties);
        Assert.Equal(
            [new ComponentProperty("PkgType", "npm"), new ComponentProperty("other", "kept"),],
            left.Properties
        );
    }

    [Fact]
    public void Layer_that_the_image_does_not_list_is_added()
    {
        SbomReport report = Map(
            """
            "components": [
              { "bom-ref": "one", "name": "one", "properties": [
                { "name": "aquasecurity:trivy:LayerDiffID", "value": "sha256:d9" } ] },
              { "bom-ref": "two", "name": "two", "properties": [
                { "name": "aquasecurity:trivy:LayerDiffID", "value": "sha256:d9" },
                { "name": "aquasecurity:trivy:LayerDigest", "value": "sha256:l9" } ] },
              { "bom-ref": "three", "name": "three", "properties": [
                { "name": "aquasecurity:trivy:LayerDigest", "value": "sha256:l9" } ] }
            ]
            """
        );

        Assert.Equal([new ImageLayer(new Digest("sha256:d9"), new Digest("sha256:l9")),], report.Layers);
        Assert.Equal([0, 0, null,], report.Components.Select(x => x.LayerIndex));
        // without the layer there is nothing to point to, so the value is not lost
        Assert.Equal([new ComponentProperty("LayerDigest", "sha256:l9"),], report.Components[2].Properties);
    }

    [Theory]
    [InlineData("\"components\": []")]
    [InlineData("\"serialNumber\": \"made-up\"")]
    [InlineData("\"components\": null, \"dependencies\": null, \"metadata\": null")]
    public void Empty_sbom_is_no_error(string components)
    {
        SbomReport report = Map(components);

        Assert.Empty(report.Components);
        Assert.Empty(report.Layers);
        Assert.Equal(new ComponentId(), report.RootNodeBomRef);
    }

    // the image is already known from another workload: both workloads stay, the newest scan gives the components
    [Theory]
    [InlineData(-1, 3)]
    [InlineData(1, 1)]
    public void Newest_scan_of_an_image_wins(int knownDay, int components)
    {
        SbomReport known = TestReports.SbomReport(
            new Digest(Digest),
            lastSeenAt: TestSnapshots.Day(knownDay),
            components: TestReports.Component("known")
        );

        SbomReport merged = Read<SbomReportCr>(Full).ToSbom(known);

        Assert.Equal(components, merged.Components.Count);
        Assert.Equal(2, merged.Occurrences.Count);
        Assert.Equal(TestSnapshots.Day(Math.Max(0, knownDay)), merged.LastSeenAt);
        Assert.Equal(knownDay < 0 ? 2 : 0, merged.Layers.Count);
    }

    [Fact]
    public void Sbom_of_another_image_is_not_merged()
    {
        SbomReport other = TestReports.SbomReport(
            new Digest($"sha256:{new string('b', 64)}"),
            lastSeenAt: TestSnapshots.Day(1)
        );

        SbomReport report = Read<SbomReportCr>(Full).ToSbom(other);

        Assert.Equal(new Digest(Digest), report.ImageDigest);
        Assert.Single(report.Occurrences);
        Assert.Equal(3, report.Components.Count);
    }

    // a node: there is only one of each, so the newest scan replaces the other
    [Fact]
    public void Cluster_sbom_keeps_the_newest_components()
    {
        ClusterSbomReport report = Read<ClusterSbomReportCr>(Full).ToClusterSbom(null);
        Assert.Equal(3, report.Components.Count);
        Assert.Equal(new ComponentId(Root), report.RootNodeBomRef);

        ClusterSbomReport newer = report with
        {
            LastSeenAt = TestSnapshots.Day(1), Components = [TestReports.Component("newer"),],
        };
        ClusterSbomReport older = newer with { LastSeenAt = TestSnapshots.Day(-1), };

        ClusterSbomReport kept = Read<ClusterSbomReportCr>(Full).ToClusterSbom(newer);
        Assert.Equal("newer", Assert.Single(kept.Components).Name.Value);
        Assert.Equal(TestSnapshots.Day(1), kept.LastSeenAt);
        Assert.Equal(3, Read<ClusterSbomReportCr>(Full).ToClusterSbom(older).Components.Count);
    }

    private static SbomReport Map(string components) => Read<SbomReportCr>(components).ToSbom(null);

    // the shape of a real report, with made-up values
    private static TCr Read<TCr>(string components) => KubernetesJson.Deserialize<TCr>(
        $$"""
        {
          "metadata": {
            "name": "replicaset-app", "namespace": "team-a", "uid": "00000000-0000-0000-0000-000000000001",
            "creationTimestamp": "2026-01-14T08:00:00Z", "labels": { "trivy-operator.container.name": "app" }
          },
          "report": {
            "updateTimestamp": "2026-01-15T12:00:00Z",
            "artifact": { "repository": "team/app", "tag": "1.0.0", "digest": "{{Digest}}" },
            "registry": { "server": "registry.example.com" },
            "scanner": { "name": "Trivy", "vendor": "Aqua Security", "version": "0.70.0" },
            "summary": { "componentsCount": 3, "dependenciesCount": 2 },
            "components": { "bomFormat": "CycloneDX", "specVersion": "1.6", "version": 1, {{components}} }
          }
        }
        """
    );
}