using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Options;
using TrivyOperator.Dashboard.Application.Shared.Details.Services;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Details;
using TrivyOperator.Dashboard.Domain.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Shared.Details.Services;

// the details are checks "a" to "d", in two contexts; the grace is one hour
public sealed class DetailsHousekeepingHostedServiceTests : IAsyncLifetime
{
    private static readonly ContextName One = new("one");
    private static readonly ContextName Two = new("two");

    private readonly LoopClock clock = new();
    private readonly IDetailRepository<Check, CheckId> details = Substitute.For<IDetailRepository<Check, CheckId>>();
    private readonly RecordedJobs jobs = new();
    private readonly IOptionsMonitor<DetailsOptions> options = Substitute.For<IOptionsMonitor<DetailsOptions>>();
    private readonly IDetailReferenceProvider<CheckId> references =
        Substitute.For<IDetailReferenceProvider<CheckId>>();

    private readonly List<string> removed = [];
    private readonly DetailsHousekeepingHostedService<Check, CheckId> service;

    public DetailsHousekeepingHostedServiceTests()
    {
        options.CurrentValue.Returns(new DetailsOptions());
        details.RemoveIf(default, default, default!, Ctx)
            .ReturnsForAnyArgs(x =>
                {
                    removed.Add($"{x.Arg<ContextName>()} {x.Arg<CheckId>()}");

                    return true;
                }
            );
        // "a" is in a report of the first context only
        references.GetReferencedIds(Ctx)
            .ReturnsForAnyArgs(
                new Dictionary<ContextName, IReadOnlySet<CheckId>>
                {
                    [One] = new HashSet<CheckId> { new("a"), },
                }
            );
        service = new DetailsHousekeepingHostedService<Check, CheckId>(
            "made-up family",
            options,
            details,
            [references,],
            jobs,
            clock,
            NullLogger<DetailsHousekeepingHostedService<Check, CheckId>>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await service.StartAsync(Ctx);
        await clock.UntilWaiting();
    }

    public async ValueTask DisposeAsync()
    {
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task Unused_detail_is_removed_after_the_grace()
    {
        Stored((One, "a", 5), (One, "b", 5), (One, "c", 0), (Two, "a", 5));

        Assert.Empty(details.ReceivedCalls());
        await clock.Step();

        Assert.Equal(["one b", "two a",], removed);
        Assert.Equal(["started", "ok 2 removed",], jobs.Take());
    }

    [Fact]
    public async Task Zero_hours_remove_nothing()
    {
        options.CurrentValue.Returns(new DetailsOptions { GraceInHours = 0, });
        Stored((One, "b", 5));

        await clock.Step();

        Assert.Empty(removed);
        Assert.Equal(["skipped",], jobs.Take());
    }

    [Fact]
    public async Task Failed_run_is_reported_and_tried_again()
    {
        details.GetEntries(Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));
        await clock.Step();
        Assert.Equal(["started", "failed made-up failure",], jobs.Take());

        Stored((One, "b", 5));
        await clock.Step();
        Assert.Equal(["one b",], removed);
    }

    private void Stored(params (ContextName Context, string Id, int HoursAgo)[] entries) => details.GetEntries(Ctx)
        .ReturnsForAnyArgs(
            entries.GroupBy(x => x.Context)
                .ToDictionary(
                    x => x.Key,
                    IReadOnlyDictionary<CheckId, DetailEntry<Check>> (x) => x.ToDictionary(
                        y => new CheckId(y.Id),
                        y => new DetailEntry<Check>
                        {
                            Value = TestReports.Check(y.Id),
                            LastSeenAt = TestReports.Moment,
                            TouchedAt = new Timestamp(clock.Now.Value.AddHours(-y.HoursAgo)),
                        }
                    )
                )
        );
}