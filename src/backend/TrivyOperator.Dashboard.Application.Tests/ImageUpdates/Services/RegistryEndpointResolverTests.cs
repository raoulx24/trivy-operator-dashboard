using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Application.ImageUpdates.Services;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Tests.ImageUpdates.Services;

// a mapping is written as "source -> target"
public sealed class RegistryEndpointResolverTests
{
    private readonly IOptionsMonitor<ImageUpdatesOptions> options =
        Substitute.For<IOptionsMonitor<ImageUpdatesOptions>>();

    private readonly RegistryEndpointResolver resolver;

    public RegistryEndpointResolverTests()
    {
        resolver = new RegistryEndpointResolver(options, NullLogger<RegistryEndpointResolver>.Instance);
        options.CurrentValue.Returns(new ImageUpdatesOptions());
    }

    [Theory]
    [InlineData("registry.example.com/team/app", "registry.example.com", "registry.example.com")]
    // the name of the registry is not the address of its API
    [InlineData("docker.io/library/nginx", "docker.io", "registry-1.docker.io")]
    public void Image_without_a_mapping_is_asked_at_its_registry(string image, string registry, string apiHost)
    {
        RegistryEndpoint endpoint = Resolve(image);

        Assert.Equal((registry, apiHost, false), (endpoint.Registry, endpoint.ApiHost, endpoint.IsRepositoryMapped));
        Assert.Equal(image, endpoint.ToString());
    }

    [Theory]
    [InlineData("mirror.example.com -> quay.io", "quay.io/team/app")]
    [InlineData("mirror.example.com -> quay.io/", "quay.io/team/app")]
    // a proxy cache that keeps each upstream under its own path
    [InlineData("mirror.example.com -> cache.example.com/quay", "cache.example.com/quay/team/app")]
    [InlineData(" MIRROR.example.com -> index.docker.io", "docker.io/team/app")]
    [InlineData("mirror.example.com -> registry-1.docker.io/copies", "docker.io/copies/team/app")]
    [InlineData("other.example.com -> quay.io", "mirror.example.com/team/app")]
    [InlineData("mirror.example.com -> ", "mirror.example.com/team/app")]
    public void Registry_mapping_changes_the_registry(string mapping, string expected)
    {
        string[] parts = mapping.Split("->");
        options.CurrentValue.Returns(new ImageUpdatesOptions { RegistryMappings = { [parts[0]] = parts[1], }, });

        RegistryEndpoint endpoint = Resolve("mirror.example.com/team/app");

        Assert.Equal(expected, endpoint.ToString());
        Assert.False(endpoint.IsRepositoryMapped);
    }

    [Theory]
    [InlineData("mirror.example.com/quay/** -> quay.io/{1}", "mirror.example.com/quay/a/b", "quay.io/a/b")]
    [InlineData("mirror.example.com/*/copies/* -> quay.io/{2}/{1}", "mirror.example.com/a/copies/b", "quay.io/b/a")]
    [InlineData("mirror.example.com/nginx -> docker.io/nginx", "mirror.example.com/nginx", "docker.io/library/nginx")]
    [InlineData("docker.io/nginx -> quay.io/copy", "docker.io/library/nginx", "quay.io/copy")]
    // the image is read as one of docker.io, so the source must be too
    [InlineData("registry-1.docker.io/a/* -> quay.io/{1}", "docker.io/a/b", "quay.io/b")]
    // * is exactly one segment, ** at least one
    [InlineData("mirror.example.com/quay/* -> quay.io/{1}", "mirror.example.com/quay/a/b", null)]
    [InlineData("mirror.example.com/quay/** -> quay.io/{1}", "mirror.example.com/quay", null)]
    [InlineData("mirror.example.com/quay -> quay.io/a", "mirror.example.com/quay/a", null)]
    [InlineData("mirror.example.com/quay/** -> quay.io/{1}", "other.example.com/quay/a", null)]
    public void Repository_mapping_changes_the_registry_and_the_path(string mapping, string image, string? expected)
    {
        UseRepositoryMappings(mapping);

        RegistryEndpoint endpoint = Resolve(image);

        Assert.Equal((expected ?? image, expected is not null), (endpoint.ToString(), endpoint.IsRepositoryMapped));
    }

