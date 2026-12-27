using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class RegistryPatternListTests
{
    [Theory]
    [InlineData("registry.example.com", "registry.example.com")]
    [InlineData("Registry.Example.COM", "registry.example.com")]
    [InlineData("other.io, registry.example.com", "registry.example.com")]
    // without a port, the pattern stands for every port
    [InlineData("registry.example.com", "registry.example.com:5000")]
    [InlineData("registry.example.com:5000", "registry.example.com:5000")]
    [InlineData("*.example.com", "registry.example.com")]
    [InlineData("*.example.com", "a.b.example.com:5000")]
    [InlineData("*.example.com:5000", "registry.example.com:5000")]
    // the addresses of Docker Hub are one registry, on both sides
    [InlineData("docker.io", "index.docker.io")]
    [InlineData("docker.io", "registry-1.docker.io")]
    [InlineData("docker.io", "registry-1.docker.io:443")]
    [InlineData("docker.io", "registry.hub.docker.com")]
    [InlineData("index.docker.io", "docker.io")]
    [InlineData("registry-1.docker.io:443", "docker.io")]
    [InlineData("*.docker.io", "docker.io")]
    [InlineData("*.docker.com", "registry.hub.docker.com")]
    public void Matching_registry(string patterns, string registry) =>
        Assert.True(RegistryPatternList.Parse(patterns).Matches(new ImageRegistry(registry)));

    [Theory]
    // the wildcard needs the dot: a look-alike domain is not a subdomain
    [InlineData("*.example.com", "evil-example.com")]
    [InlineData("*.example.com", "example.com")]
    [InlineData("*.example.com", "example.com.evil.io")]
    [InlineData("example.com", "registry.example.com")]
    [InlineData("example.com", "example.com.evil.io")]
    [InlineData("registry.example.com:5000", "registry.example.com")]
    [InlineData("registry.example.com:5000", "registry.example.com:5001")]
    [InlineData("*.example.com:5000", "registry.example.com")]
    [InlineData("*.example.com:5000", "registry.example.com:5001")]
    [InlineData("*.example.com", "docker.io")]
    public void Other_registry(string patterns, string registry) =>
        Assert.False(RegistryPatternList.Parse(patterns).Matches(new ImageRegistry(registry)));

    // it would match nothing, and nobody would notice
    [Theory]
    [InlineData("https://docker.io")]
    [InlineData("docker.io/library")]
    [InlineData("registry.*.com")]
    [InlineData("*")]
    [InlineData("*example.com")]
    [InlineData("registry.example.com:port")]
    [InlineData("good.example.com, bad example.com")]
    public void Invalid_pattern_is_refused(string patterns)
    {
        Assert.False(RegistryPatternList.TryParse(patterns, out _, out string? error));
        Assert.Contains("is not a registry pattern", error);
        Assert.Throws<FormatException>(() => RegistryPatternList.Parse(patterns));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void Empty_list_matches_nothing(string? patterns)
    {
        RegistryPatternList list = RegistryPatternList.Parse(patterns);

        Assert.True(list.IsEmpty);
        Assert.False(list.Matches(new ImageRegistry("registry.example.com")));
    }
}