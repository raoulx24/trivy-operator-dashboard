using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Abstractions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.HostedServices;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Services;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.Entities;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ScanOnDemand.HostedServices;

// each run of the job is one step of the test; the first one is at the start
// the job reads the clock itself: a test about time stores a scan of long ago, or sets the limit to zero
public sealed class OnDemandScanRunnerHostedServiceTests : IAsyncDisposable
{
    private static readonly ScanPodStatus PodRuns = new("Running", null, null, false);

    private readonly OnDemandScanCancellations cancellations = new();
    private readonly IJobStatusRegistry jobs = Substitute.For<IJobStatusRegistry>();
    private readonly IScanPodClient pods = Substitute.For<IScanPodClient>();
    private readonly IScanReportReader reports = Substitute.For<IScanReportReader>();
    private readonly InMemoryOnDemandScanStore store = new();
    private LoopGate gate = new();
    private ScanOnDemandOptions options = new();
    private OnDemandScanRunnerHostedService? service;

    public OnDemandScanRunnerHostedServiceTests()
    {
        pods.CreatePodAsync(default, null!, Ctx).ReturnsForAnyArgs(x => PodOf(x.Arg<ScanId>()));
        pods.GetPodStatusAsync(default, Ctx).ReturnsForAnyArgs(PodRuns);
        pods.ListScanPodsAsync(Ctx).ReturnsForAnyArgs([]);
        FindReports();
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (service is not null)
        {
            await service.StopAsync(CancellationToken.None);
            service.Dispose();
        }
    }

