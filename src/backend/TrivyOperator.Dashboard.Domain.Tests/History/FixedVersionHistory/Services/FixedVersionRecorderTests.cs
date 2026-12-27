using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Services;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.History.FixedVersionHistory.Services;

// recorded on day 0: fixed in 1.1
public sealed class FixedVersionRecorderTests
{
    private static readonly TimeSpan TouchRefresh = TimeSpan.FromDays(1);
    private static readonly Timestamp Now = TestSnapshots.Day(10);

    private static readonly PackageVulnerabilityKey Key =
        new(new VulnerabilityId("CVE-2026-0001"), new PackageKey("pkg:deb/debian/openssl"));

    [Fact]
    public void Pair_seen_for_the_first_time_is_the_baseline()
    {
        FixedVersionEntry incoming = Entry(null, 0);

        Assert.Equal(
            new FixedVersionWrite(FixedVersionWriteKind.Baseline, Key, incoming, Now),
            FixedVersionRecorder.Decide(Key, incoming, null, Now, TouchRefresh)
        );
    }

    [Theory]
    [InlineData("1.2")]
    // the fix was withdrawn
    [InlineData(null)]
    public void Other_value_in_a_newer_report_is_a_change(string? fixedVersion)
    {
        FixedVersionEntry incoming = Entry(fixedVersion, 1);

        Assert.Equal(new FixedVersionWrite(FixedVersionWriteKind.Change, Key, incoming, Now), Decide(incoming, Now));
    }

    // the images are scanned at different times: an old report of one must not undo what a newer one of another said
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void Report_that_is_not_newer_never_changes_the_value(int day) =>
        Assert.Null(Decide(Entry(null, day), Now));

    [Fact]
    public void Same_value_is_not_recorded_again() => Assert.Null(Decide(Entry("1.1", 5), Now));

    [Theory]
    [InlineData(0.9, false)]
    [InlineData(1, true)]
    public void Pair_still_in_use_is_touched_once_per_refresh(double daysSinceTouch, bool isTouched)
    {
        FixedVersionWrite? write = Decide(Entry("1.1", 5), TestSnapshots.Day(10 - daysSinceTouch));

        Assert.Equal(isTouched ? new FixedVersionWrite(FixedVersionWriteKind.Touch, Key, null, Now) : null, write);
    }

    private static FixedVersionWrite? Decide(FixedVersionEntry incoming, Timestamp touchedAt) =>
        FixedVersionRecorder.Decide(
            Key,
            incoming,
            new FixedVersionState(Key, Entry("1.1", 0), touchedAt),
            Now,
            TouchRefresh
        );

    private static FixedVersionEntry Entry(string? fixedVersion, int day) => new(
        fixedVersion is null ? null : new PackageVersion(fixedVersion),
        TestSnapshots.Day(day)
    );
}