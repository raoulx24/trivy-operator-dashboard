using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Infrastructure.ScanOnDemand.Kubernetes;
using k8s.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Kubernetes;

public sealed class ScanPodTemplateProviderTests : IDisposable
{
    private const string Valid = """
        apiVersion: v1
        kind: Pod
        metadata:
          labels:
            team: team-a
        spec:
          nodeSelector:
            disk: fast
          containers:
          - name: target
            image: registry.example.com/team/app:1.0
        """;

    private readonly string file = Path.GetTempFileName();

    public void Dispose() => File.Delete(file);

    [Fact]
    public void Template_is_optional()
    {
        ScanPodTemplateProvider provider = Create(" ");

        Assert.True(provider.TryLoad(out IReadOnlyList<string> errors));
        Assert.Empty(errors);
        Assert.Null(provider.CreateBase());
    }

    // the pods are changed after it, and one scan must not change the pod of the next one
    [Fact]
    public void Each_pod_starts_from_its_own_copy()
    {
        ScanPodTemplateProvider provider = Create(Valid, true);

        V1Pod first = provider.CreateBase()!;
        first.Metadata.Labels["team"] = "changed";
        first.Spec.Containers.Clear();
        V1Pod second = provider.CreateBase()!;

        Assert.Equal("team-a", second.Metadata.Labels["team"]);
        Assert.Equal("fast", second.Spec.NodeSelector["disk"]);
        Assert.Equal("target", Assert.Single(second.Spec.Containers).Name);
    }

    [Fact]
    public void Template_is_read_once()
    {
        ScanPodTemplateProvider provider = Create(Valid, true);
        Assert.True(provider.TryLoad(out _));

        File.WriteAllText(file, "kind: Secret");

        Assert.NotNull(provider.CreateBase());
    }

    // another container would be scanned too, another init container would run
    [Theory]
    [InlineData("kind: Deployment\nspec: {}", "kind Pod")]
    [InlineData("kind: Pod\nspec:\n  containers: [ { name: a }, { name: b } ]", "at most one container")]
    [InlineData("kind: Pod\nspec:\n  initContainers: [ { name: a }, { name: b } ]", "at most one init container")]
    [InlineData("kind: Pod\nspec: [", "could not be read")]
    [InlineData("", "the file is empty")]
    [InlineData("# only a comment", "the file is empty")]
    public void Wrong_template_is_refused_with_the_reason(string yaml, string expected)
    {
        ScanPodTemplateProvider provider = Create(yaml, true);

        Assert.False(provider.TryLoad(out IReadOnlyList<string> errors));
        Assert.Contains(expected, Assert.Single(errors));
        Assert.Contains(expected, Assert.Throws<InvalidOperationException>(provider.CreateBase).Message);
    }

    [Fact]
    public void Missing_file_is_refused()
    {
        ScanPodTemplateProvider provider = Create(file + ".missing");

        Assert.False(provider.TryLoad(out IReadOnlyList<string> errors));
        Assert.Contains("could not be read", Assert.Single(errors));
    }

    private ScanPodTemplateProvider Create(string value, bool isContent = false)
    {
        if (isContent)
        {
            File.WriteAllText(file, value);
        }

        return new ScanPodTemplateProvider(
            Options.Create(new ScanOnDemandOptions { PodTemplateFile = isContent ? file : value, }),
            NullLogger<ScanPodTemplateProvider>.Instance
        );
    }
}