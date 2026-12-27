using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

namespace TrivyOperator.Dashboard.Application.Tests.Trivy.Queries.Trivy.Shared;

public sealed class TrivyReportFilterTests
{
    [Fact]
    public void Nothing_asked_is_no_filter()
    {
        TrivyReportFilter filter = Create([" ",], " ");

        Assert.False(filter.HasNamespaceFilter);
        Assert.False(filter.HasSeverityFilter);
        Assert.True(filter.IncludesNamespace("team-a"));
        Assert.Equal(3, filter.Count(0, 3));
    }

    // zero would say "none found", and nobody looked
    [Fact]
    public void Count_of_an_excluded_severity_is_not_zero()
    {
        TrivyReportFilter filter = Create(null, "3, 4");

        Assert.Equal(-1, filter.Count(3, 7));
        Assert.Equal(-1, filter.Count(4, 0));
        Assert.Equal(0, filter.Count(0, 0));
        Assert.Equal(7, filter.Count(2, 7));
    }

    [Fact]
    public void Namespaces_are_the_asked_ones()
    {
        TrivyReportFilter filter = Create(["team-a", "team-b",], null);

        Assert.True(filter.IncludesNamespace("team-b"));
        Assert.False(filter.IncludesNamespace("team-c"));
    }

    [Theory]
    [InlineData("9", "Unknown severity: 9")]
    [InlineData("0,high", "Unknown severity: high")]
    [InlineData("0,1,2,3,4", "At least one Severity must be selected")]
    [InlineData("0,1,2,3,4,5", "At least one Severity must be selected")]
    public void Invalid_severities_are_an_error(string excluded, string error) =>
        Assert.Equal(error, TrivyReportFilter.Create(null, excluded).Error);

    private static TrivyReportFilter Create(string[]? namespaces, string? excluded)
    {
        QueryResponse<TrivyReportFilter> response = TrivyReportFilter.Create(namespaces, excluded);
        Assert.Null(response.Error);

        return response.Payload;
    }
}