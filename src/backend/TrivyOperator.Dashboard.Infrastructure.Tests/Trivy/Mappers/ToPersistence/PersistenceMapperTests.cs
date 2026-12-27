using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToPersistence;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToPersistence;

// each value goes to its stored form, through the codec, and back; every field has a value of its own, so a field that
// is forgotten or swapped is found
public sealed class PersistenceMapperTests
{
    [Fact]
    public void Vulnerability_comes_back()
    {
        Vulnerability vulnerability = new(
            new VulnerabilityId("CVE-2026-0001"),
            new Package(
                new PackageName("openssl"),
                new PackageVersion("3.0.0"),
                new Purl("pkg:deb/debian/openssl@3.0.0"),
                new Target("debian 12")
            ),
            Severities.Critical,
            new VulnerabilityScore(9.8m),
            new Title("made-up title"),
            new ResourceUrl("https://example.com/1"),
            [new ResourceUrl("https://example.com/2"), new ResourceUrl("not an address"),],
            TestSnapshots.Day(1),
            TestSnapshots.Day(2),
            new PackageVersion("3.0.1")
        );

        Vulnerability back = Stored(vulnerability.ToPersistenceModel()).ToDomain();

        Assert.Equal(vulnerability.References, back.References);
        Assert.Equal(vulnerability, back with { References = vulnerability.References, });
    }

    [Fact]
    public void Missing_fix_is_still_missing()
    {
        Vulnerability vulnerability = TestReports.Vulnerability();

        Assert.False(Stored(vulnerability.ToPersistenceModel()).ToDomain().FixedVersion?.IsValid ?? false);
    }

    // the stored forms have no empty date
    [Fact]
    public void Missing_dates_are_still_missing()
    {
        Vulnerability vulnerability = TestReports.Vulnerability() with { Published = null, Modified = null, };

        Vulnerability back = Stored(vulnerability.ToPersistenceModel()).ToDomain();
        VulnerabilityDefinition definition = Stored(vulnerability.ToDefinition().ToPersistenceModel()).ToDomain();

        Assert.Equal((null, null), (back.Published, back.Modified));
        Assert.Equal((null, null), (definition.Published, definition.Modified));
    }

    [Fact]
    public void Shared_details_of_a_vulnerability_come_back()
    {
        VulnerabilityDefinition definition = new(
            new VulnerabilityId("CVE-2026-0001"),
            new Title("made-up title"),
            new ResourceUrl("https://example.com/1"),
            [new ResourceUrl("https://example.com/2"),],
            TestSnapshots.Day(1),
            TestSnapshots.Day(2)
        );
        PackageVulnerability package = new(
            new PackageVulnerabilityKey(definition.Id, new PackageKey("pkg:deb/debian/openssl?distro=debian-12")),
            Severities.Low,
            new VulnerabilityScore(3.1m),
            new PackageVersion("3.0.1")
        );

        VulnerabilityDefinition back = Stored(definition.ToPersistenceModel()).ToDomain();

        Assert.Equal(definition.References, back.References);
        Assert.Equal(definition, back with { References = definition.References, });
        Assert.Equal(package, Stored(package.ToPersistenceModel()).ToDomain());
    }

    [Fact]
    public void Secret_comes_back()
    {
        Secret secret = new(
            new Rule(new Category("GitHub"), new RuleId("github-pat"), Severities.Critical, new Title("A token")),
            new Match("token=****"),
            new Target("/app/settings")
        );

        Assert.Equal(secret, Stored(secret.ToPersistenceModel()).ToDomain());
    }

    [Fact]
    public void Check_comes_back()
    {
        Check check = new(
            new Category("Security"),
            new CheckId("KSV-0001"),
            new Description("made-up description"),
            new Remediation("made-up remediation"),
            Severities.Medium,
            new Title("made-up title")
        );

        Assert.Equal(check, Stored(check.ToPersistenceModel()).ToDomain());
    }

    [Fact]
    public void Compliance_control_comes_back()
    {
        ControlResult result = new(
            new Control(
                new ControlId("1.1"),
                new ControlName("made-up name"),
                new ControlDescription("made-up description"),
                Severities.High,
                [new ControlCheckId("AVD-KSV-0001"),],
                [new ControlCommandId("CMD-0001"),]
            ),
            new CheckResultTotalFail(3)
        );

        ControlResult back = Stored(result.ToPersistenceModel()).ToDomain();

        Assert.Equal(result.Control.Checks, back.Control.Checks);
        Assert.Equal(result.Control.Commands, back.Control.Commands);
        Assert.Equal(result.TotalFail, back.TotalFail);
        Assert.Equal(
            result.Control,
            back.Control with { Checks = result.Control.Checks, Commands = result.Control.Commands, }
        );
    }

    // the ids are not stored (they are long and random): a component is known by its position
    [Fact]
    public void Components_come_back_with_their_dependencies()
    {
        Component[] components =
        [
            TestReports.Component("image", dependsOn: ["one", "two",]),
            TestReports.Component(
                "one",
                "pkg:npm/one@1.0.0",
                [
                    License.FromIdOrName("MIT", null, new Uri("https://example.com/mit"))!,
                    License.FromIdOrName(null, "Made-up License", null)!,
                    License.FromExpression("MIT OR Apache-2.0")!,
                ],
                "two",
                "not in the list"
            ) with
            {
                Supplier = new Supplier("name", "mail@example.com", "123"),
                Properties = [new ComponentProperty("PkgType", "npm"),],
                LayerIndex = 1,
            },
            TestReports.Component("two"),
        ];
        Dictionary<ComponentId, int> positions = ComponentPersistenceMapper.ToIndexById(components);
        ComponentId[] ids = ComponentPersistenceMapper.CreateComponentIds("report", components.Length);

        Component[] back =
        [
            .. components.Select((x, i) => Stored(x.ToPersistenceModel(positions)).ToDomain(ids[i], ids)),
        ];

        Assert.Equal(ids, back.Select(x => x.Id));
        Assert.Equal([ids[1], ids[2],], back[0].DependsOnIds);
        Assert.Equal([ids[2],], back[1].DependsOnIds);
        Assert.Empty(back[2].DependsOnIds);
        Assert.Equal(components[1].Licenses, back[1].Licenses);
        Assert.Equal(components[1].Properties, back[1].Properties);
        Assert.Equal(
            components[1],
            back[1] with
            {
                Id = components[1].Id,
                Licenses = components[1].Licenses,
                Properties = components[1].Properties,
                DependsOnIds = components[1].DependsOnIds,
            }
        );
    }

    // the pages keep the ids while the report is decoded again and again
    [Fact]
    public void Component_ids_are_the_same_each_time_and_differ_between_reports()
    {
        ComponentId[] ids = ComponentPersistenceMapper.CreateComponentIds("one", 1000);

        Assert.Equal(1000, ids.Distinct().Count());
        Assert.Equal(ids, ComponentPersistenceMapper.CreateComponentIds("one", 1000));
        Assert.Empty(ids.Intersect(ComponentPersistenceMapper.CreateComponentIds("two", 1000)));
    }

    private static T Stored<T>(T model)
    {
        BrotliMemoryPackCacheEntityCodec codec = new();

        return codec.Decode<T>(codec.Encode(model));
    }
}