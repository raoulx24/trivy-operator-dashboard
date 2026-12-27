using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.EndOfLife.Abstractions;
using TrivyOperator.Dashboard.Application.EndOfLife.Metrics;
using TrivyOperator.Dashboard.Application.EndOfLife.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Options;
using TrivyOperator.Dashboard.Application.EndOfLife.Services;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.EndOfLife.Services;

// each run of the job is one step of the test; the images run made-up systems: "tux 3.18" is a release of tux-linux
// the job reads the clock itself: the moments that a test needs are written in the cache, far from now
public sealed class EndOfLifeTimedHostedServiceTests : IAsyncLifetime
{
    private static readonly ProductId Product = new("tux-linux");
    private static readonly EolSubject Tux = new(EolSubjectKind.Os, "tux", "3.18");

    private static readonly EolProduct Data = new(
        Product,
        "Tux",
        new ResourceUrl("https://example.com/tux"),
        new ResourceUrl(null),
        new EolPhaseLabels("Support", null, null),
        [
            new EolRelease(
                new EolCycle("3.18"),
                null,
                "3.18",
                null,
                false,
                null,
                false,
                new DateOnly(2027, 1, 1),
                true,
                null,
                null,
                null,
                null,
                null
            ),
        ],
        null
    );

    private readonly LoopGate gate = new();
    private readonly TestCache<EolSubject, EolInfo> infos = new();
    private readonly RecordedMetrics metrics = new();
    private readonly TestCache<ProductId, EolProductFetch> products = new();
    private readonly IEndOfLifeProvider provider = Substitute.For<IEndOfLifeProvider>();

    // the requests, as "product etag"
    private readonly List<string> requests = [];
    private readonly EndOfLifeTimedHostedService service;
    private readonly TestCache<EolSubject, Timestamp> subjects = new() { [Tux] = TestReports.Moment, };

    private Func<EolProviderResult> answer = () => EolProviderResult.Ok(Data, "e1");

    public EndOfLifeTimedHostedServiceTests()
    {
        IOptionsMonitor<EndOfLifeOptions> options = Substitute.For<IOptionsMonitor<EndOfLifeOptions>>();
        options.CurrentValue.Returns(
            new EndOfLifeOptions { ProductMappings = new() { ["Tux"] = "tux-linux", ["off"] = "", }, }
        );
        IEndOfLifeRefreshTrigger trigger = Substitute.For<IEndOfLifeRefreshTrigger>();
        trigger.WaitAsync(default, Ctx).ReturnsForAnyArgs(x => gate.Wait(x.Arg<CancellationToken>()));
        provider.GetProduct(default!, default, default, Ctx)
            .ReturnsForAnyArgs(x =>
                {
                    requests.Add($"{x.ArgAt<ProductId>(1)} {x.ArgAt<string?>(2)}".Trim());

                    return Task.FromResult(answer());
                }
            );

        service = new EndOfLifeTimedHostedService(
            provider,
            trigger,
            options,
            subjects,
            products,
            infos,
            new EndOfLifeMetrics(new MetricsMeter(metrics, "test"), null, infos),
            NullLogger<EndOfLifeTimedHostedService>.Instance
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
        metrics.Dispose();
    }

    [Fact]
    public async Task System_is_resolved_with_its_product()
    {
        // the same product: it is asked once
        EolSubject newer = new(EolSubjectKind.Os, "tux", "4.0");
        EolSubject off = new(EolSubjectKind.Os, "off", "1");
        EolSubject unknown = new(EolSubjectKind.Os, "unknown", "1");
        subjects[newer] = subjects[off] = subjects[unknown] = TestReports.Moment;

        await gate.Step();

        Assert.Equal(["tux-linux",], requests);
        Assert.Equal((EolStatus.Ok, "3.18"), (infos[Tux].Status, infos[Tux].Release?.Label));
        Assert.Equal(EolNotApplicableReason.CycleNotFound, infos[newer].NotApplicableReason);
        Assert.Equal(EolNotApplicableReason.NoMapping, infos[off].NotApplicableReason);
        Assert.Equal(EolNotApplicableReason.NoMapping, infos[unknown].NotApplicableReason);
    }

    [Fact]
    public async Task Fresh_product_is_not_asked_again()
    {
        await gate.Step();
        await gate.Step();

        Assert.Single(requests);
    }

    [Fact]
    public async Task Failed_refresh_keeps_the_old_data()
    {
        await gate.Step();
        answer = () => EolProviderResult.Error("made-up failure");

        await gate.Step(true);
        // the pause after a failure
        await gate.Step();

        Assert.Equal(["tux-linux", "tux-linux e1",], requests);
        Assert.Equal((EolStatus.Ok, "3.18"), (infos[Tux].Status, infos[Tux].Release?.Label));
        Assert.Equal((EolProviderStatus.Error, "e1"), (products[Product].Status, products[Product].ETag));
    }

    [Fact]
    public async Task Failure_without_old_data_is_shown_and_tried_again()
    {
        answer = () => EolProviderResult.Error("made-up failure", TimeSpan.Zero);
        await gate.Step();
        Assert.Equal((EolStatus.Error, "made-up failure"), (infos[Tux].Status, infos[Tux].ErrorMessage));

        answer = () => EolProviderResult.Ok(Data, "e1");
        await gate.Step();
        Assert.Equal(EolStatus.Ok, infos[Tux].Status);
    }

    [Fact]
    public async Task Unchanged_product_is_used_again()
    {
        await gate.Step();
        answer = EolProviderResult.NotModified;

        await gate.Step(true);
        await gate.Step();

        Assert.Equal(["tux-linux", "tux-linux e1",], requests);
        Assert.Equal(EolProviderStatus.Ok, products[Product].Status);
        Assert.Equal(EolStatus.Ok, infos[Tux].Status);
    }

    // a wrong mapping of the user
    [Fact]
    public async Task Unknown_product_is_told()
    {
        answer = EolProviderResult.NotFound;

        await gate.Step();
        await gate.Step();

        Assert.Single(requests);
        Assert.Equal(EolNotApplicableReason.ProductNotFound, infos[Tux].NotApplicableReason);
    }
}