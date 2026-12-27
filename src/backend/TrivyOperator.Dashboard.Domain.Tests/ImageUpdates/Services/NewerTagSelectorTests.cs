using TrivyOperator.Dashboard.Domain.ImageUpdates.Services;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.ImageUpdates.Services;

public sealed class NewerTagSelectorTests
{
    // the newest per level, whatever the order of the list; the running tag and the older ones never count
    [Theory]
    [InlineData("1.2.3", "1.2.4 1.2.10 1.2.3 1.2.1 1.3.0 1.10.1 1.9.5 2.0.0 10.1.0 9.0.0", "1.2.10", "1.10.1", "10.1.0")]
    [InlineData("1.2.3", "9.0.0 10.1.0 1.9.5 1.10.1 1.3.0 1.2.1 1.2.3 1.2.10 1.2.4", "1.2.10", "1.10.1", "10.1.0")]
    [InlineData("1.2.3", "1.2.3 1.2.2 1.1.9 0.9.9", null, null, null)]
    [InlineData("1.2.3", "", null, null, null)]
    // fewer numbers, fewer levels
    [InlineData("1.29", "1.30 2.0 1.28", null, "1.30", "2.0")]
    [InlineData("20251101", "20251201 20260101 20250101", null, null, "20260101")]
    [InlineData("3", "4 20250108", null, null, "4")]
    [InlineData("20250108", "20260101 99999999", null, null, "20260101")]
    // the fourth number is a patch too
    [InlineData("1.2.3.4", "1.2.3.5 1.2.4.0", "1.2.4.0", null, null)]
    public void Newest_tag_of_each_level_is_picked(
        string current,
        string tags,
        string? patch,
        string? minor,
        string? major
    )
    {
        AssertSelected(current, tags, patch, minor, major);
    }

    [Theory]
    [InlineData("1.29-alpine", "1.30 1.30-debian 1.30.1-alpine v1.30-alpine latest 1.31-alpine", "1.31-alpine")]
    [InlineData("1.29", "1.30-rc1 1.30-alpine 1.30.1 sha256-0a1b.sig", null)]
    [InlineData("v1.29", "1.30 v1.30", "v1.30")]
    public void Only_tags_of_the_same_shape_are_compared(string current, string tags, string? minor)
    {
        AssertSelected(current, tags, null, minor, null);
    }

    private static void AssertSelected(string current, string tags, string? patch, string? minor, string? major)
    {
        Assert.True(TagVersion.TryParse(current, out TagVersion version));

        NewerTags selected = NewerTagSelector.Select(version, tags.Split(' '));

        Assert.Equal(patch, selected.Patch?.Value);
        Assert.Equal(minor, selected.Minor?.Value);
        Assert.Equal(major, selected.Major?.Value);
        Assert.Equal(patch is not null || minor is not null || major is not null, selected.Any);
    }
}