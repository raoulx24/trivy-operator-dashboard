using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class DigestTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Missing_digest_is_not_valid(string? value)
    {
        Digest digest = new(value);

        Assert.False(digest.IsValid);
        Assert.False(digest.IsStandIn);
        Assert.Equal("n/a", digest.Value);
    }

    [Fact]
    public void All_missing_digests_are_equal() =>
        Assert.Single(new HashSet<Digest> { default, new(), new(null), new(" "), new("N/A"), });

    [Fact]
    public void Real_digest_is_valid()
    {
        Digest digest = new(" SHA256:ABC ");

        Assert.True(digest.IsValid);
        Assert.False(digest.IsStandIn);
        Assert.Equal("sha256:abc", digest.Value);
    }

    [Fact]
    public void Stand_in_is_not_a_valid_digest()
    {
        Digest standIn = Digest.StandInFor(TestReports.Image());

        Assert.True(standIn.IsStandIn);
        Assert.False(standIn.IsValid);
    }

    [Fact]
    public void Stand_in_is_the_same_for_the_same_image() => Assert.Equal(
        Digest.StandInFor(TestReports.Image()),
        Digest.StandInFor(TestReports.Image())
    );

    // tags are case sensitive, unlike the registry and the repository
    [Theory]
    [InlineData("other.example.com", "team/app", "rc")]
    [InlineData("registry.example.com", "team/other", "rc")]
    [InlineData("registry.example.com", "team/app", "rc2")]
    [InlineData("registry.example.com", "team/app", "RC")]
    public void Stand_ins_of_different_images_differ(string registry, string repository, string tag) =>
        Assert.NotEqual(
            Digest.StandInFor(TestReports.Image("team/app", "rc")),
            Digest.StandInFor(TestReports.Image(repository, tag, registry))
        );

    // the value travels as text: in the API, in URLs and back
    [Fact]
    public void Stand_in_survives_a_round_trip_as_text()
    {
        Digest standIn = Digest.StandInFor(TestReports.Image(tag: "RC"));

        Digest parsed = new(standIn.Value);

        Assert.Equal(standIn, parsed);
        Assert.True(parsed.IsStandIn);
    }
}