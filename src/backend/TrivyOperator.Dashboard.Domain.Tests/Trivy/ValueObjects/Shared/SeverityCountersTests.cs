using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class SeverityCountersTests
{
    [Fact]
    public void Severities_are_counted() => Assert.Equal(
        [1, 2, 0, 0, 0, 1,],
        new SeverityCounters([Severities.High, Severities.Critical, Severities.None, Severities.High,]).Values
    );

    [Fact]
    public void Missing_and_negative_values_are_zero()
    {
        Assert.Equal([1, 0, 0, 0, 0, 0,], new SeverityCounters(1, -2, null).Values);
        Assert.Equal([1, 0, 0, 0, 0, 0,], new SeverityCounters([1, -2,]).Values);
        Assert.Equal([0, 0, 0, 0, 0, 0,], new SeverityCounters((int[]?)null).Values);
    }

    [Fact]
    public void Values_can_stop_at_a_severity() =>
        Assert.Equal([1, 2, 3,], new SeverityCounters(1, 2, 3, 4, 5, 6).GetValuesUpTo(Severities.Medium));

    // each severity alone, so no case of the check hides another
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Filter_finds_only_the_counted_severity(int rank)
    {
        SeverityCounters counters = new([new Severity(rank),]);
        HashSet<int> others = [.. Enumerable.Range(0, 6).Where(x => x != rank),];

        Assert.True(counters.HasAnyOf(new HashSet<int> { rank, }));
        Assert.False(counters.HasAnyOf(others));
        Assert.False(counters.HasAnyOf(new HashSet<int>()));
        Assert.False(counters.HasAnyOf(null));
    }
}