    [Fact]
    public async Task Scan_ends_when_all_its_reports_are_there()
    {
        ScanId id = await Submit();
        await Start();
        Assert.Equal((ScanState.Running, PodOf(id)), (await State(id), (await Scan(id)).PodName));

        FindReports(TestReports.VulnerabilityReport());
        await gate.Step();

        OnDemandScan scan = await Scan(id);
        Assert.Equal((ScanState.Completed, TestReports.ImageDigest), (scan.State, scan.ImageDigest));
        Assert.Equal([ScanReportType.VulnerabilityReport,], scan.ProducedReportTypes);
        Assert.Equal(id, (await store.GetResultAsync(TestReports.ImageDigest, Ctx))?.LastScanId);
        await pods.Received(1).DeletePodAsync(PodOf(id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Only_some_scans_run_at_once_oldest_first()
    {
        options = new ScanOnDemandOptions { MaxConcurrentScans = 1, };
        ScanId newer = await Submit(1);
        ScanId older = await Submit(2);

        await Start();
        await gate.Step();
        Assert.Equal((ScanState.Running, ScanState.Pending), (await State(older), await State(newer)));

        FindReports(TestReports.VulnerabilityReport());
        await gate.Step();
        Assert.Equal((ScanState.Completed, ScanState.Running), (await State(older), await State(newer)));
    }

    // the reports of an image come one by one
    [Theory]
    [InlineData(3600, ScanState.Running)]
    [InlineData(0, ScanState.Completed)]
    public async Task Missing_report_is_waited_for_only_the_grace_time(int graceSeconds, ScanState expected)
    {
        options = new ScanOnDemandOptions { ReportsGracePeriodSeconds = graceSeconds, };
        ScanId id = await Submit(0, ScanReportType.VulnerabilityReport, ScanReportType.SbomReport);
        await Start();

        FindReports(TestReports.VulnerabilityReport());
        await gate.Step();

        OnDemandScan scan = await Scan(id);
        Assert.Equal(expected, scan.State);
        Assert.Equal(expected == ScanState.Completed ? 1 : 0, scan.ProducedReportTypes.Count);
    }

    [Fact]
    public async Task Reports_found_in_different_runs_are_one_result()
    {
        ScanId id = await Submit(0, ScanReportType.VulnerabilityReport, ScanReportType.SbomReport);
        await Start();

        FindReports(TestReports.VulnerabilityReport());
        await gate.Step();
        FindReports(sbom: TestReports.SbomReport());
        await gate.Step();

        Assert.Equal(ScanState.Completed, await State(id));
        OnDemandScanResult result = (await store.GetResultAsync(TestReports.ImageDigest, Ctx))!;
        Assert.NotNull(result.VulnerabilityReport);
        Assert.NotNull(result.SbomReport);
    }

    [Fact]
    public async Task Scan_without_reports_times_out()
    {
        ScanId id = await SubmitRunning(2);

        await Start();

        Assert.Equal(ScanState.TimedOut, await State(id));
        await pods.Received(1).DeletePodAsync(PodOf(id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Scan_whose_pod_is_gone_has_failed()
    {
        ScanId id = await SubmitRunning();
        pods.GetPodStatusAsync(default, Ctx).ReturnsForAnyArgs((ScanPodStatus?)null);

        await Start();

        Assert.Equal((ScanState.Failed, "The scan pod no longer exists."), await Failure(id));
    }

    // e.g. the image cannot be pulled: the reason is what the user needs
    [Fact]
    public async Task Failed_pod_ends_the_scan_with_its_reason()
    {
        ScanId id = await SubmitRunning();
        pods.GetPodStatusAsync(default, Ctx)
            .ReturnsForAnyArgs(new ScanPodStatus("Pending", "ErrImagePull", "not found", true));

        await Start();

        Assert.Equal((ScanState.Failed, "ErrImagePull: not found"), await Failure(id));
        await pods.Received(1).DeletePodAsync(PodOf(id), Arg.Any<CancellationToken>());
    }

    // e.g. by an admission policy: trying again gives the same answer
    [Fact]
    public async Task Rejected_pod_ends_the_scan()
    {
        ScanId id = await Submit();
        pods.CreatePodAsync(default, null!, Ctx).ThrowsAsyncForAnyArgs(new ScanPodRejectedException("policy"));

        await Start();

        Assert.Equal((ScanState.Failed, "The scan pod was rejected: policy"), await Failure(id));
    }

    [Fact]
    public async Task Pod_that_cannot_be_created_is_tried_again_until_the_timeout()
    {
        ScanId fresh = await Submit();
        ScanId old = await Submit(2);
        pods.CreatePodAsync(default, null!, Ctx).ThrowsAsyncForAnyArgs(new IOException("no answer"));

        await Start();

        Assert.Equal(ScanState.Pending, await State(fresh));
        Assert.Equal((ScanState.Failed, "The scan pod could not be created: no answer"), await Failure(old));
    }

    [Fact]
    public async Task Cancelled_scan_ends_and_its_pod_is_deleted()
    {
        ScanId waiting = await Submit();
        ScanId running = await SubmitRunning();
        cancellations.Request(waiting);
        cancellations.Request(running);

        await Start();

        Assert.Equal((ScanState.Cancelled, ScanState.Cancelled), (await State(waiting), await State(running)));
        await pods.Received(1).DeletePodAsync(PodOf(running), Arg.Any<CancellationToken>());
        await pods.DidNotReceiveWithAnyArgs().CreatePodAsync(default, null!, Ctx);
    }

    [Fact]
    public async Task Cancel_that_could_not_be_saved_is_not_lost()
    {
        ScanId id = await SubmitRunning();
        await Start();
        cancellations.Request(id);
        store.FailNextSave = true;
        await gate.Step();
        Assert.Equal(ScanState.Running, await State(id));

        await gate.Step();

        Assert.Equal(ScanState.Cancelled, await State(id));
    }

    // the app was restarted: the pod goes on, and the reports that were read before are read again
    [Fact]
    public async Task Scan_goes_on_after_a_restart()
    {
        ScanId id = await Submit(0, ScanReportType.VulnerabilityReport, ScanReportType.SbomReport);
        await Start();
        FindReports(TestReports.VulnerabilityReport());
        await gate.Step();
        await service!.StopAsync(Ctx);
        service.Dispose();

        FindReports(TestReports.VulnerabilityReport(), TestReports.SbomReport());
        pods.ListScanPodsAsync(Ctx).ReturnsForAnyArgs([PodOf(id),]);
        await Start();

        OnDemandScan scan = await Scan(id);
        Assert.Equal((ScanState.Completed, 2), (scan.State, scan.ProducedReportTypes.Count));
        await pods.ReceivedWithAnyArgs(1).CreatePodAsync(default, null!, Ctx);
    }

    // the name says it is ours; nothing else in the namespace is touched
    [Fact]
    public async Task Cleanup_deletes_only_the_pods_that_were_left_over()
    {
        ScanId running = await SubmitRunning();
        ResourceName leftover = PodOf(ScanId.New());
        ResourceName foreign = new("made-up-pod");
        pods.ListScanPodsAsync(Ctx).ReturnsForAnyArgs([PodOf(running), leftover, foreign,]);

        await Start();

        await pods.Received(1).DeletePodAsync(leftover, Arg.Any<CancellationToken>());
        await pods.ReceivedWithAnyArgs(1).DeletePodAsync(default, Ctx);
    }

    [Fact]
    public async Task Failed_cleanup_does_not_stop_the_scans()
    {
        ScanId id = await Submit();
        pods.ListScanPodsAsync(Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));

        await Start();

        Assert.Equal(ScanState.Running, await State(id));
        jobs.Received(1).Failed(Arg.Any<string>(), "made-up failure", Arg.Any<DateTime?>());
    }

    // one result for each digest: the older scan has nothing to show any more
    [Fact]
    public async Task Newer_scan_of_the_same_digest_replaces_the_older_one()
    {
        ScanId older = await SubmitRunning();
        FindReports(TestReports.VulnerabilityReport());
        await Start();
        Assert.Equal(ScanState.Completed, await State(older));
        ScanId newer = await SubmitRunning();

        await gate.Step();

        Assert.Equal([newer,], (await store.GetScansAsync(Ctx)).Select(x => x.Id));
        Assert.Equal(newer, (await store.GetResultAsync(TestReports.ImageDigest, Ctx))?.LastScanId);
    }

    [Fact]
    public async Task Nothing_runs_when_the_scans_are_not_available()
    {
        ScanId id = await Submit();

        await Start(false);

        Assert.Equal(ScanState.Pending, await State(id));
        jobs.DidNotReceiveWithAnyArgs().Register(null!);
    }

    // until the end of the first run
    private async Task Start(bool isAvailable = true)
    {
        gate = new LoopGate();
        IOnDemandScanWakeUp wakeUp = Substitute.For<IOnDemandScanWakeUp>();
        wakeUp.WaitAsync(default, Ctx).ReturnsForAnyArgs(x => gate.Wait(x.Arg<CancellationToken>()));
        IScanOnDemandAvailability availability = Substitute.For<IScanOnDemandAvailability>();
        availability.IsAvailable.Returns(isAvailable);

        service = new OnDemandScanRunnerHostedService(
            store,
            pods,
            reports,
            wakeUp,
            availability,
            Substitute.For<IOnDemandScanNotifier>(),
            cancellations,
            Options.Create(options),
            jobs,
            NullLogger<OnDemandScanRunnerHostedService>.Instance
        );
        await service.StartAsync(Ctx);
        if (isAvailable)
        {
            await gate.UntilWaiting();
        }
    }

    private void FindReports(VulnerabilityReport? vulnerabilities = null, SbomReport? sbom = null)
    {
        Digest digest = vulnerabilities is null && sbom is null ? new Digest(null) : TestReports.ImageDigest;
        reports.ReadAsync(default, null!, Ctx).ReturnsForAnyArgs(new ScanReports(digest, vulnerabilities, null, sbom));
    }

    private Task<ScanId> Submit(int hoursAgo = 0) => Submit(hoursAgo, ScanReportType.VulnerabilityReport);

    private async Task<ScanId> Submit(int hoursAgo, params ScanReportType[] types)
    {
        Assert.True(ImageReference.TryParse("registry.example.com/team/app:1.0.0", out ImageReference? image, out _));
        OnDemandScan scan = new(ScanId.New(), image, types.ToHashSet(), null, HoursAgo(hoursAgo));
        await store.SaveScanAsync(scan, Ctx);

        return scan.Id;
    }

    // a scan that an earlier run has started
    private async Task<ScanId> SubmitRunning(int hoursAgo = 0)
    {
        ScanId id = await Submit(hoursAgo);
        await store.SaveScanAsync((await Scan(id)).MarkRunning(PodOf(id), HoursAgo(hoursAgo)), Ctx);

        return id;
    }

    private async Task<OnDemandScan> Scan(ScanId id) => (await store.GetScanAsync(id, Ctx))!;

    private async Task<ScanState> State(ScanId id) => (await Scan(id)).State;

    private async Task<(ScanState, string?)> Failure(ScanId id)
    {
        OnDemandScan scan = await Scan(id);

        return (scan.State, scan.FailureMessage);
    }

    private static ResourceName PodOf(ScanId id) => new($"sod-{id.Value}");

    private static Timestamp HoursAgo(int hours) => new(DateTime.UtcNow.AddHours(-hours));
}