using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.Shared.ValueObjects;

public sealed class ResourceUrlTests
{
    [Fact]
    public void Full_address_is_valid()
    {
        ResourceUrl url = new("https://example.com/CVE-2026-0001");

        Assert.True(url.IsValid);
        Assert.Equal(new Uri("https://example.com/CVE-2026-0001"), url.Value);
        Assert.Equal("https://example.com/CVE-2026-0001", url.ToString());
    }

    // the text is kept, so it can still be shown
    [Theory]
    [InlineData("example.com/page", "example.com/page")]
    [InlineData("not an address", "not an address")]
    [InlineData(" ", "n/a")]
    [InlineData(null, "n/a")]
    public void Anything_else_keeps_only_its_text(string? value, string expected)
    {
        ResourceUrl url = new(value);

        Assert.False(url.IsValid);
        Assert.Null(url.Value);
        Assert.Equal(expected, url.InitialValue);
    }
}