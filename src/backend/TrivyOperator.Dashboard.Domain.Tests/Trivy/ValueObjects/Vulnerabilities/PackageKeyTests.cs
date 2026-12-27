using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Vulnerabilities;

public sealed class PackageKeyTests
{
    [Theory]
    [InlineData(
        "pkg:deb/debian/openssl@3.0.0?arch=amd64&distro=debian-12.11",
        "pkg:deb/debian/openssl?distro=debian-12.11"
    )]
    [InlineData("pkg:nuget/Example@1.0.0", "pkg:nuget/Example")]
    public void Key_has_the_distro_but_not_the_version_or_the_architecture(string purl, string expected)
    {
        Assert.Equal(expected, PackageKey.From(Package("anything", purl)).Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a purl")]
    public void Without_a_usable_purl_the_name_and_target_are_the_key(string? purl)
    {
        Assert.Null(PackageKey.FromPurl(new Purl(purl)));
        Assert.Equal("openssl|debian", PackageKey.From(Package("openssl", purl)).Value);
    }

    // a base image moved to the next point release: the same package
    [Fact]
    public void Without_distro_two_point_releases_are_the_same_package()
    {
        PackageKey older = PackageKey.From(Package("openssl", "pkg:deb/debian/openssl@3.0.0?distro=debian-12.11"));
        PackageKey newer = PackageKey.From(Package("openssl", "pkg:deb/debian/openssl@3.0.1?distro=debian-12.13"));

        Assert.NotEqual(older, newer);
        Assert.Equal(older.WithoutDistro(), newer.WithoutDistro());
        Assert.Equal(new PackageKey("a|b"), new PackageKey("a|b").WithoutDistro());
    }

    private static Package Package(string name, string? purl) =>
        new(new PackageName(name), new PackageVersion("3.0.0"), new Purl(purl), new Target("debian"));
}