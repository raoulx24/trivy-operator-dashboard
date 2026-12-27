using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class ReportImageOccurrenceTests
{
    [Fact]
    public void Other_workload_is_added()
    {
        ReportImageOccurrence one = TestReports.Occurrence();
        ReportImageOccurrence two = TestReports.Occurrence();

        Assert.Equal([one, two,], two.MergeInto([one,]));
        Assert.Equal([one,], one.MergeInto((IReadOnlyList<ReportImageOccurrence>?)null));
    }

    [Fact]
    public void Newest_workload_is_found_wherever_it_is()
    {
        ReportImageOccurrence older = TestReports.Occurrence(createdAt: TestSnapshots.Day(1));
        ReportImageOccurrence newest = TestReports.Occurrence(createdAt: TestSnapshots.Day(2));

        Assert.Equal(newest, new[] { older, newest, }.Newest());
        Assert.Equal(newest, new[] { newest, older, }.Newest());
        Assert.Null(Array.Empty<ReportImageOccurrence>().Newest());
    }

    // same uid: the same report, so it is never listed twice
    [Theory]
    [InlineData(1, "new")]
    [InlineData(0, "old")]
    [InlineData(-1, "old")]
    public void Same_workload_is_replaced_only_by_a_newer_one(int daysLater, string expected)
    {
        Uid uid = Uid.CreateUid();
        ReportImageOccurrence stored = TestReports.Occurrence(TestReports.Image(tag: "old"), uid: uid);
        ReportImageOccurrence incoming = TestReports.Occurrence(TestReports.Image(tag: "new"), uid: uid);
        incoming = incoming with
        {
            Metadata = incoming.Metadata with { CreationTimestamp = TestSnapshots.Day(daysLater), },
        };

        ReportImageOccurrence merged = Assert.Single(incoming.MergeInto([stored,]));

        Assert.Equal(expected, merged.ImageMeta.Tag.Value);
    }
}