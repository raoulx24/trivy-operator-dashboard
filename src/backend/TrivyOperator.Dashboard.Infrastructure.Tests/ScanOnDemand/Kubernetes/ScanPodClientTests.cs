using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.ScanOnDemand.Kubernetes;
using k8s;
using k8s.Autorest;
using k8s.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Kubernetes;

public sealed class ScanPodClientTests
{
    private const string Pods = "/api/v1/namespaces/scans/pods";
    private const string Init =
        """{ "phase": "Pending", "initContainerStatuses": [ { "name": "wait-forever", "state": """;
    private const string Scheduled =
        """{ "phase": "Pending", "conditions": [ { "type": "PodScheduled",""";
    private static readonly ScanId Id = ScanId.New();
    private static readonly ResourceName PodName = new($"sod-{Id}");

    private readonly FakeApiServer server = new();

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    private static ImageReference Image
    {
        get
        {
            Assert.True(ImageReference.TryParse("registry.example.com/team/app:1.0", out ImageReference? image, out _));

            return image;
        }
    }

    [Fact]
    public async Task Pod_is_created_in_the_scan_namespace()
    {
        Assert.Equal(PodName, await Client().CreatePodAsync(Id, Image, Ctx));

        Assert.Equal([$"POST {Pods}",], server.Calls);
        V1Pod pod = KubernetesJson.Deserialize<V1Pod>(server.LastBody!);
        Assert.Equal(PodName.Value, pod.Metadata.Name);
        Assert.Equal("registry.example.com/team/app:1.0", Assert.Single(pod.Spec.Containers).Image);
    }

    // the app was restarted after it created the pod
    [Fact]
    public async Task Pod_that_already_exists_is_used()
    {
        server.Answer = _ => (HttpStatusCode.Conflict, """{ "kind": "Status", "reason": "AlreadyExists" }""");

        Assert.Equal(PodName, await Client().CreatePodAsync(Id, Image, Ctx));
    }

    [Theory]
    [InlineData("""{ "kind": "Status", "message": "exceeded quota" }""", "exceeded quota")]
    [InlineData("not json", "403")]
    [InlineData("", "403")]
    public async Task Refused_pod_gives_the_reason(string answer, string expected)
    {
        server.Answer = _ => (HttpStatusCode.Forbidden, answer);

        ScanPodRejectedException error = await Assert.ThrowsAsync<ScanPodRejectedException>(() =>
            Client().CreatePodAsync(Id, Image, Ctx)
        );

        Assert.Contains(expected, error.Message);
    }

    // the scan is tried again later
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Failure_that_can_pass_is_no_refusal(HttpStatusCode status)
    {
        server.Answer = _ => (status, "{}");

        await Assert.ThrowsAsync<HttpOperationException>(() => Client().CreatePodAsync(Id, Image, Ctx));
    }

    // the API server answers so when others change the resource quota at the same time; there is no pod
    [Fact]
    public async Task Conflict_on_the_quota_is_no_existing_pod()
    {
        server.Answer = _ => (HttpStatusCode.Conflict, """{ "kind": "Status", "reason": "Conflict" }""");

        await Assert.ThrowsAsync<HttpOperationException>(() => Client().CreatePodAsync(Id, Image, Ctx));
    }

    [Fact]
    public async Task Wrong_template_creates_nothing()
    {
        await Assert.ThrowsAsync<ScanPodRejectedException>(() =>
            Client(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())).CreatePodAsync(Id, Image, Ctx)
        );

