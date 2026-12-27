using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Mappers;

public sealed class TrivyReportMappingsTests
{
    // the compare pairs the rows of two SBOMs by the match key
    [Theory]
    [InlineData("pkg:npm/lodash@4.17.20", "pkg:npm/lodash@4.17.21")]
    [InlineData("pkg:npm/%40angular/core@21.0.0", "pkg:npm/%40angular/core@22.0.0")]
    [InlineData(
        "pkg:deb/debian/libssl3@3.0.15?arch=amd64&distro=debian-12.11",
        "pkg:deb/debian/libssl3@3.0.17?arch=amd64&distro=debian-12.13"
    )]
    public void Versions_of_a_package_have_the_same_match_key_but_not_the_same_id(string first, string second)
    {
        SbomReportDetailDto x = ToDto("name", "1", first);
        SbomReportDetailDto y = ToDto("name", "2", second);

        Assert.Equal(x.MatchKey, y.MatchKey);
        Assert.NotEqual(x.Id, y.Id);
    }

    [Theory]
    [InlineData("pkg:npm/core@1.0", "pkg:npm/%40angular/core@1.0")]
    [InlineData("pkg:npm/redis@1.0", "pkg:gem/redis@1.0")]
    public void Different_packages_with_the_same_name_have_different_match_keys(string first, string second) =>
        Assert.NotEqual(ToDto("name", "1.0", first).MatchKey, ToDto("name", "1.0", second).MatchKey);

    [Theory]
    [InlineData(null)]
    [InlineData("not a purl")]
    public void Component_without_a_usable_purl_is_matched_by_its_name(string? purl)
    {
        Assert.Equal(ToDto("app/go.mod", "1", purl).MatchKey, ToDto("app/go.mod", "2", purl).MatchKey);
        Assert.NotEqual(ToDto("app/go.mod", "1", purl).MatchKey, ToDto("other/go.mod", "1", purl).MatchKey);
    }

    private static SbomReportDetailDto ToDto(string name, string version, string? purl) =>
        new Component(
            new ComponentId("ref"),
            new ComponentName(name),
            new ComponentVersion(version),
            default,
            purl is null ? null : new Purl(purl),
            null,
            [],
            [],
            [],
            null
        ).ToDto(null, [], false);
}
