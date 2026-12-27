using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Namespaces;
using TrivyOperator.Dashboard.Application.Kubernetes.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.Kubernetes.Namespaces;

// the policy (NamespacePolicy) is tested through its provider, from the settings as they are written
public sealed class NamespacePolicyProviderTests
{
    [Theory]
    // no list: every namespace
    [InlineData("", "", "team-a", true)]
    [InlineData("", "team-b", "team-a", true)]
    [InlineData("", "team-b", "team-b", false)]
    // a list: only its namespaces
    [InlineData("team-a", "", "team-a", true)]
    [InlineData("team-a", "", "team-b", false)]
    [InlineData("team-a", "", "team-a-other", false)]
    [InlineData(" Team-A , team-c ", "", "team-a", true)]
    // in both lists: excluded
    [InlineData("team-a,team-b", "team-b", "team-b", false)]
    public void Namespace_is_allowed(string included, string excluded, string name, bool isAllowed) =>
        Assert.Equal(isAllowed, Policy(included, excluded).IsAllowed(new NamespaceName(name)));

    [Fact]
    public void Cluster_scoped_resources_are_always_allowed() =>
        Assert.True(Policy("team-a", "team-b").IsAllowed(new NamespaceName()));

    [Fact]
    public void Without_a_list_the_whole_cluster_is_watched_minus_the_excluded_ones()
    {
        NamespacePolicy policy = Policy(string.Empty, "team-b,team-a");

        Assert.Equal(WatchMode.ClusterWide, policy.Mode);
        Assert.Empty(policy.WatchedNamespaces);
        Assert.Equal("metadata.namespace!=team-a,metadata.namespace!=team-b", policy.ExcludedFieldSelector);
        Assert.Null(Policy(string.Empty, string.Empty).ExcludedFieldSelector);
    }

    [Fact]
    public void With_a_list_only_its_namespaces_are_watched()
    {
        NamespacePolicy policy = Policy("team-c,team-a,team-b", "team-b");

        Assert.Equal(WatchMode.PerNamespace, policy.Mode);
        Assert.Equal(["team-a", "team-c",], policy.WatchedNamespaces.Select(x => x.Value));
    }

    // the namespace of the scans on demand
    [Theory]
    [InlineData("")]
    [InlineData("team-a,trivy-scans")]
    public void Reserved_namespace_is_never_allowed(string included)
    {
        NamespacePolicyProvider provider = Provider(included, string.Empty);
        provider.Reserve(new NamespaceName("trivy-scans"));

        NamespacePolicy policy = provider.Get(new ContextName());

        Assert.False(policy.IsAllowed(new NamespaceName("trivy-scans")));
        Assert.True(policy.IsAllowed(new NamespaceName("team-a")));
        Assert.DoesNotContain(new NamespaceName("trivy-scans"), policy.WatchedNamespaces);
    }

    [Fact]
    public void Namespace_cannot_be_reserved_once_the_policy_is_used()
    {
        NamespacePolicyProvider provider = Provider(string.Empty, string.Empty);
        _ = provider.Get(new ContextName());

        Assert.Throws<InvalidOperationException>(() => provider.Reserve(new NamespaceName("trivy-scans")));
    }

    // watching nothing, or everything, by mistake: the app must not start
    [Theory]
    [InlineData("team-a", "team-a")]
    [InlineData("team_a", "")]
    [InlineData("*", "")]
    [InlineData("", "team-*")]
    [InlineData("-team", "")]
    [InlineData("a234567890123456789012345678901234567890123456789012345678901234", "")]
    public void Invalid_settings_are_refused(string included, string excluded) =>
        Assert.Throws<InvalidOperationException>(() => Policy(included, excluded));

    private static NamespacePolicy Policy(string included, string excluded) =>
        Provider(included, excluded).Get(new ContextName());

    private static NamespacePolicyProvider Provider(string included, string excluded) => new(
        Microsoft.Extensions.Options.Options.Create(
            new KubernetesOptions
            {
                NamespaceList = included,
                ExcludedNamespaceList = excluded,
            }
        ),
        NullLogger<NamespacePolicyProvider>.Instance
    );
}