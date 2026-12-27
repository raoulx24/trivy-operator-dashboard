using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.Metrics;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Application.Shared.Details.Options;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.History.FixedVersionHistory.KubernetesEventProcessors;

// the counters say what became new since the history records: not what was already there
public sealed class FixedVersionHistoryCollectorTests : IDisposable
{
    private readonly FixedVersionHistoryCollector<VulnerabilityReport, Digest> collector;
    private readonly RecordedMetrics metrics = new();
    private readonly Dictionary<PackageVulnerabilityKey, FixedVersionState> states = [];
    private readonly IFixedVersionHistoryStore store = Substitute.For<IFixedVersionHistoryStore>();
    private readonly List<FixedVersionWrite> writes = [];

    public FixedVersionHistoryCollectorTests()
    {
        store.GetStatesAsync([]).ReturnsForAnyArgs(states);
        store.GetTrackingStartedAtAsync(TestContext.Current.CancellationToken)
            .ReturnsForAnyArgs(TestSnapshots.Day(0));
        store.ApplyAsync(Arg.Do<IReadOnlyCollection<FixedVersionWrite>>(x => writes.AddRange(x)))
            .ReturnsForAnyArgs(Task.CompletedTask);
        IOptionsMonitor<DetailsOptions> options = Substitute.For<IOptionsMonitor<DetailsOptions>>();
        options.CurrentValue.Returns(new DetailsOptions());

        collector = new FixedVersionHistoryCollector<VulnerabilityReport, Digest>(
            store,
            options,
            new FixedVersionHistoryMetrics(new MetricsMeter(metrics, "test")),
            NullLogger<FixedVersionHistoryCollector<VulnerabilityReport, Digest>>.Instance
        );
    }

    public void Dispose() => metrics.Dispose();

    [Fact]
    public async Task New_pair_is_written_and_counted()
    {
        await Process(1, TestReports.Vulnerability(), TestReports.Vulnerability("CVE-2026-0002", Severities.Low));

        Assert.Equal([FixedVersionWriteKind.Baseline, FixedVersionWriteKind.Baseline,], writes.Select(x => x.Kind));
        Assert.Equal(
            [
                "test.history.new_pairs.count resource_kind=VulnerabilityReport severity=high +1",
                "test.history.new_pairs.count resource_kind=VulnerabilityReport severity=low +1",
            ],
            metrics.Values.Order()
        );
    }

    // the first start of the app finds everything at once
    [Fact]
    public async Task Pair_from_before_the_history_started_is_not_counted()
    {
        await Process(-1, TestReports.Vulnerability());

        Assert.Single(writes);
        Assert.Empty(metrics.Values);
    }

    // a package found in several layers or files: the fix of the worst one
    [Fact]
    public async Task Package_found_twice_in_a_report_is_one_pair()
    {
        await Process(
            1,
            TestReports.Vulnerability(score: 5, fixedVersion: "3.0.1"),
            TestReports.Vulnerability(score: 9, fixedVersion: "3.0.2"),
            TestReports.Vulnerability(score: 7, fixedVersion: "3.0.3")
        );

        Assert.Equal("3.0.2", Assert.Single(writes).Entry?.FixedVersion?.Value);
        Assert.Single(metrics.Values);
    }

    [Theory]
    [InlineData(null, "3.0.1", true)]
    // a later fix is a change, and no new fix
    [InlineData("3.0.1", "3.0.2", false)]
    // the fix was withdrawn
    [InlineData("3.0.1", null, false)]
    public async Task Only_a_fix_that_was_not_there_is_counted(string? before, string? after, bool isCounted)
    {
        await RecordedOn(1, before);

        await Process(2, TestReports.Vulnerability(fixedVersion: after));

        Assert.Equal(FixedVersionWriteKind.Change, Assert.Single(writes).Kind);
        Assert.Equal(
            isCounted ? ["test.history.new_fixes.count resource_kind=VulnerabilityReport severity=high +1",] : [],
            metrics.Values
        );
    }

    [Fact]
    public async Task Older_scan_changes_nothing()
    {
        await RecordedOn(2, "3.0.1");

        await Process(1, TestReports.Vulnerability());

        Assert.DoesNotContain(writes, x => x.Kind != FixedVersionWriteKind.Touch);
        Assert.Empty(metrics.Values);
    }

    [Fact]
    public async Task Clean_report_reads_and_writes_nothing()
    {
        await Process(1);

        Assert.Empty(store.ReceivedCalls());
    }

    // the history is an extra: the report must still reach the other processors
    [Fact]
    public async Task Failure_of_the_store_is_not_passed_on()
    {
        store.ApplyAsync([], TestContext.Current.CancellationToken)
            .ThrowsAsyncForAnyArgs(new IOException("made-up failure"));

        await Process(1, TestReports.Vulnerability());

        Assert.Empty(metrics.Values);
    }

    private async Task RecordedOn(int day, string? fixedVersion)
    {
        await Process(day, TestReports.Vulnerability(fixedVersion: fixedVersion));
        FixedVersionWrite write = Assert.Single(writes);
        states[write.Key] = new FixedVersionState(write.Key, write.Entry!, write.TouchedAt);
        writes.Clear();
        metrics.Values.Clear();
    }

    private Task Process(int day, params Vulnerability[] vulnerabilities) => collector.ProcessEvent(
        TestEvents.Event<VulnerabilityReport, Digest>(
            TestReports.VulnerabilityReport(lastSeenAt: TestSnapshots.Day(day), vulnerabilities: vulnerabilities)
        ),
        TestContext.Current.CancellationToken
    );
}