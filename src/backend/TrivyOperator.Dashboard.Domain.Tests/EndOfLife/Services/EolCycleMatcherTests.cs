using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.Services;

namespace TrivyOperator.Dashboard.Domain.Tests.EndOfLife.Services;

public sealed class EolCycleMatcherTests
{
    [Theory]
    [InlineData("3.18.4", "3.18")]
    [InlineData("3.18", "3.18")]
    [InlineData(" 3.18.4 ", "3.18")]
    // the longest one, wherever it is in the list
    [InlineData("3.20.1", "3")]
    [InlineData("2.5.1", "2.5")]
    [InlineData("12.5", "12")]
    [InlineData("2 (Karoo)", "2")]
    [InlineData("8-STREAM", "8-stream")]
    // a longer number is another version
    [InlineData("2023", null)]
    [InlineData("3.180", "3")]
    [InlineData("12a", null)]
    [InlineData("1", null)]
    [InlineData("", null)]
    public void Version_belongs_to_the_longest_cycle_it_starts_with(string version, string? expected)
    {
        IReadOnlyList<EolRelease> releases =
        [
            .. new[] { "3", "3.18", "12", "2.5", "2", "3.1", "8", "8-stream", null, }.Select(EolReleases.Release),
        ];

        Assert.Equal(expected, EolCycleMatcher.Match(releases, version)?.Cycle.Value);
    }
}