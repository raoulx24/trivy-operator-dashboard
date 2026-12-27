using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Infrastructure.Shared.JsonConverters;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Shared.JsonConverters;

public sealed class DateTimeJsonConverterTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new DateTimeJsonConverter(), new DateTimeNullableJsonConverter(), },
    };

    private static readonly DateTime Moment = new(2026, 1, 15, 12, 30, 5, DateTimeKind.Utc);

    [Fact]
    public void Date_is_written_and_read_back()
    {
        const string json = "\"2026-01-15T12:30:05Z\"";

        Assert.Equal(json, JsonSerializer.Serialize(Moment, Options));
        Assert.Equal(json, JsonSerializer.Serialize<DateTime?>(Moment, Options));
        Assert.Equal(Moment, JsonSerializer.Deserialize<DateTime>(json, Options));
        Assert.Equal(Moment, JsonSerializer.Deserialize<DateTime?>(json, Options));
        Assert.Equal(DateTimeKind.Utc, JsonSerializer.Deserialize<DateTime>(json, Options).Kind);
    }

    // another separator in the time, another calendar
    [Theory]
    [InlineData("fi-FI")]
    [InlineData("th-TH")]
    public void Culture_of_the_server_does_not_matter(string culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            Date_is_written_and_read_back();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // an empty or wrong date in one report must not stop the others
    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"yesterday\"")]
    public void Text_that_is_no_date_is_read_as_missing(string json)
    {
        Assert.Equal(DateTime.MinValue, JsonSerializer.Deserialize<DateTime>(json, Options));
        Assert.Null(JsonSerializer.Deserialize<DateTime?>(json, Options));
    }

    [Fact]
    public void Null_is_only_for_the_optional_one()
    {
        Assert.Null(JsonSerializer.Deserialize<DateTime?>("null", Options));
        Assert.Equal("null", JsonSerializer.Serialize<DateTime?>(null, Options));
        Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<DateTime>("null", Options));
    }

    [Fact]
    public void Number_is_refused()
    {
        Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<DateTime>("5", Options));
        Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<DateTime?>("5", Options));
    }
}