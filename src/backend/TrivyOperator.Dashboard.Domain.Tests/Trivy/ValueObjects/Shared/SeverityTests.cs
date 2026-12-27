using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.ValueObjects.Shared;

public sealed class SeverityTests
{
    // the ranks are the severity ids of the API and of the stored counters
    [Theory]
    [InlineData("critical", 0)]
    [InlineData("HIGH", 1)]
    [InlineData("Medium", 2)]
    [InlineData("LOW", 3)]
    [InlineData("UNKNOWN", 4)]
    [InlineData("NONE", 5)]
    [InlineData("", 5)]
    [InlineData(null, 5)]
    public void Name_and_rank_give_the_same_severity(string? name, int rank)
    {
        Assert.Equal(rank, new Severity(name).Rank);
        Assert.Equal(new Severity(rank), new Severity(name));
    }

    [Fact]
    public void Invalid_values_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Severity("urgent"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Severity(6));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Severity(-1));
    }

    // by the operators, a worse severity is greater
    [Fact]
    public void Worse_severity_is_greater()
    {
        Assert.True(Severities.Critical > Severities.High);
        Assert.True(Severities.Low < Severities.Medium);
        Assert.True(Severities.High >= new Severity("high"));
    }

    // sorting puts the worst first, the opposite direction of the operators
    [Fact]
    public void Sorting_puts_the_worst_first() => Assert.Equal(
        [Severities.Critical, Severities.Medium, Severities.None,],
        new[] { Severities.None, Severities.Critical, Severities.Medium, }.Order()
    );
}