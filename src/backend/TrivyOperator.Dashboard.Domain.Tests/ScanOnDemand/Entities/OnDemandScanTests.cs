using System.Collections.Frozen;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.Entities;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.ScanOnDemand.Entities;

public sealed class OnDemandScanTests
{
    private static readonly Timestamp Created = TestSnapshots.Day(1);
    private static readonly Timestamp Now = TestSnapshots.Day(2);

    private static readonly FrozenSet<ScanReportType> Produced =
        FrozenSet.ToFrozenSet([ScanReportType.VulnerabilityReport,]);

    // every state change from every state: a finished scan never changes again
    [Theory]
    [InlineData(ScanState.Running, "Pending")]
    [InlineData(ScanState.Completed, "Running")]
    [InlineData(ScanState.Failed, "Pending Running")]
    [InlineData(ScanState.TimedOut, "Running")]
    [InlineData(ScanState.Cancelled, "Pending Running")]
    public void State_is_reached_only_from_the_allowed_ones(ScanState target, string allowedFrom)
    {
        foreach (ScanState from in Enum.GetValues<ScanState>())
        {
            OnDemandScan scan = Scan(from);

            if (allowedFrom.Split(' ').Contains(from.ToString()))
            {
                OnDemandScan changed = Change(scan, target);

                Assert.Equal(target, changed.State);
                Assert.Equal(Now, changed.UpdatedAt);
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => Change(scan, target));
            }
        }
    }

    [Theory]
    [InlineData(ScanState.Pending, false)]
    [InlineData(ScanState.Running, false)]
    [InlineData(ScanState.Completed, true)]
    [InlineData(ScanState.Failed, true)]
    [InlineData(ScanState.TimedOut, true)]
    [InlineData(ScanState.Cancelled, true)]
    public void Scan_is_final_when_nothing_more_can_happen(ScanState state, bool expected)
    {
        Assert.Equal(expected, Scan(state).IsFinal);
    }

    [Fact]
    public void New_scan_waits_for_its_pod()
    {
        OnDemandScan scan = Scan(ScanState.Pending);

        Assert.Equal(Created, scan.UpdatedAt);
        Assert.Null(scan.StartedAt);
        Assert.Null(scan.FinishedAt);
        Assert.False(scan.PodName.IsValid);
    }

    // the timeout counts from the start
    [Fact]
    public void Running_scan_knows_its_pod_and_its_start()
    {
        OnDemandScan scan = Change(Scan(ScanState.Pending), ScanState.Running);

        Assert.Equal("scan-pod", scan.PodName.Value);
        Assert.Equal(Now, scan.StartedAt);
        Assert.Null(scan.FinishedAt);
    }

    [Theory]
    [InlineData(ScanState.Completed)]
    [InlineData(ScanState.Failed)]
    [InlineData(ScanState.TimedOut)]
    [InlineData(ScanState.Cancelled)]
    public void Finished_scan_keeps_its_start_and_has_an_end(ScanState target)
    {
        OnDemandScan running = Scan(ScanState.Pending).MarkRunning(new ResourceName("scan-pod"), Created);

        OnDemandScan finished = Change(running, target);

        Assert.Equal(Created, finished.StartedAt);
        Assert.Equal(Now, finished.FinishedAt);
        // the pod is still to be deleted
        Assert.Equal("scan-pod", finished.PodName.Value);
        Assert.Equal(target == ScanState.Failed ? "made-up reason" : null, finished.FailureMessage);
        Assert.Equal(target == ScanState.Completed, finished.ImageDigest == TestReports.ImageDigest);
        Assert.Equal(target == ScanState.Completed ? 1 : 0, finished.ProducedReportTypes.Count);
    }

    private static OnDemandScan Scan(ScanState state)
    {
        Assert.True(ImageReference.TryParse("registry.example.com/team/app:1.0.0", out ImageReference? image, out _));

        return new OnDemandScan(ScanId.New(), image, Produced, "someone", Created) { State = state, };
    }

    private static OnDemandScan Change(OnDemandScan scan, ScanState target) => target switch
    {
        ScanState.Running => scan.MarkRunning(new ResourceName("scan-pod"), Now),
        ScanState.Completed => scan.MarkCompleted(TestReports.ImageDigest, Produced, Now),
        ScanState.Failed => scan.MarkFailed("made-up reason", Now),
        ScanState.TimedOut => scan.MarkTimedOut(Now),
        ScanState.Cancelled => scan.MarkCancelled(Now),
        _ => throw new ArgumentOutOfRangeException(nameof(target)),
    };
}