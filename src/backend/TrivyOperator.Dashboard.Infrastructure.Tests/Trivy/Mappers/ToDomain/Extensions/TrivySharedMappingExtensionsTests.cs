using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.Mappers.ToDomain.Extensions;

public sealed class TrivySharedMappingExtensionsTests
{
    // a text without a time zone is UTC, whatever the time zone of the server
    [Theory]
    [InlineData("2026-01-15T12:00:00Z")]
    [InlineData("2026-01-15T14:00:00+02:00")]
    [InlineData("2026-01-15T12:00:00")]
    public void Time_is_read_as_UTC(string value) =>
        Assert.Equal(TestReports.Moment, TrivySharedMappingExtensions.ResolveTimestamp(value));

    [Fact]
    public void First_usable_time_is_taken()
    {
        Assert.Equal(
            TestReports.Moment,
            TrivySharedMappingExtensions.ResolveTimestamp(null, "", "soon", "2026-01-15T12:00:00Z", "2020-01-01")
        );
        Assert.Equal(
            TestReports.Moment,
            TrivySharedMappingExtensions.ResolveTimestamp((DateTime?)null, TestReports.Moment.Value, DateTime.MinValue)
        );
    }

    [Fact]
    public void No_usable_time_is_an_error()
    {
        Assert.Throws<InvalidOperationException>(() => TrivySharedMappingExtensions.ResolveTimestamp("soon", null));
        Assert.Throws<InvalidOperationException>(() => TrivySharedMappingExtensions.ResolveTimestamp((DateTime?)null));
    }
}