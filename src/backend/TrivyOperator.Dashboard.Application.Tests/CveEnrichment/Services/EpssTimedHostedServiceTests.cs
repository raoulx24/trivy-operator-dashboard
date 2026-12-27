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

// each run of the job is one step of the test; a request is written as its CVE numbers
// the job reads the clock itself: the moments that a test needs are written in the cache, far from now
public sealed class EpssTimedHostedServiceTests : IAsyncLifetime
{
    private readonly LoopGate gate = new();
    private readonly TestCache<CveId, CveInfo> infos = new();
    private readonly IEpssProvider provider = Substitute.For<IEpssProvider>();
    private readonly List<string> requests = [];
    private readonly EpssTimedHostedService service;
    private readonly ICveSubjects subjects = Substitute.For<ICveSubjects>();

    // by default every CVE has a score
    private Func<IReadOnlyCollection<CveId>, CveProviderResult<EpssScore>> answer =
        ids => CveProviderResult<EpssScore>.Ok([.. ids.Select(Score),]);

    public EpssTimedHostedServiceTests()
    {
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions { Epss = new EpssOptions { BatchSize = 2, }, });
        ICveEnrichmentRefreshTrigger trigger = Substitute.For<ICveEnrichmentRefreshTrigger>();
        trigger.WaitAsync(default, default, Ctx).ReturnsForAnyArgs(x => gate.Wait(x.Arg<CancellationToken>()));
        provider.GetScores(default!, default!, Ctx)
            .ReturnsForAnyArgs(x =>
                {
                    IReadOnlyCollection<CveId> ids = x.Arg<IReadOnlyCollection<CveId>>();
                    requests.Add(string.Join(' ', ids.Select(id => id.Value[^1])));

                    return Task.FromResult(answer(ids));
                }
            );
        subjects.Contains(default).ReturnsForAnyArgs(true);

        service = new EpssTimedHostedService(
            provider,
            options,
            trigger,
            subjects,
            infos,
            NullLogger<EpssTimedHostedService>.Instance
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
    public async Task Scores_are_asked_in_batches()
    {
        InReports(1, 2, 3);
        // CVE 3 has no score yet
        answer = ids => CveProviderResult<EpssScore>.Ok([.. ids.Where(x => x != Cve(3)).Select(Score),]);

        await gate.Step();

        Assert.Equal(["1 2", "3",], requests);
        Assert.Equal(Score(Cve(1)), infos[Cve(1)].Epss!.Data);
        Assert.Equal(VulnerabilitySourceStatuses.NotListed, infos[Cve(3)].Epss!.Status);
    }

    // the new ones first, then the oldest
    [Fact]
    public async Task Only_new_and_expired_scores_are_asked()
    {
        InReports(1, 2, 3, 4);
        Stored(1, VulnerabilitySourceStatuses.Ok, 23);
        Stored(2, VulnerabilitySourceStatuses.Ok, 25);
        // a failed one is asked again much sooner
        Stored(3, VulnerabilitySourceStatuses.Error, 1);

        await gate.Step();

        Assert.Equal(["4 2", "3",], requests);
    }

    [Fact]
    public async Task Rebuild_asks_every_score_again()
    {
        InReports(1, 2);
        await gate.Step();

        await gate.Step();
        Assert.Single(requests);

        await gate.Step(true);
        Assert.Equal(["1 2", "1 2",], requests);
    }

    // the source is probably down: the other batches wait for the next run
    [Fact]
    public async Task Failed_batch_keeps_the_old_scores_and_ends_the_run()
    {
        InReports(1, 2, 3);
        Stored(1, VulnerabilitySourceStatuses.Ok, 30);
        Stored(2, VulnerabilitySourceStatuses.Ok, 29);
        Stored(3, VulnerabilitySourceStatuses.Ok, 28);
        answer = _ => CveProviderResult<EpssScore>.Error("made-up failure");

        await gate.Step();

        Assert.Equal(["1 2",], requests);
        VulnerabilitySourceResult<EpssScore> part = infos[Cve(1)].Epss!;
        Assert.Equal(
            (VulnerabilitySourceStatuses.Error, Score(Cve(1)), "made-up failure"),
            (part.Status, part.Data, part.ErrorMessage)
        );
        Assert.Equal(VulnerabilitySourceStatuses.Ok, infos[Cve(3)].Epss!.Status);
    }

    // the user may ask for it before
    [Fact]
    public async Task Limit_of_the_source_stops_all_requests_for_a_while()
    {
        InReports(1, 2, 3);
        answer = _ => CveProviderResult<EpssScore>.Error("made-up limit", TimeSpan.FromHours(1));
        await gate.Step();

        await gate.Step();
        Assert.Equal(["1 2",], requests);

        answer = ids => CveProviderResult<EpssScore>.Ok([.. ids.Select(Score),]);
        await gate.Step(true);
        Assert.Equal(["1 2", "3 1", "2",], requests);
    }

    private static CveId Cve(int number) => new($"CVE-2026-000{number}");

    private static EpssScore Score(CveId id) => new(id, 0.5, 0.9, new DateOnly(2026, 1, 15));

    private void InReports(params int[] numbers) =>
        subjects.GetAll().Returns(numbers.ToDictionary(Cve, _ => TestReports.Moment));

    private void Stored(int number, VulnerabilitySourceStatus status, int hoursAgo) =>
        infos[Cve(number)] = CveInfo.Empty(Cve(number)) with
        {
            Epss = new VulnerabilitySourceResult<EpssScore>(
                status,
                Score(Cve(number)),
                null,
                new Timestamp(DateTime.UtcNow.AddHours(-hoursAgo))
            ),
        };
}