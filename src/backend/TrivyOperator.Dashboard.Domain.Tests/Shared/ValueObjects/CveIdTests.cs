using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Domain.Tests.Shared.ValueObjects;

public sealed class CveIdTests
{
    [Theory]
    [InlineData("CVE-2026-0001", "CVE-2026-0001")]
    [InlineData(" cve-2026-1234567 ", "CVE-2026-1234567")]
    [InlineData("CVE-2026-1234567890123456789", "CVE-2026-1234567890123456789")]
    public void Cve_is_read_in_any_case(string value, string expected)
    {
        CveId id = new(value);

        Assert.True(id.IsValid);
        Assert.Equal(expected, id.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("GHSA-0000-1111-2222")]
    [InlineData("CVE-2026-001")]
    [InlineData("CVE-2026-12345678901234567890")]
    [InlineData("CVE-26-000001")]
    [InlineData("CVE-2026-00x1")]
    [InlineData("CVE-2026_0001")]
    // digits, but not the ones of a CVE
    [InlineData("CVE-2026-\u0661\u0662\u0663\u0664")]
    public void Anything_else_is_not_valid(string? value)
    {
        Assert.False(new CveId(value).IsValid);
        Assert.Equal(new CveId(), new CveId(value));
    }
}