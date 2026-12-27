using TrivyOperator.Dashboard.Application.Home.Models;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Home.Models;

public sealed class HomeScopeTests : IAsyncLifetime
{
    private static readonly string App1 = TestCluster.App1.Value;
    private static readonly string App2 = TestCluster.App2.Value;
    private static readonly string Web = TestCluster.Web.Value;
    private static readonly NamespaceName TeamA = new("team-a");

    private ActiveVulnerabilityTable table = null!;

    public async ValueTask InitializeAsync() =>
        table = await new TestCluster().TableBuilder().Build(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public void Everything_is_in_scope_without_a_filter()
    {
        HomeReach reach = new HomeScope(table, null).GetReach(table.Images.Keys);

        Assert.Equal((4, 2, 6), (reach.ImageKeys.Count, reach.Namespaces.Count, reach.Workloads.Count));
        Assert.Equal(4, new HomeScope(table, []).GetReach(table.Images.Keys).ImageKeys.Count);
    }

    // app1 runs also in team-b: that part is not counted
    [Fact]
    public void Only_the_workloads_of_the_asked_namespaces_are_counted()
    {
        HomeReach reach = new HomeScope(table, ["team-a",]).GetReach(table.Images.Keys);

        Assert.Equal([App1, App2,], reach.ImageKeys.Order());
        Assert.Equal([TeamA,], reach.Namespaces);
        Assert.Equal(3, reach.Workloads.Count);
    }

    [Fact]
    public void Image_shared_by_namespaces_is_counted_once()
    {
        HomeReach reach = new HomeScope(table, ["team-a", "team-b",]).GetReach([App1, App1,]);

        Assert.Equal((1, 2, 3), (reach.ImageKeys.Count, reach.Namespaces.Count, reach.Workloads.Count));
    }

    [Fact]
    public void Cluster_resource_is_in_no_namespace()
    {
        HomeScope scope = new(table, ["team-a",]);

        Assert.False(scope.Contains(table.Images.Values.Single(x => x.IsClusterScoped)));
        Assert.False(scope.Contains(TeamA, true));
        Assert.True(scope.Contains(TeamA, false));
        Assert.True(new HomeScope(table, null).Contains(TeamA, true));
    }

    [Theory]
    [InlineData("team-a", 1, 2, 3)]
    [InlineData("team-b", 1, 2, 3, 5)]
    [InlineData("team-c")]
    public void Vulnerability_is_in_scope_with_one_of_its_images(string namespaceName, params int[] expected)
    {
        HomeScope scope = new(table, [namespaceName,]);

        Assert.Equal(
            expected.Select(x => $"CVE-2026-{x:0000}"),
            table.Rows.Where(scope.Contains).Select(x => x.Key.VulnerabilityId.Value).Distinct().Order()
        );
    }

    [Fact]
    public void Relations_point_to_the_sorted_names()
    {
        HomeScope scope = new(table, null);

        HomeImageRelations relations = HomeImageRelations.Build(scope.GetReach([Web, App2, App1,]), scope, table);

        Assert.Equal(["team-a", "team-b",], relations.NamespaceNames);
        Assert.Equal(["team/app:1.0.0", "team/app:2.0.0", "team/web:1.0.0",], relations.ImageNames);
        Assert.Equal([[0, 1,], [0,], [1,],], relations.ImageNamespaceIndexes);
        Assert.Equal([[App1,], [App2,], [Web,],], relations.ImageDigests);
    }

    [Fact]
    public void Relations_have_only_the_asked_namespaces()
    {
        HomeScope scope = new(table, ["team-b",]);

        HomeImageRelations relations = HomeImageRelations.Build(scope.GetReach([Web, App2, App1,]), scope, table);

        Assert.Equal(["team-b",], relations.NamespaceNames);
        Assert.Equal([[0,], [0,],], relations.ImageNamespaceIndexes);
        Assert.Equal([[App1,], [Web,],], relations.ImageDigests);
    }

    // a tag that was rebuilt: both builds run
    [Fact]
    public async Task Two_builds_of_a_tag_are_one_name_with_two_digests()
    {
        TestCluster cluster = new()
        {
            VulnerabilityReports =
            [
                TestReports.VulnerabilityReport(TestCluster.App1),
                TestReports.VulnerabilityReport(
                    TestCluster.App2,
                    [TestReports.Occurrence(namespaceName: "team-b"),]
                ),
            ],
        };
        table = await cluster.TableBuilder().Build(TestContext.Current.CancellationToken);
        HomeScope scope = new(table, null);

        HomeImageRelations relations = HomeImageRelations.Build(scope.GetReach([App2, App1,]), scope, table);

        Assert.Equal(["team/app:1.0.0",], relations.ImageNames);
        Assert.Equal([[App1, App2,],], relations.ImageDigests);
        Assert.Equal([[0, 1,],], relations.ImageNamespaceIndexes);
        Assert.Equal([[App1, App2,],], HomeNames.ToImageDigests([App2, App1,], table, relations.ImageNames));
        Assert.Equal(2, HomeNames.ToBaseOsImages([App2, App1,], table, 10).Count);
    }

    [Fact]
    public void Installed_versions_are_the_ones_of_the_asked_namespaces()
    {
        ActiveVulnerability zlib = table.Rows.Single(x => x.Key == TestCluster.Key(2, "zlib"));

        Assert.Equal(
            ["1.1.0", "1.2.0",],
            HomeImageRelations.InstalledVersionsInScope(zlib, new HomeScope(table, null), table)
        );
        Assert.Equal(
            ["1.2.0",],
            HomeImageRelations.InstalledVersionsInScope(zlib, new HomeScope(table, ["team-a",]), table)
        );
    }

    [Fact]
    public void Lists_of_names_are_sorted_and_cut()
    {
        NamespaceName[] namespaces =
            [.. Enumerable.Range(0, 12).Reverse().Select(x => new NamespaceName($"ns-{x:00}")),];

        Assert.Equal(HomeNames.MaxNamesPerItem, HomeNames.ToNamespaceNames(namespaces).Count);
        Assert.Equal(["ns-00", "ns-01",], HomeNames.ToNamespaceNames(namespaces, 2));
        Assert.Equal(["team/app:1.0.0", "team/app:2.0.0",], HomeNames.ToImageNames([Web, App2, App1,], table, 2));
        // digests only of the names that are shown
        Assert.Equal([[App1,],], HomeNames.ToImageDigests([Web, App2, App1,], table, ["team/app:1.0.0",]));
    }

    [Fact]
    public void Image_that_is_gone_keeps_its_key_as_name() =>
        Assert.Equal("sha256:gone", HomeNames.ToImageName("sha256:gone", table));
}