using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Abstractions;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Services;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.Entities;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ScanOnDemand.Services;

public sealed class OnDemandScanServiceTests
{
    private static readonly ScanReportType[] Vulnerabilities = [ScanReportType.VulnerabilityReport,];

    private readonly OnDemandScanCancellations cancellations = new();
    private readonly IOnDemandScanNotifier notifier = Substitute.For<IOnDemandScanNotifier>();
    private readonly OnDemandScanService service;
    private readonly InMemoryOnDemandScanStore store = new();
    private readonly IOnDemandScanWakeUp wakeUp = Substitute.For<IOnDemandScanWakeUp>();

    public OnDemandScanServiceTests()
    {
        IOptions<ScanOnDemandOptions> options = Options.Create(
            new ScanOnDemandOptions { MaxQueuedScans = 2, RegistryDenyList = "denied.example.com", }
        );
        service = new OnDemandScanService(
            new ScanRequestValidator(options, NullLogger<ScanRequestValidator>.Instance),
            store,
            wakeUp,
            notifier,
            cancellations,
            options,
            NullLogger<OnDemandScanService>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Accepted_scan_waits_in_the_queue()
    {
        ScanSubmitResult result = await service.SubmitAsync("nginx:1.0.0", Vulnerabilities, " someone ", Ctx);

        Assert.True(result.IsAccepted);
        OnDemandScan scan = (await service.GetScanAsync(result.Id!.Value, Ctx))!;
        Assert.Equal((ScanState.Pending, "someone"), (scan.State, scan.RequestedBy));
        Assert.Equal("docker.io/library/nginx:1.0.0", scan.Image.FullName);
        wakeUp.Received(1).Signal();
        await notifier.Received(1).ScansChangedAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refused_image_is_not_queued()
    {
        ScanSubmitResult result = await service.SubmitAsync("denied.example.com/app", Vulnerabilities, null, Ctx);

        Assert.False(result.IsAccepted);
        Assert.Empty(await service.GetScansAsync(Ctx));
        wakeUp.DidNotReceive().Signal();
    }

    // the same image, written in another way; other reports are another scan
    [Fact]
    public async Task Same_scan_twice_is_one()
    {
        ScanSubmitResult first = await service.SubmitAsync("nginx", Vulnerabilities, null, Ctx);
        ScanSubmitResult second =
            await service.SubmitAsync("docker.io/library/nginx:latest", Vulnerabilities, null, Ctx);
        ScanSubmitResult third = await service.SubmitAsync("nginx", [ScanReportType.SbomReport,], null, Ctx);

        Assert.Equal((first.Id, true), (second.Id, second.IsExisting));
        Assert.False(third.IsExisting);
        Assert.Equal(2, (await service.GetScansAsync(Ctx)).Count);
    }

    [Fact]
    public async Task Full_queue_takes_no_scan_until_one_ends()
    {
        await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx);
        ScanId second = (await service.SubmitAsync("app:2", Vulnerabilities, null, Ctx)).Id!.Value;
        Assert.False((await service.SubmitAsync("app:3", Vulnerabilities, null, Ctx)).IsAccepted);

        await End(second);

        Assert.True((await service.SubmitAsync("app:3", Vulnerabilities, null, Ctx)).IsAccepted);
    }

    // a finished scan can be asked again: the image or the vulnerability database may be new
    [Fact]
    public async Task Finished_scan_is_not_reused()
    {
        ScanId first = (await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx)).Id!.Value;
        await End(first);

        Assert.NotEqual(first, (await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx)).Id);
    }

    // the runner ends it, on its next run
    [Fact]
    public async Task Cancel_is_passed_to_the_runner()
    {
        ScanId id = (await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx)).Id!.Value;
        wakeUp.ClearReceivedCalls();

        Assert.Equal(ScanCancelResult.Accepted, await service.CancelScanAsync(id, Ctx));

        wakeUp.Received(1).Signal();
        Assert.True(cancellations.TryTake(id));
    }

    [Fact]
    public async Task Finished_or_unknown_scan_cannot_be_cancelled()
    {
        ScanId id = (await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx)).Id!.Value;
        await End(id);

        Assert.Equal(ScanCancelResult.AlreadyFinished, await service.CancelScanAsync(id, Ctx));
        Assert.Equal(ScanCancelResult.NotFound, await service.CancelScanAsync(ScanId.New(), Ctx));
        Assert.False(cancellations.TryTake(id));
    }

    // its pod would be left without an owner
    [Fact]
    public async Task Only_a_finished_scan_can_be_deleted()
    {
        ScanId id = (await service.SubmitAsync("app:1", Vulnerabilities, null, Ctx)).Id!.Value;
        Assert.Equal(ScanDeleteResult.NotFinished, await service.DeleteScanAsync(id, Ctx));
        await End(id);

        Assert.Equal(ScanDeleteResult.Deleted, await service.DeleteScanAsync(id, Ctx));
        Assert.Equal(ScanDeleteResult.NotFound, await service.DeleteScanAsync(id, Ctx));
        Assert.Empty(await service.GetScansAsync(Ctx));
    }

    private async Task End(ScanId id) =>
        await store.SaveScanAsync((await store.GetScanAsync(id, Ctx))!.MarkCancelled(TestReports.Moment), Ctx);
}