    [Theory]
    [InlineData("mirror.example.com/a/b", "quay.io/exact")]
    [InlineData("mirror.example.com/x/b", "quay.io/one/x")]
    [InlineData("mirror.example.com/a/c/d", "quay.io/rest/c/d")]
    [InlineData("mirror.example.com/x/y", "quay.io/any/x/y")]
    public void Most_specific_mapping_wins(string image, string expected)
    {
        UseRepositoryMappings(
            "mirror.example.com/** -> quay.io/any/{1}",
            "mirror.example.com/a/** -> quay.io/rest/{1}",
            "mirror.example.com/*/b -> quay.io/one/{1}",
            "mirror.example.com/a/b -> quay.io/exact"
        );

        Assert.Equal(expected, Resolve(image).ToString());
    }

    // as many literal segments, but * is exactly one segment
    [Theory]
    [InlineData("mirror.example.com/a/b", "quay.io/one/b")]
    [InlineData("mirror.example.com/a/b/c", "quay.io/rest/b/c")]
    public void One_segment_is_more_specific_than_the_rest(string image, string expected)
    {
        UseRepositoryMappings(
            "mirror.example.com/a/** -> quay.io/rest/{1}",
            "mirror.example.com/a/* -> quay.io/one/{1}"
        );

        Assert.Equal(expected, Resolve(image).ToString());
    }

    [Theory]
    [InlineData("mirror.example.com -> quay.io/a")]
    [InlineData("mirror.example.com/** -> quay.io")]
    [InlineData("mirror.example.com/**/b -> quay.io/{1}")]
    [InlineData("mirror.example.com/te* -> quay.io/a")]
    [InlineData("*.example.com/team/app -> quay.io/a")]
    [InlineData("mirror.example.com/** -> quay.io/**")]
    [InlineData("mirror.example.com/** -> quay.io/{2}")]
    [InlineData("mirror.example.com/** -> quay.io/{0}")]
    public void Invalid_mapping_is_ignored_and_the_others_work(string invalid)
    {
        UseRepositoryMappings(invalid, "mirror.example.com/team/* -> quay.io/valid/{1}");

        Assert.Equal("quay.io/valid/app", Resolve("mirror.example.com/team/app").ToString());
        Assert.Equal("mirror.example.com/other/app", Resolve("mirror.example.com/other/app").ToString());
    }

    [Fact]
    public void Repository_mapping_is_used_before_the_registry_mapping()
    {
        options.CurrentValue.Returns(
            new ImageUpdatesOptions
            {
                RegistryMappings = { ["mirror.example.com"] = "quay.io", },
                RepositoryMappings =
                {
                    ["one"] = new RepositoryMappingOptions
                    {
                        Source = "mirror.example.com/team/app",
                        Target = "ghcr.io/team/app",
                    },
                },
            }
        );

        Assert.Equal("ghcr.io/team/app", Resolve("mirror.example.com/team/app").ToString());
        Assert.Equal("quay.io/team/other", Resolve("mirror.example.com/team/other").ToString());
    }

    // the file can change while the app runs; the data of the old registries is dropped when the fingerprint changes
    [Fact]
    public void Changed_mappings_are_used_at_once_and_change_the_fingerprint()
    {
        UseRepositoryMappings("mirror.example.com/** -> quay.io/{1}");
        string before = resolver.MappingsFingerprint;
        UseRepositoryMappings("mirror.example.com/** -> quay.io/{1}");
        Assert.Equal(before, resolver.MappingsFingerprint);

        UseRepositoryMappings("mirror.example.com/** -> ghcr.io/{1}");

        Assert.NotEqual(before, resolver.MappingsFingerprint);
        Assert.Equal("ghcr.io/team/app", Resolve("mirror.example.com/team/app").ToString());
    }

    private void UseRepositoryMappings(params string[] mappings) => options.CurrentValue.Returns(
        new ImageUpdatesOptions
        {
            RepositoryMappings = mappings.Select((x, i) => (Name: $"mapping{i}", Parts: x.Split(" -> ")))
                .ToDictionary(
                    x => x.Name,
                    x => new RepositoryMappingOptions { Source = x.Parts[0], Target = x.Parts[1], }
                ),
        }
    );

    private RegistryEndpoint Resolve(string image)
    {
        int slash = image.IndexOf('/');

        return resolver.Resolve(
            new ImageRepositoryKey(new ImageRegistry(image[..slash]), new ImageRepository(image[(slash + 1)..]))
        );
    }
}