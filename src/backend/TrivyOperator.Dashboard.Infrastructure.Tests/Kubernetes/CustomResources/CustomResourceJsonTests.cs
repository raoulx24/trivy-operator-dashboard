using k8s;
using System.Text.Json;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CustomResources;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.VulnerabilityReports.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.CustomResources;

public sealed class CustomResourceJsonTests
{
    private const string Metadata =
        """{ "name": "bad", "namespace": "team-a", "uid": "uid-bad", "resourceVersion": "7" }""";

    // one malformed report must not hide the others
    [Theory]
    [InlineData("""{ "report": { "vulnerabilities": [ { "severity": "VERY HIGH" } ] } }""")]
    [InlineData("""{ "report": { "vulnerabilities": "none" } }""")]
    [InlineData("""{ "report": { "updateTimestamp": null } }""")]
    [InlineData("""{ "report": [] }""")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("1")]
    public void Malformed_object_does_not_lose_the_others(string malformed)
    {
        ResourcePage<VulnerabilityReportCr> page = Page($"[ {Valid("one")}, {malformed}, {Valid("two")} ]");

        Assert.Equal(["one", "two",], page.Items.Select(x => x.Metadata.Name));
        Assert.Single(page.Malformed);
    }

    [Fact]
    public void Malformed_object_is_identified()
    {
        MalformedObject malformed = Assert.Single(
            Page($$"""[ { "metadata": {{Metadata}}, "report": [] } ]""").Malformed
        );

        Assert.Equal(("uid-bad", "bad", "team-a", "7"), (malformed.Uid, malformed.Name, malformed.Namespace,
            malformed.ResourceVersion));
    }

    [Fact]
    public void Page_has_the_token_and_the_version_of_the_list()
    {
        ResourcePage<VulnerabilityReportCr> page = Page("[]");

        Assert.Equal("next", page.ContinueToken);
        Assert.Equal("42", page.ResourceVersion);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "items": null }""")]
    [InlineData("null")]
    public void List_without_items_is_empty(string list)
    {
        ResourcePage<VulnerabilityReportCr> page =
            CustomResourceJson.ToResourcePage<VulnerabilityReportCr>(Parse(list));

        Assert.Empty(page.Items);
        Assert.Empty(page.Malformed);
    }

    [Fact]
    public void Watch_event_has_the_object_or_what_is_known_of_the_malformed_one()
    {
        WatchEvent<VulnerabilityReportCr> valid =
            CustomResourceJson.ToWatchEvent<VulnerabilityReportCr>(WatchEventType.Added, Parse(Valid("one")));
        WatchEvent<VulnerabilityReportCr> malformed = CustomResourceJson.ToWatchEvent<VulnerabilityReportCr>(
            WatchEventType.Modified,
            Parse($$"""{ "metadata": {{Metadata}}, "report": [] }""")
        );

        Assert.Equal((WatchEventType.Added, "one"), (valid.Type, valid.Object?.Metadata.Name));
        Assert.Null(valid.Malformed);
        Assert.Equal((WatchEventType.Modified, "bad"), (malformed.Type, malformed.Malformed?.Name));
        Assert.Null(malformed.Object);
    }

    private static ResourcePage<VulnerabilityReportCr> Page(string items) =>
        CustomResourceJson.ToResourcePage<VulnerabilityReportCr>(
            Parse($$"""{ "metadata": { "continue": "next", "resourceVersion": "42" }, "items": {{items}} }""")
        );

    private static string Valid(string name) =>
        $$"""{ "metadata": { "name": "{{name}}" }, "report": { "vulnerabilities": [ { "severity": "HIGH" } ] } }""";

    private static JsonElement Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        return document.RootElement.Clone();
    }
}