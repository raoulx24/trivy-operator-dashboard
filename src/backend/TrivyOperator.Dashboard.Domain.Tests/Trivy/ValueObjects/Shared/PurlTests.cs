using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class PurlTests
{
    [Theory]
    [InlineData("pkg:nuget/Newtonsoft.Json@13.0.3", "nuget", null, "Newtonsoft.Json", "13.0.3")]
    [InlineData("pkg:deb/debian/openssl@3.0.0-1", "deb", "debian", "openssl", "3.0.0-1")]
    [InlineData("pkg:golang/example.com/team/lib@v1.2.3", "golang", "example.com/team", "lib", "v1.2.3")]
    [InlineData("pkg:npm/%40scope/name@1.0.0", "npm", "@scope", "name", "1.0.0")]
    [InlineData("pkg:deb/debian/libstdc%2B%2B6@1%3A12.2", "deb", "debian", "libstdc++6", "1:12.2")]
    [InlineData("pkg:nuget/Newtonsoft.Json", "nuget", null, "Newtonsoft.Json", null)]
    [InlineData("PKG:NuGet/Name@1", "nuget", null, "Name", "1")]
    public void Parts_are_read_and_decoded(string value, string type, string? @namespace, string name, string? version)
    {
        Purl purl = new(value);

        Assert.True(purl.IsValid);
        Assert.Equal(type, purl.Type);
        Assert.Equal(@namespace, purl.Namespace);
        Assert.Equal(name, purl.Name);
        Assert.Equal(version, purl.Version);
    }

    [Fact]
    public void Qualifiers_and_subpath_are_not_part_of_the_version()
    {
        Purl purl = new("pkg:deb/debian/openssl@3.0.0?ARCH=amd64&distro=debian%2D12&empty=&novalue#src/lib/");

        Assert.Equal("3.0.0", purl.Version);
        Assert.Equal("amd64", purl.Arch);
        Assert.Equal("debian-12", purl.Distro);
        Assert.Equal("src/lib", purl.Subpath);
        // the ones without a value are left out
        Assert.Equal(["arch", "distro",], purl.Qualifiers.Keys.Order());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    // text that is not a purl is kept as it came, but has no parts
    [InlineData("openssl 3.0.0", true)]
    [InlineData("pkg:", true)]
    [InlineData("pkg:nuget", true)]
    public void Text_that_is_not_a_purl_has_no_parts(string? value, bool isValid)
    {
        Purl purl = new(value);

        Assert.Equal(isValid, purl.IsValid);
        Assert.Null(purl.Type);
        Assert.Null(purl.Name);
        Assert.Null(purl.Version);
        Assert.Empty(purl.Qualifiers);
    }

    [Fact]
    public void Missing_purls_are_equal()
    {
        Assert.Equal(new Purl(), new Purl(null));
        Assert.Equal(new Purl(null), new Purl("  "));
    }
}