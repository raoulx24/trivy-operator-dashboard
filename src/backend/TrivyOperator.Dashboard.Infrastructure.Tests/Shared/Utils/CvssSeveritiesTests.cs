using System.Globalization;
using TrivyOperator.Dashboard.Infrastructure.Shared.Utils;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Shared.Utils;

public sealed class CvssSeveritiesTests
{
    [Theory]
    [InlineData("CRITICAL", "CRITICAL")]
    [InlineData(" high ", "HIGH")]
    [InlineData("Medium", "MEDIUM")]
    [InlineData("LOW", "LOW")]
    [InlineData("NONE", "NONE")]
    [InlineData("made-up", "UNKNOWN")]
    [InlineData(null, "UNKNOWN")]
    public void Name_gives_the_severity(string? name, string expected) =>
        Assert.Equal(expected, CvssSeverities.FromName(name).Value);

    // the limits of the CVSS specification
    [Theory]
    [InlineData("0", "NONE", "NONE")]
    [InlineData("0.1", "LOW", "LOW")]
    [InlineData("3.9", "LOW", "LOW")]
    [InlineData("4.0", "MEDIUM", "MEDIUM")]
    [InlineData("6.9", "MEDIUM", "MEDIUM")]
    [InlineData("7.0", "HIGH", "HIGH")]
    [InlineData("8.9", "HIGH", "HIGH")]
    [InlineData("9.0", "CRITICAL", "HIGH")]
    [InlineData("10", "CRITICAL", "HIGH")]
    public void Score_gives_the_severity(string score, string expected, string expectedV2)
    {
        decimal value = decimal.Parse(score, CultureInfo.InvariantCulture);

        Assert.Equal(expected, CvssSeverities.FromScore(value).Value);
        Assert.Equal(expectedV2, CvssSeverities.FromScore(value, true).Value);
    }
}