        Assert.Empty(server.Calls);
    }

    [Theory]
    // the good state: the init container runs and never ends
    [InlineData(Init + """{ "running": {} } } ] }""", null, false)]
    [InlineData("""{ "phase": "Pending" }""", null, false)]
    [InlineData(Init + """{ "waiting": { "reason": "PodInitializing" } } } ] }""", "PodInitializing", false)]
    [InlineData(Init + """{ "waiting": { "reason": "ImagePullBackOff" } } } ] }""", "ImagePullBackOff", true)]
    [InlineData(Init + """{ "terminated": { "exitCode": 1, "reason": "Error" } } } ] }""", "Error", true)]
    [InlineData(Init + """{ "terminated": { "exitCode": 0 } } } ] }""", "InitContainerTerminated", true)]
    [InlineData("""{ "phase": "Failed", "reason": "Evicted" }""", "Evicted", true)]
    // a node may still come (autoscaler)
    [InlineData(Scheduled + """ "status": "False", "reason": "Unschedulable" } ] }""", "Unschedulable", false)]
    [InlineData(Scheduled + """ "status": "True", "reason": "made-up" } ] }""", null, false)]
    public async Task Status_tells_if_the_pod_can_still_be_scanned(string status, string? reason, bool isFailed)
    {
        server.Answer = _ => (HttpStatusCode.OK, $$"""{ "metadata": { "name": "pod" }, "status": {{status}} }""");

        ScanPodStatus result = (await Client().GetPodStatusAsync(PodName, Ctx))!;

        Assert.Equal((reason, isFailed), (result.Reason, result.IsFailed));
        Assert.Equal([$"GET {Pods}/{PodName}",], server.Calls);
    }

    [Fact]
    public async Task Pod_that_is_being_deleted_has_failed()
    {
        server.Answer = _ => (HttpStatusCode.OK, """
            { "metadata": { "deletionTimestamp": "2026-01-15T12:00:00Z" }, "status": { "phase": "Pending" } }
            """);

        ScanPodStatus result = (await Client().GetPodStatusAsync(PodName, Ctx))!;

        Assert.Equal(("Pending", "Deleting", true), (result.Phase, result.Reason, result.IsFailed));
    }

    [Fact]
    public async Task Missing_pod_has_no_status_and_needs_no_deletion()
    {
        server.Answer = _ => (HttpStatusCode.NotFound, "{}");

        Assert.Null(await Client().GetPodStatusAsync(PodName, Ctx));
        await Client().DeletePodAsync(PodName, Ctx);
    }

    [Fact]
    public async Task Other_failures_are_not_hidden()
    {
        server.Answer = _ => (HttpStatusCode.Forbidden, "{}");

        await Assert.ThrowsAsync<HttpOperationException>(() => Client().GetPodStatusAsync(PodName, Ctx));
        await Assert.ThrowsAsync<HttpOperationException>(() => Client().DeletePodAsync(PodName, Ctx));
        await Assert.ThrowsAsync<HttpOperationException>(() => Client().ListScanPodsAsync(Ctx));
    }

    [Fact]
    public async Task Pod_is_deleted_at_once()
    {
        await Client().DeletePodAsync(PodName, Ctx);

        Assert.Equal([$"DELETE {Pods}/{PodName}?gracePeriodSeconds=0",], server.Calls);
    }

    // the clean-up deletes what this list gives, so it must hold only the pods of the app
    [Fact]
    public async Task Only_the_own_pods_are_listed()
    {
        server.Answer = _ => (HttpStatusCode.OK, """
            { "items": [ { "metadata": { "name": "sod-1" } }, { "metadata": { } },
              { "metadata": { "name": "sod-2" } } ] }
            """);

        IReadOnlyList<ResourceName> pods = await Client().ListScanPodsAsync(Ctx);

        Assert.Equal(["sod-1", "sod-2",], pods.Select(x => x.Value));
        Assert.StartsWith(
            "GET /api/v1/namespaces/scans/pods?labelSelector=app.kubernetes.io/managed-by=trivy-operator-dashboard",
            Uri.UnescapeDataString(Assert.Single(server.Calls))
        );
    }

    private ScanPodClient Client(string templateFile = "")
    {
        IOptions<ScanOnDemandOptions> options = Options.Create(
            new ScanOnDemandOptions { NamespaceName = "scans", PodTemplateFile = templateFile, }
        );

        return new ScanPodClient(
            server.ClientFactory,
            FakeApiServer.Contexts,
            new ScanPodTemplateProvider(options, NullLogger<ScanPodTemplateProvider>.Instance),
            options,
            NullLogger<ScanPodClient>.Instance
        );
    }
}