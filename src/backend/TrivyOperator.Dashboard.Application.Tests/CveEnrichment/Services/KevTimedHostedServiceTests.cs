using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Abstractions;
using TrivyOperator.Dashboard.Application.CveEnrichment.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Options;
using TrivyOperator.Dashboard.Application.CveEnrichment.Services;
using TrivyOperator.Dashboard.Application.Shared.CveSubjects.Abstractions;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.CveEnrichment.Services;

// KEV and EUVD work the same (CveCatalogTimedHostedService): the whole catalog is downloaded
// each run of the job is one step of the test
public sealed class KevTimedHostedServiceTests : IAsyncLifetime
{
    private static readonly CveId Listed = new("CVE-2026-0001");
    private static readonly CveId Other = new("CVE-2026-0002");

    private static readonly KevEntry Entry = new(
        Listed,
        new DateOnly(2026, 1, 1),
        new DateOnly(2026, 2, 1),
        true,
        "made-up action"
    );

    private readonly LoopGate gate = new();
    private readonly TestCache<CveId, CveInfo> infos = new();
    private readonly RecordedJobs jobs = new();
    private readonly IKevProvider provider = Substitute.For<IKevProvider>();
    private readonly KevTimedHostedService service;
    private readonly ICveSubjects subjects = Substitute.For<ICveSubjects>();

    // the validators of the downloads
    private readonly List<string?> validators = [];

    private Func<CveProviderResult<KevEntry>> answer = () => CveProviderResult<KevEntry>.Ok([Entry,], "v1");

    public KevTimedHostedServiceTests()
    {
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions());
        ICveEnrichmentRefreshTrigger trigger = Substitute.For<ICveEnrichmentRefreshTrigger>();
        trigger.WaitAsync(default, default, Ctx).ReturnsForAnyArgs(x => gate.Wait(x.Arg<CancellationToken>()));
        provider.GetCatalog(default!, default, Ctx)
            .ReturnsForAnyArgs(x =>
                {
                    validators.Add(x.ArgAt<string?>(1));

                    return Task.FromResult(answer());
                }
            );
        InReports(Listed, Other);

        service = new KevTimedHostedService(
            provider,
            options,
            trigger,
            subjects,
            infos,
            jobs,
            NullLogger<KevTimedHostedService>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await service.StartAsync(Ctx);
        await gate.UntilWaiting();
    }

    public async ValueTask DisposeAsync()
    {
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task Every_cve_of_the_reports_is_marked()
    {
        await gate.Step();

        Assert.Equal((VulnerabilitySourceStatuses.Ok, Entry), (infos[Listed].Kev!.Status, infos[Listed].Kev!.Data));
        Assert.Equal(VulnerabilitySourceStatuses.NotListed, infos[Other].Kev!.Status);
        Assert.Equal(["started", "ok 1 CVEs",], jobs.Take());
        AssertNextRun(TimeSpan.FromMinutes(360));
    }

    // a new CVE gets its mark from the catalog in memory
    [Fact]
    public async Task Fresh_catalog_is_not_downloaded_again()
    {
        InReports(Other);
        await gate.Step();

        InReports(Listed, Other);
        await gate.Step();

        Assert.Single(validators);
        Assert.Equal(Entry, infos[Listed].Kev!.Data);
    }

    [Fact]
    public async Task Failed_download_keeps_the_old_data()
    {
        await gate.Step();
        jobs.Take();

        answer = () => CveProviderResult<KevEntry>.Error("made-up failure");
        await gate.Step(true);

        VulnerabilitySourceResult<KevEntry> part = infos[Listed].Kev!;
        Assert.Equal(
            (VulnerabilitySourceStatuses.Error, Entry, "made-up failure"),
            (part.Status, part.Data, part.ErrorMessage)
        );
        Assert.Equal(["started", "failed made-up failure",], jobs.Take());
        AssertNextRun(TimeSpan.FromMinutes(15));
    }

    // without a catalog nobody can say that a CVE is not listed
    [Fact]
    public async Task Failed_first_download_marks_every_cve_as_failed()
    {
        answer = () => CveProviderResult<KevEntry>.Error("made-up failure");

        await gate.Step();

        Assert.Equal(VulnerabilitySourceStatuses.Error, infos[Listed].Kev!.Status);
        Assert.Equal(VulnerabilitySourceStatuses.Error, infos[Other].Kev!.Status);
    }

    [Fact]
    public async Task Failed_download_is_tried_again_only_after_its_pause()
    {
        answer = () => CveProviderResult<KevEntry>.Error("made-up failure");
        await gate.Step();
        await gate.Step();
        Assert.Single(validators);

        // the source says when to come back: at once
        answer = () => CveProviderResult<KevEntry>.Error("made-up limit", TimeSpan.Zero);
        await gate.Step(true);
        answer = () => CveProviderResult<KevEntry>.Ok([Entry,]);
        await gate.Step();

        Assert.Equal(3, validators.Count);
        Assert.Equal(VulnerabilitySourceStatuses.Ok, infos[Listed].Kev!.Status);
        Assert.Null(infos[Listed].Kev!.ErrorMessage);
    }

    [Fact]
    public async Task Unchanged_catalog_is_used_again()
    {
        await gate.Step();
        answer = CveProviderResult<KevEntry>.NotModified;

        await gate.Step(true);

        Assert.Equal([null, "v1",], validators);
        Assert.Equal((VulnerabilitySourceStatuses.Ok, Entry), (infos[Listed].Kev!.Status, infos[Listed].Kev!.Data));
        Assert.Equal("ok not modified, 1 CVEs", jobs.Take()[^1]);
    }

    [Fact]
    public async Task Exception_does_not_end_the_job()
    {
        answer = () => throw new InvalidOperationException("made-up failure");
        await gate.Step();

        answer = () => CveProviderResult<KevEntry>.Ok([Entry,]);
        await gate.Step();

        Assert.Equal(Entry, infos[Listed].Kev!.Data);
    }

    private void InReports(params CveId[] ids)
    {
        subjects.GetAll().Returns(ids.ToDictionary(x => x, _ => TestReports.Moment));
        subjects.Contains(default).ReturnsForAnyArgs(x => ids.Contains(x.Arg<CveId>()));
    }

    // the job reads the clock itself
    private void AssertNextRun(TimeSpan delay)
    {
        DateTime now = DateTime.UtcNow;
        Assert.InRange(jobs.NextRunAt!.Value, now + delay - TimeSpan.FromMinutes(1), now + delay);
    }
}