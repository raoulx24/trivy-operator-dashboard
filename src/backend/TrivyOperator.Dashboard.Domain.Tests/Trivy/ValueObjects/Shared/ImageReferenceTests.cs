using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class ImageReferenceTests
{
    private const string Hex = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    // the result is what goes into the pod spec of a scan
    [Theory]
    [InlineData("nginx", "docker.io/library/nginx:latest")]
    [InlineData("nginx:1.27", "docker.io/library/nginx:1.27")]
    [InlineData("  nginx  ", "docker.io/library/nginx:latest")]
    [InlineData("grafana/grafana:11", "docker.io/grafana/grafana:11")]
    [InlineData("index.docker.io/library/nginx:1", "docker.io/library/nginx:1")]
    [InlineData("registry-1.docker.io/nginx:1", "docker.io/library/nginx:1")]
    [InlineData("Registry-1.docker.io:443/library/nginx:1", "docker.io/library/nginx:1")]
    [InlineData("registry.hub.docker.com/library/nginx:1", "docker.io/library/nginx:1")]
    [InlineData("docker.io/nginx", "docker.io/library/nginx:latest")]
    [InlineData("registry.example.com/team/app:1.0", "registry.example.com/team/app:1.0")]
    [InlineData("REGISTRY.example.com/app:RC", "registry.example.com/app:RC")]
    // the ':' of a port is not a tag
    [InlineData("registry.example.com:5000/app", "registry.example.com:5000/app:latest")]
    [InlineData("localhost/app:1", "localhost/app:1")]
    [InlineData("nginx@sha256:" + Hex, "docker.io/library/nginx@sha256:" + Hex)]
    [InlineData("nginx:1.27@sha256:" + Hex, "docker.io/library/nginx:1.27@sha256:" + Hex)]
    public void Valid_reference_is_normalized(string input, string expected)
    {
        Assert.True(ImageReference.TryParse(input, out ImageReference? reference, out _));
        Assert.Equal(expected, reference.FullName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("nginx latest")]
    [InlineData("nginx:")]
    [InlineData("nginx:-tag")]
    [InlineData("Team/App")]
    [InlineData("team//app")]
    [InlineData("nginx@")]
    [InlineData("nginx@sha256:abc")]
    [InlineData("https://registry.example.com/app")]
    [InlineData("-registry.example.com/app")]
    // the stand-in id of an image without a digest names no build: without this, "latest" would be used silently
    [InlineData("nginx@no-digest:" + Hex)]
    public void Invalid_reference_is_refused(string? input)
    {
        Assert.False(ImageReference.TryParse(input, out ImageReference? reference, out string? error));
        Assert.Null(reference);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Too_long_reference_is_refused() =>
        Assert.False(ImageReference.TryParse(new string('a', 1025), out _, out _));

    // the registry of a report is taken as it is, also when it does not look like a host
    [Fact]
    public void Image_of_a_report_is_normalized()
    {
        Assert.True(
            ImageReference.TryFromImageMeta(
                TestReports.Image("nginx", "1.27", "index.docker.io"),
                TestReports.ImageDigest,
                out ImageReference? reference,
                out _
            )
        );
        Assert.Equal($"docker.io/library/nginx:1.27@{TestReports.ImageDigest}", reference.FullName);
    }

    [Theory]
    [InlineData("", "team/app", "1.0")]
    [InlineData("registry.example.com", "", "1.0")]
    [InlineData("registry.example.com", "team/app", "")]
    public void Image_of_a_report_with_a_missing_part_is_refused(string registry, string repository, string tag) =>
        Assert.False(
            ImageReference.TryFromImageMeta(
                TestReports.Image(repository, tag, registry),
                new Digest(null),
                out _,
                out _
            )
        );
}