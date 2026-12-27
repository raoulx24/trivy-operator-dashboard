using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.ImageUpdates.ValueObjects;

public sealed class TagVersionTests
{
    [Theory]
    [InlineData("1.29.3", "", "1 29 3", "")]
    [InlineData("v2.0.1", "v", "2 0 1", "")]
    [InlineData("1.29-alpine3.22-perl", "", "1 29", "-alpine3.22-perl")]
    [InlineData("3", "", "3", "")]
    [InlineData("20260115", "", "20260115", "")]
    [InlineData("2026.01.15", "", "2026 1 15", "")]
    [InlineData("1.0.0+build5", "", "1 0 0", "+build5")]
    // the largest number that fits
    [InlineData("9223372036854775807", "", "9223372036854775807", "")]
    public void Version_is_split_in_prefix_numbers_and_suffix(string tag, string prefix, string numbers, string suffix)
    {
        TagVersion version = Parse(tag);

        Assert.Equal(prefix, version.Prefix);
        Assert.Equal(numbers, string.Join(' ', version.Components));
        Assert.Equal(suffix, version.Suffix);
        Assert.Equal(tag, version.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("latest")]
    [InlineData("main")]
    [InlineData("sha-0a1b2c3")]
    [InlineData("sha256-0a1b2c3.sig")]
    // moves like latest does
    [InlineData("2019-latest")]
    [InlineData("1.0-LATEST")]
    // one more than the largest number that fits
    [InlineData("9223372036854775808")]
    [InlineData("1.2.3.4.5.6.7.8.9")]
    public void Not_a_version(string? tag)
    {
        Assert.False(TagVersion.TryParse(tag, out _));
    }

    [Theory]
    [InlineData("10.6.0-alpha.42", true)]
    [InlineData("10.5.0-beta.1-21", true)]
    [InlineData("2.0.0-rc1", true)]
    [InlineData("8.0.0-e2ce6361-SNAPSHOT", true)]
    [InlineData("1.29.3", false)]
    // a build revision and distros
    [InlineData("0.2.1-10", false)]
    [InlineData("8.3.17-noble", false)]
    [InlineData("1.29-alpine", false)]
    // a word that only starts like one
    [InlineData("1.0.0-development", false)]
    public void Pre_release_is_told_by_a_word_of_the_suffix(string tag, bool expected)
    {
        Assert.Equal(expected, Parse(tag).IsPreRelease);
    }

    [Theory]
    [InlineData("1.29-alpine", "1.30-alpine", true)]
    [InlineData("1.29", "1.29.3", false)]
    [InlineData("1.29", "v1.29", false)]
    [InlineData("1.29-alpine", "1.29-debian", false)]
    [InlineData("1.29-alpine3.21", "1.29-alpine3.22", false)]
    // a single number is a version or a date
    [InlineData("3", "20250108", false)]
    [InlineData("3", "12345678", true)]
    [InlineData("20250108", "20260101", true)]
    [InlineData("3.1", "20250108.1", true)]
    public void Shape_is_the_prefix_the_count_of_numbers_and_the_suffix(string one, string two, bool expected)
    {
        Assert.Equal(expected, Parse(one).HasSameShape(Parse(two)));
        Assert.Equal(expected, Parse(two).HasSameShape(Parse(one)));
    }

    [Theory]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.99.99", "2.0.0")]
    [InlineData("1.2.3", "1.2.4")]
    [InlineData("20251231", "20260101")]
    public void Order_is_by_number_not_by_text(string older, string newer)
    {
        Assert.True(Parse(older).CompareTo(Parse(newer)) < 0);
        Assert.True(Parse(newer).CompareTo(Parse(older)) > 0);
        Assert.Equal(0, Parse(older).CompareTo(Parse(older)));
    }

    // the numbers are a list, which would be compared by reference
    [Fact]
    public void Same_tag_is_the_same_version()
    {
        Assert.Equal(Parse("1.2.3"), Parse("1.2.3"));
        Assert.Equal(Parse("1.2.3").GetHashCode(), Parse("1.2.3").GetHashCode());
        Assert.NotEqual(Parse("1.2"), Parse("1.02"));
    }

    private static TagVersion Parse(string tag)
    {
        Assert.True(TagVersion.TryParse(tag, out TagVersion version));

        return version;
    }
}