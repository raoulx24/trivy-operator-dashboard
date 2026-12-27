using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.History.FixedVersionHistory.Entities;

public sealed class FixedVersionTimelineTests
{
    private static readonly PackageVulnerabilityKey Key =
        new(new VulnerabilityId("CVE-2026-0001"), new PackageKey("pkg:deb/debian/openssl"));

    [Fact]
    public void No_entries_give_no_timeline() => Assert.Null(FixedVersionTimeline.FromEntries(Key, []));

    // the fixed versions of days 0, 1, 2...; "-" is no fix; the days are null when there is no such moment
    [Theory]
    [InlineData("-", null, null)]
    // there from the start: it did not appear
    [InlineData("1.1", 0, null)]
    [InlineData("- 1.1", 1, 1)]
    // another fixed version does not restart it
    [InlineData("- 1.1 1.2", 1, 1)]
    // withdrawn
    [InlineData("1.1 -", null, null)]
    // withdrawn and back: counted from the return
    [InlineData("1.1 - 1.1", 2, 2)]
    public void Fix_is_counted_since_it_exists_without_interruption(string versions, int? fixSince, int? fixAppeared)
    {
        FixedVersionEntry[] entries =
        [
            .. versions.Split(' ')
                .Select((x, day) => new FixedVersionEntry(
                        x == "-" ? null : new PackageVersion(x),
                        TestSnapshots.Day(day)
                    )
                ),
        ];

        FixedVersionTimeline? timeline = FixedVersionTimeline.FromEntries(Key, entries);

        Assert.NotNull(timeline);
        Assert.Equal(ToMoment(fixSince), timeline.FixSince);
        Assert.Equal(ToMoment(fixAppeared), timeline.FixAppearedAt);
        Assert.Equal(TestSnapshots.Day(0), timeline.FirstAt);
        Assert.Same(entries[^1], timeline.Latest);
    }

    [Theory]
    [InlineData("")]
    [InlineData("N/A")]
    public void Empty_fixed_version_is_no_fix(string value) =>
        Assert.False(new FixedVersionEntry(new PackageVersion(value), TestReports.Moment).HasFix);

    private static Timestamp? ToMoment(int? day) => day is { } value ? TestSnapshots.Day(value) : null;
}